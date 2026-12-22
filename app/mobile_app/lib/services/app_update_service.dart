import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:package_info_plus/package_info_plus.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:url_launcher/url_launcher.dart';

import '../utils/target_abi.dart';
import 'app_logger.dart';

/// Downloader 发布的单个安装包记录（对应 `SoftDto`）。
class AppReleaseAsset {
  const AppReleaseAsset({
    required this.name,
    required this.softUrl,
    this.description,
    this.channelId,
    this.channelName,
  });

  final String name;
  final String softUrl;
  final String? description;
  final String? channelId;
  final String? channelName;

  factory AppReleaseAsset.fromJson(Map<String, dynamic> json) {
    final channel = json['channel'];
    return AppReleaseAsset(
      name: (json['name'] ?? '').toString(),
      softUrl: (json['softUrl'] ?? '').toString(),
      description: json['description']?.toString(),
      channelId: channel is Map ? channel['id']?.toString() : null,
      channelName: channel is Map ? channel['name']?.toString() : null,
    );
  }
}

/// Downloader 返回的最新版本信息（对应 `AppLatestVersionDto`）。
class AppReleaseInfo {
  const AppReleaseInfo({
    required this.releaseId,
    required this.context,
    this.releaseDate,
    this.assets = const [],
    this.downloadUrl,
  });

  final String releaseId;
  final String context;
  final DateTime? releaseDate;
  final List<AppReleaseAsset> assets;
  final String? downloadUrl;

  bool get isForced => context.contains('[强制更新]');

  factory AppReleaseInfo.fromJson(
    Map<String, dynamic> json, {
    String? targetAbi,
  }) {
    final rawSofts = json['softs'];
    final assets = <AppReleaseAsset>[];
    if (rawSofts is List) {
      for (final item in rawSofts) {
        if (item is Map) {
          assets.add(
            AppReleaseAsset.fromJson(Map<String, dynamic>.from(item)),
          );
        }
      }
    }

    final rawDate = json['releaseDate']?.toString();
    return AppReleaseInfo(
      releaseId: (json['releaseId'] ?? '').toString().trim(),
      context: (json['context'] ?? '').toString().trim(),
      releaseDate: rawDate != null && rawDate.isNotEmpty
          ? DateTime.tryParse(rawDate)
          : null,
      assets: assets,
      downloadUrl: AppUpdateService.selectDownloadUrl(
        assets,
        targetAbi: targetAbi,
      ),
    );
  }
}

class AppUpdateCheckResult {
  const AppUpdateCheckResult({
    required this.hasUpdate,
    required this.currentVersion,
    this.latestRelease,
  });

  final bool hasUpdate;
  final String currentVersion;
  final AppReleaseInfo? latestRelease;
}

/// 基于 Downloader 平台的 App 更新检查与下载服务。
///
/// 构建时可通过 `--dart-define` 覆盖：
/// - `UPDATE_CHANNEL`: `downloader`（默认）或 `appstore`（关闭应用内更新检查）
/// - `DOWNLOADER_API_URL`: Downloader 后端 API 根地址
/// - `DOWNLOADER_APP_ID`: Downloader 应用 ID
/// - `DOWNLOADER_ANDROID_CHANNEL_ID`: Downloader Android 渠道 ID
class AppUpdateService {
  AppUpdateService({
    Dio? dio,
    Future<PackageInfo> Function()? packageInfoLoader,
    Future<SharedPreferences> Function()? prefsLoader,
    String? Function()? targetAbiResolver,
    String? apiBaseUrl,
    String? appId,
    String? androidChannelId,
  }) : _dio =
           dio ??
           Dio(
             BaseOptions(
               connectTimeout: const Duration(seconds: 10),
               receiveTimeout: const Duration(seconds: 10),
             ),
           ),
       _packageInfoLoader = packageInfoLoader ?? PackageInfo.fromPlatform,
       _prefsLoader = prefsLoader ?? SharedPreferences.getInstance,
       _targetAbiResolver = targetAbiResolver ?? currentTargetAbi,
       apiBaseUrl = (apiBaseUrl ?? defaultApiBaseUrl).replaceFirst(
         RegExp(r'/+$'),
         '',
       ),
       appId = appId ?? defaultAppId,
       androidChannelId = androidChannelId ?? defaultAndroidChannelId;

  static final AppUpdateService instance = AppUpdateService();

  static const String updateChannel = String.fromEnvironment(
    'UPDATE_CHANNEL',
    defaultValue: 'downloader',
  );

  static const String defaultApiBaseUrl = String.fromEnvironment(
    'DOWNLOADER_API_URL',
    defaultValue: 'https://appapi.xauat.site',
  );

