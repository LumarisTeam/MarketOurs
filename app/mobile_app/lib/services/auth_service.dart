import 'dart:convert';
import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:dio/dio.dart';

import '../models/api_response.dart';
import '../models/auth.dart';
import '../models/user.dart';
import '../school/school_models.dart';
import '../school/school_scope.dart';
import 'api_service.dart';

class AuthService {
  final _api = ApiService().dio;

  static String get _school => '/v2/s/${SchoolScope.instance.slug}';

  /// 登录类接口：成功时返回令牌；尚未入校时抛出 [SchoolEnrollmentRequired]。
  Future<ApiResponse<TokenDto>> _authenticate(
    String path,
    Map<String, dynamic> data,
  ) async {
    final response = await _api.post(
      '$_school$path',
      data: data,
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse<TokenDto>.fromJson(response.data, tokenFromOutcome);
  }

  static Map<String, dynamic> _withoutNulls(Map<String, dynamic> data) =>
      data..removeWhere((_, value) => value == null);

  Future<ApiResponse<TokenDto>> login(LoginRequest request) =>
      _authenticate('/Auth/login', request.toJson());

  Future<ApiResponse> sendLoginCode(SendCodeRequest request) async {
    final response = await _api.post(
      '$_school/Auth/send-login-code',
      data: request.toJson(),
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse<TokenDto>> loginByCode(LoginByCodeRequest request) =>
      _authenticate('/Auth/login-by-code', _withoutNulls(request.toJson()));

  Future<ApiResponse<TokenDto>> verifyRegistrationCode({
    required String flowId,
    required String account,
    required String code,
  }) => _authenticate('/Auth/register/verify', {
    'flowId': flowId,
    'account': account,
    'code': code,
    'deviceType': ApiService.resolveDeviceType(),
  });

  /// 第三方登录回跳只带一次性兑换码。
  Future<ApiResponse<TokenDto>> exchangeExternalCode(
    String code, {
    required String codeVerifier,
  }) =>
      _authenticate('/Auth/exchange', {
        'code': code,
        'codeVerifier': codeVerifier,
        'deviceType': ApiService.resolveDeviceType(),
      });

  Future<ApiResponse<TokenDto>> confirmMembership({
    required String ticket,
    String? inviteCode,
  }) => _authenticate(
    '/memberships/confirm',
    _withoutNulls({
      'ticket': ticket,
      'inviteCode': inviteCode,
      'deviceType': ApiService.resolveDeviceType(),
    }),
  );

  /// 发送注册验证码，返回本次注册的流程标识。
  Future<ApiResponse<String>> register(UserCreateDto request) async {
    final response = await _api.post(
      '$_school/Auth/register',
      data: {
        'account': request.account,
        'password': request.password,
        'name': request.name,
        'captchaToken': request.captchaToken,
      },
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse<String>.fromJson(response.data, flowIdOf);
  }

  static String flowIdOf(Object? data) =>
      (data as Map<String, dynamic>?)?['flowId'] as String? ?? '';

  /// 旧接口，只服务西建大；新版注册在提交时即发送验证码。
  Future<ApiResponse> sendRegistrationCode(String regToken, {String? captchaToken}) async {
    final response = await _api.post(
      '/Auth/send-registration-code',
      data: {'regToken': regToken, 'captchaToken': captchaToken},
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  /// 旧接口，只服务西建大。见 [verifyRegistrationCode]。
  Future<ApiResponse<UserDto>> verifyRegistration(
    VerifyRegistrationRequest request,
  ) async {
    final response = await _api.post(
      '/Auth/verify-registration',
      data: request.toJson(),
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse<UserDto>.fromJson(
      response.data,
      (json) => UserDto.fromJson(json as Map<String, dynamic>),
    );
  }

  Future<ApiResponse<TokenDto>> refresh(RefreshRequest request) async {
    final response = await _api.post(
      '/Auth/refresh',
      data: request.toJson(),
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse<TokenDto>.fromJson(
      response.data,
      (json) => TokenDto.fromJson(json as Map<String, dynamic>),
    );
  }

  Future<ApiResponse> logout({String deviceType = 'Web'}) async {
    final response = await _api.post(
      '/Auth/logout',
      queryParameters: {'deviceType': deviceType},
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse<UserDto>> getInfo() async {
    final response = await _api.get('/Auth/info');
    return ApiResponse<UserDto>.fromJson(
      response.data,
      (json) => UserDto.fromJson(json as Map<String, dynamic>),
    );
  }

  Future<ApiResponse> verifyEmail({String? token, String? code}) async {
    final response = await _api.get(
      '/Auth/verify-email',
      queryParameters: {'token': token, 'code': code}
        ..removeWhere((_, value) => value == null),
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse> verifyPhone({String? token, required String code}) async {
    final response = await _api.post(
      '/Auth/verify-phone',
      queryParameters: {'token': token, 'code': code}
        ..removeWhere((_, value) => value == null),
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse> forgotPassword(ForgotPasswordRequest request) async {
    final response = await _api.post(
      '/v2/account/password/forgot',
      data: request.toJson(),
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse> resetPassword(ResetPasswordRequest request) async {
    final response = await _api.post(
      '/v2/account/password/reset',
      data: {
        'flowId': request.flowId ?? '',
        'account': request.account,
        'code': request.token,
        'newPassword': request.newPassword,
      },
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse> resendVerification(ForgotPasswordRequest request) async {
    final response = await _api.post(
      '/Auth/resend-verification',
      data: request.toJson(),
      options: ApiService.anonymousOptions(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse> sendEmailCode({String purpose = 'verification'}) async {
    final encodedPurpose = Uri.encodeQueryComponent(purpose);
    final response = await _api.post(
      '/Auth/send-email-code?purpose=$encodedPurpose',
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse> sendPhoneCode() async {
    final response = await _api.post('/Auth/send-phone-code');
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<ApiResponse> verifyEmailCode(VerifyCodeRequest request) async {
    final response = await _api.post(
      '/Auth/verify-email-code',
      data: request.toJson(),
    );
    return ApiResponse.fromJson(response.data, (json) => json);
  }

  Future<List<String>> getExternalProviders() async {
    final response = await _api.get(
      '/v2/auth/external-providers',
      options: ApiService.anonymousOptions(),
    );
    final parsed = ApiResponse<List<String>>.fromJson(
      response.data,
      (json) => (json as List<dynamic>).whereType<String>().toList(),
    );
    return parsed.data ?? const <String>[];
  }

  /// 令牌从不进入地址；绑定另见 `SchoolService.bindIdentity`。
  String buildExternalLoginUrl({
    required String provider,
    required String returnUrl,
    required String codeVerifier,
  }) => Uri.parse('${ApiService.baseUrl}$_school/Auth/external-login').replace(
    queryParameters: {
      'provider': provider,
      'returnUrl': returnUrl,
      'codeChallenge': oauthChallenge(codeVerifier),
      'deviceType': ApiService.resolveDeviceType(),
    },
  ).toString();

  /// 第三方登录的发起方校验值（PKCE S256），只保存在发起页面的内存中。
  static String createOAuthVerifier() {
    final random = Random.secure();
    return base64Url
        .encode(List.generate(32, (_) => random.nextInt(256)))
        .replaceAll('=', '');
  }

  static String oauthChallenge(String verifier) => base64Url
      .encode(sha256.convert(ascii.encode(verifier)).bytes)
      .replaceAll('=', '');

  static String get oauthCallbackPath => '/oauth-callback';

  static String get oauthCallbackUrl =>
      '${ApiService.baseUrl}$oauthCallbackPath';

  static String get mobileOAuthCallbackScheme => 'marketours';

  static String get mobileOAuthCallbackHost => 'oauth-callback';

  static String get mobileOAuthCallbackUrl =>
      '$mobileOAuthCallbackScheme://$mobileOAuthCallbackHost';

  static bool isOAuthCallback(Uri uri) {
    final isMobileCallback =
        uri.scheme == mobileOAuthCallbackScheme &&
        uri.host == mobileOAuthCallbackHost;
    final isWebCallback = uri.toString().startsWith(oauthCallbackUrl);
    return isMobileCallback || isWebCallback;
  }

  static Options _captchaOptions() {
    final base = ApiService.anonymousOptions();
    return base.copyWith(
      sendTimeout: const Duration(seconds: 20),
      receiveTimeout: const Duration(seconds: 30),
    );
  }

  Future<CaptchaChallenge> getCaptchaChallenge({
    required CaptchaScene scene,
    required String channel,
  }) async {
    final response = await _api.get(
      '/v2/auth/captcha-challenge',
      queryParameters: {'scene': scene.value, 'channel': channel},
      options: _captchaOptions(),
    );
    return CaptchaChallenge.fromJson(
      response.data['data'] as Map<String, dynamic>,
    );
  }

  Future<String> verifyCaptcha({
    required String token,
    required int x,
    required CaptchaScene scene,
    required String channel,
  }) async {
    final response = await _api.post(
      '/v2/auth/verify-captcha',
      data: {'token': token, 'x': x, 'scene': scene.value, 'channel': channel},
      options: _captchaOptions(),
    );
    return response.data['data'] as String;
  }
}

enum CaptchaScene {
  register('register'),
  login('login'),
  passwordReset('password_reset');

  const CaptchaScene(this.value);

  final String value;
}

class CaptchaChallenge {
  final String token;
  final String backgroundImage;
  final String puzzleImage;
  final int puzzleWidth;
  final int puzzleHeight;
  final int puzzleY;
  final int width;
  final int height;

  CaptchaChallenge({
    required this.token,
    required this.backgroundImage,
    required this.puzzleImage,
    required this.puzzleWidth,
    required this.puzzleHeight,
    required this.puzzleY,
    this.width = 300,
    this.height = 160,
  });

  factory CaptchaChallenge.fromJson(Map<String, dynamic> json) {
    return CaptchaChallenge(
      token: json['token'] as String,
      backgroundImage: json['backgroundImage'] as String,
      puzzleImage: json['puzzleImage'] as String,
      puzzleWidth: json['puzzleWidth'] as int,
      puzzleHeight: json['puzzleHeight'] as int,
      puzzleY: json['puzzleY'] as int,
      width: json['width'] as int? ?? 300,
      height: json['height'] as int? ?? 160,
    );
  }
}
