import 'dart:convert';
import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';

import 'app_logger.dart';
import 'auth_storage.dart';
import '../models/auth.dart';
import '../school/school_gateway.dart';
import '../school/school_scope.dart';

class ApiService {
  late final Dio dio;
  static final ApiService _instance = ApiService._internal();
  static const String _apiBaseUrlOverride =
      'https://lumalisapi.luckyfishes.site';
  /*'http://10.0.2.2:5053';  //---LocalDebug*/
  static const Duration _defaultTimeout = Duration(seconds: 15);
  static const Duration _uploadTimeout = Duration(minutes: 2);

  static String? _currentLocale;

  static String? get currentLocale => _currentLocale;

  static void setLocale(String locale) {
    _currentLocale = locale;
  }

  static String get baseUrl => _resolveBaseUrl();
  static const String _skipAuthExtraKey = 'skipAuth';
  static const String _skipUnauthorizedHandlerExtraKey =
      'skipUnauthorizedHandler';
  static const String _generationExtraKey = 'schoolGeneration';
  static const String _directExtraKey = 'directPath';
  static const String _requestLogIdExtraKey = 'requestLogId';
  static const String _requestStartedAtExtraKey = 'requestStartedAt';
  AuthStorage? _authStorage;

  /// 当前会话存储所属的学校；与目标学校不一致时不附带令牌。
  String? _authSlug;
  Future<void> Function()? _onUnauthorized;
  bool _isHandlingUnauthorized = false;
  Future<String?>? _refreshingAccessToken;
  late final SchoolGateway _gateway = SchoolGateway(_fetchForGateway);

  factory ApiService() => _instance;