  static const String defaultAppId = String.fromEnvironment(
    'DOWNLOADER_APP_ID',
    defaultValue: '67079a44-dbef-4c8d-b2b5-998ff509004a',
  );

  static const String defaultAndroidChannelId = String.fromEnvironment(
    'DOWNLOADER_ANDROID_CHANNEL_ID',
    defaultValue: '9e1a198a-a0c2-4017-b492-f2d0e5bee437',
  );

  static const String _ignoredVersionPrefsKey = 'app.update.ignored_version';
  static const List<String> _abiFallback = [
    'arm64-v8a',
    'armeabi-v7a',
    'x86_64',
    'x86',
  ];

  final Dio _dio;
  final Future<PackageInfo> Function() _packageInfoLoader;
  final Future<SharedPreferences> Function() _prefsLoader;
  final String? Function() _targetAbiResolver;
  final String apiBaseUrl;
  final String appId;
  final String androidChannelId;

  /// 是否应启用 Downloader 应用内更新检查。
  ///
  /// 仅在 Android 非应用商店渠道启用；iOS / macOS / Windows / Web 走各自商店或站点。
  static bool shouldCheckForUpdates({
    String? channelOverride,
    bool? isWebOverride,
    TargetPlatform? platformOverride,
  }) {
    final isWeb = isWebOverride ?? kIsWeb;
    final platform = platformOverride ?? defaultTargetPlatform;
    final channel = (channelOverride ?? updateChannel).trim().toLowerCase();

    if (isWeb || platform != TargetPlatform.android) {
      return false;
    }

    return channel != 'appstore';
  }

  Future<String> getCurrentVersionLabel() async {
    final info = await _packageInfoLoader();
    final build = info.buildNumber.trim();
    if (build.isEmpty) {
      return info.version;
    }
    return '${info.version}+$build';
  }

  Future<String?> getIgnoredVersion() async {
    final prefs = await _prefsLoader();
    return prefs.getString(_ignoredVersionPrefsKey);
  }

  Future<void> ignoreVersion(String version) async {
    final normalized = version.trim();
    if (normalized.isEmpty) return;
    final prefs = await _prefsLoader();
    await prefs.setString(_ignoredVersionPrefsKey, normalized);
  }

  Future<AppReleaseInfo?> fetchLatestRelease() async {
    if (apiBaseUrl.isEmpty || appId.isEmpty) {
      return null;
    }

    final url = '$apiBaseUrl/api/App/$appId/latest';
    final response = await _dio.get<dynamic>(
      url,
      queryParameters: androidChannelId.isNotEmpty
          ? {'channelId': androidChannelId}
          : null,
      options: Options(
        headers: const {'Accept': 'application/json'},
        validateStatus: (status) => status != null && (status < 300 || status == 404),
      ),
    );

    if (response.statusCode == 404 || response.data == null) {
      return null;
    }

    final data = response.data;
    if (data is! Map) {
      throw const FormatException('Unexpected Downloader latest version payload');
    }

    final release = AppReleaseInfo.fromJson(
      Map<String, dynamic>.from(data),
      targetAbi: _targetAbiResolver(),
    );
    return release.releaseId.isEmpty ? null : release;
  }

  /// 检查 Downloader 是否有可用更新。
  ///
  /// - [manual] 为 `false`（启动自动检查）时，若该版本已被用户忽略且非 `[强制更新]`，
  ///   将返回 `hasUpdate: false`；网络异常也会被吞掉并记日志。
  /// - [manual] 为 `true`（用户手动点击检查更新）时，忽略跳过记录并将网络错误抛出以便展示提示。
  Future<AppUpdateCheckResult> checkForUpdate({bool manual = false}) async {
    final packageInfo = await _packageInfoLoader();
    final currentVersion = packageInfo.version;

    try {
      final latest = await fetchLatestRelease();
      if (latest == null) {
        return AppUpdateCheckResult(
          hasUpdate: false,
          currentVersion: currentVersion,
        );
      }

      final newer = isVersionNewer(
        releaseVersion: latest.releaseId,
        currentVersion: packageInfo.version,
        currentBuildNumber: packageInfo.buildNumber,
      );
      if (!newer) {
        return AppUpdateCheckResult(
          hasUpdate: false,
          currentVersion: currentVersion,
          latestRelease: latest,
        );
      }

      if (!manual && !latest.isForced) {
        final ignored = await getIgnoredVersion();
        if (ignored != null && ignored == latest.releaseId) {
          return AppUpdateCheckResult(
            hasUpdate: false,
            currentVersion: currentVersion,
            latestRelease: latest,
          );
        }
      }

      return AppUpdateCheckResult(
        hasUpdate: true,
        currentVersion: currentVersion,
        latestRelease: latest,
      );
    } catch (error, stackTrace) {
      AppLogger.warn(
        'AppUpdateService',
        'Failed to check updates from Downloader',
        context: {'error': error.toString(), 'manual': manual},
      );
      if (manual) {
        Error.throwWithStackTrace(error, stackTrace);
      }
      return AppUpdateCheckResult(
        hasUpdate: false,
        currentVersion: currentVersion,
      );
    }
  }

