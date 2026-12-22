import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mobile_app/services/app_update_service.dart';
import 'package:package_info_plus/package_info_plus.dart';
import 'package:shared_preferences/shared_preferences.dart';

class _StubHttpClientAdapter implements HttpClientAdapter {
  _StubHttpClientAdapter(this.handler);

  final ResponseBody Function(RequestOptions options) handler;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    return handler(options);
  }

  @override
  void close({bool force = false}) {}
}

Dio _mockDio(int statusCode, String jsonBody) {
  final dio = Dio();
  dio.httpClientAdapter = _StubHttpClientAdapter(
    (_) => ResponseBody.fromString(
      jsonBody,
      statusCode,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    ),
  );
  return dio;
}

PackageInfo _packageInfo({
  String version = '1.0.0',
  String buildNumber = '1',
}) {
  return PackageInfo(
    appName: '光汇',
    packageName: 'com.luckyfish.lumalis',
    version: version,
    buildNumber: buildNumber,
  );
}

void main() {
  group('AppUpdateService.isVersionNewer', () {
    test('compares semantic versions with optional v prefix', () {
      expect(
        AppUpdateService.isVersionNewer(
          releaseVersion: '1.0.1',
          currentVersion: '1.0.0',
          currentBuildNumber: '1',
        ),
        isTrue,
      );
      expect(
        AppUpdateService.isVersionNewer(
          releaseVersion: 'v1.2.0',
          currentVersion: '1.1.9',
          currentBuildNumber: '99',
        ),
        isTrue,
      );
      expect(
        AppUpdateService.isVersionNewer(
          releaseVersion: '1.0.0',
          currentVersion: '1.0.0',
          currentBuildNumber: '1',
        ),
        isFalse,
      );
      expect(
        AppUpdateService.isVersionNewer(
          releaseVersion: '0.9.9',
          currentVersion: '1.0.0',
          currentBuildNumber: '1',
        ),
        isFalse,
      );
    });

    test('compares build number when semantic versions match', () {
      expect(
        AppUpdateService.isVersionNewer(
          releaseVersion: '1.0.0+2',
          currentVersion: '1.0.0',
          currentBuildNumber: '1',
        ),
        isTrue,
      );
      expect(
        AppUpdateService.isVersionNewer(
          releaseVersion: '1.0.0.2',
          currentVersion: '1.0.0',
          currentBuildNumber: '2',
        ),
        isFalse,
      );
    });

    test('returns false for invalid version strings', () {
      expect(
        AppUpdateService.isVersionNewer(
          releaseVersion: 'invalid',
          currentVersion: '1.0.0',
          currentBuildNumber: '1',
        ),
        isFalse,
      );
    });
  });

  group('AppUpdateService.selectDownloadUrl', () {
    AppReleaseAsset apk(String fileName) => AppReleaseAsset(
      name: 'Downloader $fileName',
      softUrl: 'https://appapi.xauat.site/files/downloader/uploads/software/$fileName',
      description: fileName,
      channelId: AppUpdateService.defaultAndroidChannelId,
      channelName: 'Android',
    );

    test('picks matching device ABI when available', () {
      final url = AppUpdateService.selectDownloadUrl(
        [
          apk('app-x86_64-release.apk'),
          apk('app-armeabi-v7a-release.apk'),
          apk('app-arm64-v8a-release.apk'),
        ],
        targetAbi: 'armeabi-v7a',
      );

      expect(
        url,
        'https://appapi.xauat.site/files/downloader/uploads/software/app-armeabi-v7a-release.apk',
      );
    });

    test('does not match x86_64 when target ABI is x86', () {
      final url = AppUpdateService.selectDownloadUrl(
        [
          apk('app-x86_64-release.apk'),
          apk('app-arm64-v8a-release.apk'),
          apk('app-x86-release.apk'),
        ],
        targetAbi: 'x86',
      );

      expect(
        url,
        'https://appapi.xauat.site/files/downloader/uploads/software/app-x86-release.apk',
      );
    });

    test('falls back to arm64-v8a when device ABI is unknown', () {
      final url = AppUpdateService.selectDownloadUrl(
        [
          apk('app-x86_64-release.apk'),
          apk('app-arm64-v8a-release.apk'),
        ],
        targetAbi: '',
      );

      expect(
        url,
        'https://appapi.xauat.site/files/downloader/uploads/software/app-arm64-v8a-release.apk',
      );
    });

    test('ignores non-APK assets', () {
      final url = AppUpdateService.selectDownloadUrl(
        [
          const AppReleaseAsset(
            name: 'Release Notes',
            softUrl: 'https://appapi.xauat.site/files/notes.txt',
          ),
          apk('app-arm64-v8a-release.apk'),
        ],
        targetAbi: 'arm64-v8a',
      );

      expect(
        url,
        'https://appapi.xauat.site/files/downloader/uploads/software/app-arm64-v8a-release.apk',
      );
    });
  });

  group('AppUpdateService.shouldCheckForUpdates', () {
    test('enabled only on Android when channel is not appstore', () {
      expect(
        AppUpdateService.shouldCheckForUpdates(
          channelOverride: 'downloader',
          isWebOverride: false,
          platformOverride: TargetPlatform.android,
        ),
        isTrue,
      );
      expect(
        AppUpdateService.shouldCheckForUpdates(
          channelOverride: 'appstore',
          isWebOverride: false,
          platformOverride: TargetPlatform.android,
        ),
        isFalse,
      );
      expect(
        AppUpdateService.shouldCheckForUpdates(
          channelOverride: 'downloader',
          isWebOverride: false,
          platformOverride: TargetPlatform.iOS,
        ),
        isFalse,
      );
      expect(
        AppUpdateService.shouldCheckForUpdates(
          channelOverride: 'downloader',
          isWebOverride: true,
          platformOverride: TargetPlatform.android,
        ),
        isFalse,
      );
    });
  });

  group('AppUpdateService.checkForUpdate', () {
    const samplePayload = '''
{
  "appId": "67079a44-dbef-4c8d-b2b5-998ff509004a",
  "appName": "光汇",
  "releaseId": "1.1.0",
  "releaseDate": "2026-12-22T15:00:00Z",
  "context": "1. 新增功能\\n2. 修复问题",
  "softs": [
    {
      "id": "soft-1",
      "name": "Downloader app-armeabi-v7a-release.apk",
      "softUrl": "https://appapi.xauat.site/files/downloader/uploads/software/app-armeabi-v7a-release.apk",
      "description": "app-armeabi-v7a-release.apk",
      "channel": { "id": "9e1a198a-a0c2-4017-b492-f2d0e5bee437", "name": "Android" }
    },
    {
      "id": "soft-2",
      "name": "Downloader app-arm64-v8a-release.apk",
      "softUrl": "https://appapi.xauat.site/files/downloader/uploads/software/app-arm64-v8a-release.apk",
      "description": "app-arm64-v8a-release.apk",
      "channel": { "id": "9e1a198a-a0c2-4017-b492-f2d0e5bee437", "name": "Android" }
    }
  ]
}
''';

    setUp(() {
      SharedPreferences.setMockInitialValues({});
    });

    test('returns hasUpdate=true with ABI-matched downloadUrl when newer', () async {
      final service = AppUpdateService(
        dio: _mockDio(200, samplePayload),
        packageInfoLoader: () async => _packageInfo(version: '1.0.0'),
        targetAbiResolver: () => 'arm64-v8a',
      );

      final result = await service.checkForUpdate();

      expect(result.hasUpdate, isTrue);
      expect(result.latestRelease?.releaseId, '1.1.0');
      expect(
        result.latestRelease?.downloadUrl,
        'https://appapi.xauat.site/files/downloader/uploads/software/app-arm64-v8a-release.apk',
      );
    });

    test('treats 404 (no releases published yet) as up to date', () async {
      final service = AppUpdateService(
        dio: _mockDio(404, '{"status":404,"title":"Not Found"}'),
        packageInfoLoader: () async => _packageInfo(version: '1.0.0'),
      );

      final result = await service.checkForUpdate(manual: true);

      expect(result.hasUpdate, isFalse);
      expect(result.latestRelease, isNull);
    });

    test('respects ignored version on automatic check but not manual check', () async {
      final service = AppUpdateService(
        dio: _mockDio(200, samplePayload),
        packageInfoLoader: () async => _packageInfo(version: '1.0.0'),
        targetAbiResolver: () => 'arm64-v8a',
      );

      await service.ignoreVersion('1.1.0');

      final autoResult = await service.checkForUpdate(manual: false);
      expect(autoResult.hasUpdate, isFalse);

      final manualResult = await service.checkForUpdate(manual: true);
      expect(manualResult.hasUpdate, isTrue);
    });

    test('does not skip forced update even when version was ignored', () async {
      final forcedPayload = samplePayload.replaceFirst(
        '1. 新增功能',
        '[强制更新] 1. 安全修复',
      );
      final service = AppUpdateService(
        dio: _mockDio(200, forcedPayload),
        packageInfoLoader: () async => _packageInfo(version: '1.0.0'),
        targetAbiResolver: () => 'arm64-v8a',
      );

      await service.ignoreVersion('1.1.0');

      final autoResult = await service.checkForUpdate(manual: false);
      expect(autoResult.hasUpdate, isTrue);
      expect(autoResult.latestRelease?.isForced, isTrue);
    });
  });
}