  ApiService._internal() {
    dio = Dio(
      BaseOptions(
        baseUrl: _resolveBaseUrl(),
        connectTimeout: _defaultTimeout,
        receiveTimeout: _defaultTimeout,
      ),
    );

    dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: (options, handler) async {
          final scope = SchoolScope.instance;
          final generation =
              options.extra.putIfAbsent(
                    _generationExtraKey,
                    () => scope.generation,
                  )
                  as int;
          options.cancelToken ??= scope.cancelToken;
          try {
            if (options.extra[_directExtraKey] != true) {
              await _gateway.translate(options, scope.slug);
            }
          } on DioException catch (error) {
            return handler.reject(error);
          }

          final requestId = _buildRequestId();
          options.extra[_requestLogIdExtraKey] = requestId;
          options.extra[_requestStartedAtExtraKey] = DateTime.now();

          final shouldSkipAuth = options.extra[_skipAuthExtraKey] == true;
          String? token;
          try {
            token = shouldSkipAuth ? null : await _tokenFor(options.path);
          } on DioException catch (error) {
            return handler.reject(error);
          }
          if (generation != scope.generation) {
            return handler.reject(_staleError(options));
          }
          if (token != null && token.isNotEmpty) {
            options.headers['Authorization'] = 'Bearer $token';
          }

          if (_currentLocale != null && _currentLocale != 'zh') {
            options.headers['Accept-Language'] = _currentLocale;
          }

          AppLogger.info(
            'HTTP',
            'Request started',
            context: {
              'requestId': requestId,
              'method': options.method,
              'url': AppLogger.redactUri(options.uri),
              'query': options.queryParameters,
              'headers': _sanitizeHeaders(options.headers),
              'body': _stringifyPayload(options.data),
            },
          );
          return handler.next(options);
        },
        onResponse: (response, handler) {
          if (_isStale(response.requestOptions)) {
            return handler.reject(_staleError(response.requestOptions));
          }
          _gateway.mapResponse(response);
          final requestId =
              response.requestOptions.extra[_requestLogIdExtraKey] as String?;
          AppLogger.info(
            'HTTP',
            'Request completed',
            context: {
              'requestId': requestId,
              'method': response.requestOptions.method,
              'url': AppLogger.redactUri(response.requestOptions.uri),
              'statusCode': response.statusCode,
              'durationMs': _elapsedMs(response.requestOptions),
            },
          );
          return handler.next(response);
        },
        onError: (e, handler) async {
          if (_isStale(e.requestOptions)) {
            return handler.next(_staleError(e.requestOptions));
          }
          final requestId =
              e.requestOptions.extra[_requestLogIdExtraKey] as String?;
          final responseData = _extractResponseData(e.response?.data);
          final logContext = {
            'requestId': requestId,
            'method': e.requestOptions.method,
            'url': AppLogger.redactUri(e.requestOptions.uri),
            'statusCode': e.response?.statusCode,
            'durationMs': _elapsedMs(e.requestOptions),
            'query': e.requestOptions.queryParameters,
            'body': _stringifyPayload(e.requestOptions.data),
            'response': responseData,
          };

          if ((e.response?.statusCode ?? 0) >= 500) {
            AppLogger.error(
              'HTTP',
              'Request failed',
              context: logContext,
              error: e.error ?? e.message ?? e.type.name,
              stackTrace: e.stackTrace,
            );
          } else {
            AppLogger.warn(
              'HTTP',
              'Request failed',
              context: {...logContext, 'error': e.message ?? e.type.name},
            );
          }

          final shouldSkipUnauthorizedHandler =
              e.requestOptions.extra[_skipUnauthorizedHandlerExtraKey] == true;
          // 令牌可能属于平台账号等由调用方自行携带的会话，不在此处理。
          final sentToken = _bearerOf(e.requestOptions);
          final canRecover =
              !shouldSkipUnauthorizedHandler &&
              sentToken != null &&
              e.requestOptions.extra['retriedAfterRefresh'] != true;
          // 会话失效时，具体对象返回 404 而不是 401，因此向身份接口确认一次。
          final sessionRejected =
              canRecover &&
              (e.response?.statusCode == 401 ||
                  (e.response?.statusCode == 404 &&
                      await _isSessionRejected(sentToken)));

          if (sessionRejected) {
            final String? refreshedToken;
            try {
              refreshedToken = await _refreshAccessToken();
            } on DioException catch (failure) {
              // 断网或服务故障不代表会话失效，保留会话。
              return handler.next(failure);
            }
            if (_isStale(e.requestOptions)) {
              return handler.next(_staleError(e.requestOptions));
            }
            if (refreshedToken != null) {
              try {
                return handler.resolve(
                  await dio.fetch(
                    _retryOptions(e.requestOptions, refreshedToken),
                  ),
                );
              } on DioException catch (failure) {
                return handler.next(failure);
              }
            }
          }

          if ((e.response?.statusCode == 401 || sessionRejected) &&
              !shouldSkipUnauthorizedHandler &&
              !_isHandlingUnauthorized &&
              _onUnauthorized != null) {
            _isHandlingUnauthorized = true;
            try {
              await _onUnauthorized!.call();
            } finally {
              _isHandlingUnauthorized = false;
            }
          }
          return handler.next(e);
        },
      ),
    );
  }

  void configureAuth({
    required AuthStorage storage,
    Future<void> Function()? onUnauthorized,
  }) {
    _authStorage = storage;
    _authSlug = SchoolScope.instance.slug;
    _onUnauthorized = onUnauthorized;
    _refreshingAccessToken = null;
  }

  static bool _isStale(RequestOptions options) =>
      options.extra[_generationExtraKey] != SchoolScope.instance.generation;

  static DioException _staleError(RequestOptions options) => DioException(
    requestOptions: options,
    type: DioExceptionType.cancel,
    error: 'School or account changed',
  );

  static String? _bearerOf(RequestOptions options) =>
      options.headers['Authorization'] as String?;

  /// 只向会话所属学校发送令牌；账号接口接受学校会话。
  /// 即将到期的令牌先刷新，避免具体对象因会话失效而显示为不存在。
  Future<String?> _tokenFor(String path) async {
    final slug = SchoolScope.instance.slug;
    if (_authSlug != slug) return null;
    final target = RegExp(r'^/v2/s/([^/]+)/').firstMatch(path)?.group(1);
    if (target != null && target != slug) return null;
    if (path.startsWith('/v2/platform/') || path == '/v2/schools') return null;
    final token = await _authStorage?.readAccessToken();
    if (token != null && !_isExpiring(token)) return token;
    if ((await _authStorage?.readRefreshToken())?.isEmpty ?? true) return token;
    return _refreshAccessToken();
  }

  static bool _isExpiring(String token) {
    try {
      final claims = jsonDecode(
        utf8.decode(
          base64Url.decode(base64Url.normalize(token.split('.')[1])),
        ),
      );
      final expiry = (claims as Map<String, dynamic>)['exp'] as int;
      return DateTime.fromMillisecondsSinceEpoch(
        expiry * 1000,
      ).isBefore(DateTime.now().add(const Duration(seconds: 30)));
    } catch (_) {
      return token.isEmpty;
    }
  }

  Future<bool> _isSessionRejected(String bearer) async {
    try {
      await dio.get(
        '/v2/s/${SchoolScope.instance.slug}/Auth/me',
        options: anonymousOptions().copyWith(headers: {'Authorization': bearer}),
      );
      return false;
    } on DioException catch (error) {
      return error.response?.statusCode == 401;
    }
  }

  Future<Map<String, dynamic>> _fetchForGateway(String request) async {
    final post = request.startsWith('POST ');
    final response = await dio.request<Map<String, dynamic>>(
      post ? request.substring(5) : request,
      options: Options(method: post ? 'POST' : 'GET'),
    );
    return response.data!['data'] as Map<String, dynamic>;
  }

  /// 读取仅授权可见的附件；内容只保留在内存。
  Future<Uint8List> fetchPrivateBytes(String path) async {
    final response = await dio.get<List<int>>(
      path,
      options: Options(responseType: ResponseType.bytes),
    );
    return Uint8List.fromList(response.data!);
  }

  static Options anonymousOptions() {
    return Options(
      extra: {_skipAuthExtraKey: true, _skipUnauthorizedHandlerExtraKey: true},
    );
  }

  static Options uploadOptions({bool anonymous = false}) {
    return Options(
      sendTimeout: _uploadTimeout,
      receiveTimeout: _uploadTimeout,
      extra: anonymous
          ? {_skipAuthExtraKey: true, _skipUnauthorizedHandlerExtraKey: true}
          : null,
    );
  }

  /// 同一时刻只刷新一次。返回 null 表示会话已被明确拒绝；断网或服务故障时抛出异常。
  Future<String?> _refreshAccessToken() {
    final running = _refreshingAccessToken;
    if (running != null) return running;
    late final Future<String?> attempt;
    attempt = _renewSession().whenComplete(() {
      if (identical(_refreshingAccessToken, attempt)) {
        _refreshingAccessToken = null;
      }
    });
    return _refreshingAccessToken = attempt;
  }

  Future<String?> _renewSession() async {
    final storage = _authStorage;
    final generation = SchoolScope.instance.generation;
    final refreshToken = await storage?.readRefreshToken();
    if (storage == null || refreshToken == null || refreshToken.isEmpty) {
      return null;
    }

    final legacy =
        storage is LegacySessionStorage &&
        await (storage as LegacySessionStorage).isLegacySession();
    try {
      final response = await dio.post(
        legacy
            ? '/Auth/refresh'
            : '/v2/s/${SchoolScope.instance.slug}/Auth/refresh',
        data: RefreshRequest(
          refreshToken: refreshToken,
          deviceType: resolveDeviceType(),
        ).toJson(),
        options: anonymousOptions()..extra![_directExtraKey] = true,
      );
      final payload = (response.data as Map<String, dynamic>)['data'];
      final token = TokenDto.fromJson(payload as Map<String, dynamic>);
      if (token.accessToken == null || token.refreshToken == null) return null;
      if (generation != SchoolScope.instance.generation) return null;
      await storage.saveTokens(token);
      return token.accessToken;
    } on DioException catch (error) {
      final status = error.response?.statusCode;
      if (status == null || status == 429 || status >= 500) rethrow;
      if (generation == SchoolScope.instance.generation) {
        await _onUnauthorized?.call();
      }
      return null;
    }
  }

  RequestOptions _retryOptions(
    RequestOptions requestOptions,
    String accessToken,
  ) {
    final data = requestOptions.data;
    return requestOptions.copyWith(
      headers: {
        ...requestOptions.headers,
        'Authorization': 'Bearer $accessToken',
      },
      extra: {...requestOptions.extra, 'retriedAfterRefresh': true},
      data: data is FormData ? data.clone() : data,
    );
  }

  static String resolveDeviceType() {
    if (kIsWeb) {
      return 'Web';
    }

    switch (defaultTargetPlatform) {
      case TargetPlatform.android:
      case TargetPlatform.iOS:
        return 'Mobile';
      case TargetPlatform.macOS:
      case TargetPlatform.windows:
      case TargetPlatform.linux:
        return 'Desktop';
      case TargetPlatform.fuchsia:
        return 'Mobile';
    }
  }

  static String _resolveBaseUrl() {
    if (_apiBaseUrlOverride.isNotEmpty) {
      return _apiBaseUrlOverride;
    }

    if (kDebugMode) {
      return 'http://localhost:5053';
    }

    if (kIsWeb) {
      return 'http://localhost:5053';
    }

    switch (defaultTargetPlatform) {
      case TargetPlatform.android:
        return 'http://10.0.2.2:5053';
      case TargetPlatform.iOS:
      case TargetPlatform.macOS:
      case TargetPlatform.windows:
      case TargetPlatform.linux:
        return 'http://localhost:5053';
      case TargetPlatform.fuchsia:
        return 'http://localhost:5053';
    }
  }

  static String _buildRequestId() {
    final millis = DateTime.now().millisecondsSinceEpoch;
    final micros = DateTime.now().microsecondsSinceEpoch.remainder(1000);
    return '$millis-$micros';
  }

  static int? _elapsedMs(RequestOptions options) {
    final startedAt = options.extra[_requestStartedAtExtraKey];
    if (startedAt is! DateTime) {
      return null;
    }
    return DateTime.now().difference(startedAt).inMilliseconds;
  }

  static Map<String, Object?> _sanitizeHeaders(Map<String, dynamic> headers) {
    return headers.map((key, value) {
      final isSensitive = key.toLowerCase() == 'authorization';
      return MapEntry(key, isSensitive ? '<redacted>' : value);
    });
  }

  static Object? _extractResponseData(dynamic data) {
    if (data == null) {
      return null;
    }

    if (data is List<int>) return '<${data.length} bytes>';

    if (data is String) {
      try {
        return jsonDecode(data);
      } catch (_) {
        return data;
      }
    }

    return data;
  }

  static Object? _stringifyPayload(dynamic data) {
    if (data == null) {
      return null;
    }

    if (data is FormData) {
      return {
        'fields': {for (final field in data.fields) field.key: field.value},
        'files': [
          for (final file in data.files)
            {
              'field': file.key,
              'filename': file.value.filename,
              'contentType': file.value.contentType?.toString(),
            },
        ],
      };
    }

    return _extractResponseData(data);
  }
}