  Future<bool> openDownloadUrl(AppReleaseInfo release) async {
    final url = release.downloadUrl?.trim();
    if (url == null || url.isEmpty) {
      return false;
    }

    final uri = Uri.tryParse(url);
    if (uri == null) {
      return false;
    }

    return launchUrl(uri, mode: LaunchMode.externalApplication);
  }

  /// 比较 Downloader 版本号（如 `1.2.0`、`v1.2.0`、`1.2.0+5`、`1.2.0.5`）
  /// 与当前安装的版本号和 buildNumber。
  static bool isVersionNewer({
    required String releaseVersion,
    required String currentVersion,
    required String currentBuildNumber,
  }) {
    final releaseParsed = _parseVersion(releaseVersion);
    final currentParsed = _parseVersion(currentVersion);
    if (releaseParsed == null || currentParsed == null) {
      return false;
    }

    final releaseSemver = releaseParsed.$1;
    final currentSemver = currentParsed.$1;
    final maxLen = releaseSemver.length > currentSemver.length
        ? releaseSemver.length
        : currentSemver.length;

    for (var i = 0; i < maxLen; i++) {
      final r = i < releaseSemver.length ? releaseSemver[i] : 0;
      final c = i < currentSemver.length ? currentSemver[i] : 0;
      if (r != c) {
        return r > c;
      }
    }

    final releaseBuild = releaseParsed.$2;
    if (releaseBuild == null) {
      return false;
    }
    final currentBuild =
        int.tryParse(currentBuildNumber.trim()) ?? currentParsed.$2 ?? 0;
    return releaseBuild > currentBuild;
  }

  static (List<int>, int?)? _parseVersion(String raw) {
    var normalized = raw.trim().replaceFirst(RegExp(r'^v', caseSensitive: false), '');
    if (normalized.isEmpty) return null;

    int? build;
    final plusIndex = normalized.indexOf('+');
    if (plusIndex >= 0) {
      build = int.tryParse(normalized.substring(plusIndex + 1).trim());
      if (build == null) return null;
      normalized = normalized.substring(0, plusIndex);
    }

    // 去掉预发布后缀（如 -beta.1），仅比较数字主版本段。
    final dashIndex = normalized.indexOf('-');
    if (dashIndex >= 0) {
      normalized = normalized.substring(0, dashIndex);
    }

    final parts = normalized.split('.');
    final numbers = <int>[];
    for (final part in parts) {
      final value = int.tryParse(part);
      if (value == null) return null;
      numbers.add(value);
    }
    if (numbers.isEmpty) return null;

    if (build == null && numbers.length > 3) {
      build = numbers[3];
      return (numbers.sublist(0, 3), build);
    }
    return (numbers, build);
  }

  /// 从 Downloader 返回的 `softs` 中挑选最适合当前设备 ABI 的 APK 下载链接。
  static String? selectDownloadUrl(
    List<AppReleaseAsset> assets, {
    String? targetAbi,
  }) {
    final candidates = <_ApkCandidate>[];
    for (final asset in assets) {
      final url = asset.softUrl.trim();
      if (url.isEmpty) continue;
      final haystack = '${asset.name} ${asset.description ?? ''} $url'
          .toLowerCase();
      if (!haystack.contains('.apk') && !url.toLowerCase().contains('apk')) {
        continue;
      }
      candidates.add(_ApkCandidate(url: url, haystack: haystack));
    }

    if (candidates.isEmpty) return null;

    final abi = targetAbi ?? currentTargetAbi();
    if (abi != null && abi.isNotEmpty) {
      for (final candidate in candidates) {
        if (_matchesAbi(candidate.haystack, abi)) {
          return candidate.url;
        }
      }
    }

    for (final fallbackAbi in _abiFallback) {
      for (final candidate in candidates) {
        if (_matchesAbi(candidate.haystack, fallbackAbi)) {
          return candidate.url;
        }
      }
    }

    return candidates.first.url;
  }

  static bool _matchesAbi(String haystack, String abi) {
    if (abi == 'x86') {
      return haystack.contains('x86') &&
          !haystack.contains('x86_64') &&
          !haystack.contains('x86-64');
    }
    return haystack.contains(abi);
  }
}

class _ApkCandidate {
  const _ApkCandidate({required this.url, required this.haystack});

  final String url;
  final String haystack;
}
