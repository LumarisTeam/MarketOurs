import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/api_response.dart';
import '../models/auth.dart';
import '../models/auth_session.dart';
import '../models/user.dart';
import '../school/school_drafts.dart';
import '../school/school_models.dart';
import '../school/school_scope.dart';
import '../services/api_service.dart';
import '../services/auth_service.dart';
import '../services/auth_storage.dart';
import '../services/error_messages.dart';
import '../services/push_notification_service.dart';
import '../services/user_service.dart';
import 'post_feed_provider.dart';

enum AuthStatus { unknown, unauthenticated, authenticated }

class AuthState {
  const AuthState({
    required this.status,
    this.session,
    this.isSubmitting = false,
    this.errorMessage,
  });

  final AuthStatus status;
  final AuthSession? session;
  final bool isSubmitting;
  final String? errorMessage;

  UserDto? get user => session?.user;

  AuthState copyWith({
    AuthStatus? status,
    AuthSession? session,
    bool? isSubmitting,
    String? errorMessage,
    bool clearError = false,
  }) {
    return AuthState(
      status: status ?? this.status,
      session: session ?? this.session,
      isSubmitting: isSubmitting ?? this.isSubmitting,
      errorMessage: clearError ? null : (errorMessage ?? this.errorMessage),
    );
  }

  factory AuthState.unauthenticated({String? errorMessage}) {
    return AuthState(
      status: AuthStatus.unauthenticated,
      errorMessage: errorMessage,
    );
  }

  factory AuthState.authenticated(AuthSession session) {
    return AuthState(status: AuthStatus.authenticated, session: session);
  }
}

final authStorageProvider = Provider<AuthStorage>((ref) => SecureAuthStorage());

final authServiceProvider = Provider<AuthService>((ref) => AuthService());
final userServiceProvider = Provider<UserService>((ref) => UserService());

final externalOAuthProvidersProvider = FutureProvider<List<String>>((
  ref,
) async {
  try {
    return await ref.watch(authServiceProvider).getExternalProviders();
  } catch (_) {
    return const <String>[];
  }
});

final authControllerProvider = AsyncNotifierProvider<AuthController, AuthState>(
  AuthController.new,
);

class AuthController extends AsyncNotifier<AuthState> {
  AuthStorage get _storage => ref.read(authStorageProvider);

  AuthService get _authService => ref.read(authServiceProvider);

  UserService get _userService => ref.read(userServiceProvider);

  /// 最近一次登录得到的入校凭证或所属学校；只存在于内存。
  SchoolEnrollmentRequired? get pendingEnrollment => _pendingEnrollment;
  SchoolEnrollmentRequired? _pendingEnrollment;

  /// 验证码流程的标识，与账号对应。
  String? _loginFlow;
  String? _resetFlow;
  UserCreateDto? _registration;

  @override
  Future<AuthState> build() async {
    ApiService().configureAuth(
      storage: _storage,
      onUnauthorized: _handleUnauthorized,
    );

    final session = await _storage.readSession();
    if (session == null || !session.hasToken) {
      if (session != null) {
        await _clearStoredSessionSafely();
      }
      return AuthState.unauthenticated();
    }

    // 乐观认证:本地已缓存用户信息时立即放行进入首页,真正的令牌校验放到
    // 后台静默执行,避免启动时阻塞在加载页等待一次网络往返(原先的瓶颈)。
    if (session.user != null) {
      ref.read(homeFeedProvider);
      _validateSessionInBackground(session);
      return AuthState.authenticated(session);
    }

    // 无本地用户缓存(极少见):仍需等待网络获取用户信息后再放行。
    try {
      final user = await _restoreUserFromSession(session);
      final latestSession = await _storage.readSession();
      final restoredSession = (latestSession ?? session).copyWith(user: user);
      await _storage.saveUser(user);

      ref.read(homeFeedProvider);

      return AuthState.authenticated(restoredSession);
    } catch (error) {
      // 断网时保留会话，恢复连接后重新打开即可。
      if (_isSessionLost(error)) await _clearStoredSessionSafely();
      return AuthState.unauthenticated();
    }
  }

  /// 网络故障、服务故障与切校取消都不代表会话失效。
  static bool _isSessionLost(Object error) =>
      error is! DioException ||
      error.response?.statusCode == 401 ||
      error.response?.statusCode == 403;

  /// 后台静默校验会话有效性:成功则用最新用户信息刷新状态;若令牌彻底失效则登出。
  /// 整个过程不阻塞首屏渲染。
  Future<void> _validateSessionInBackground(AuthSession session) async {
    final storage = _storage;
    final generation = SchoolScope.instance.generation;
    try {
      final user = await _restoreUserFromSession(session);
      if (!ref.mounted || generation != SchoolScope.instance.generation) return;
      await storage.saveUser(user);
      final latestSession = await storage.readSession();
      final updatedSession = (latestSession ?? session).copyWith(user: user);

      // 仅在仍处于已认证状态时更新,避免覆盖期间用户的登出等操作。
      if (!ref.mounted) return;
      final current = state.asData?.value;
      if (current != null && current.status == AuthStatus.authenticated) {
        state = AsyncData(AuthState.authenticated(updatedSession));
      }
    } catch (error) {
      if (!_isSessionLost(error) ||
          !ref.mounted ||
          generation != SchoolScope.instance.generation) {
        return;
      }
      await _handleUnauthorized();
    }
  }

  Future<bool> login({required String account, required String password}) =>
      _signIn(
        () => _authService.login(
          LoginRequest(
            account: account,
            password: password,
            deviceType: ApiService.resolveDeviceType(),
          ),
        ),
      );

  /// 各种登录方式的共同后续：保存令牌、读取成员资料、绑定推送设备。
  Future<bool> _signIn(
    Future<ApiResponse<TokenDto>> Function() authenticate,
  ) async {
    final current = state.asData?.value ?? AuthState.unauthenticated();
    state = AsyncData(current.copyWith(isSubmitting: true, clearError: true));
    _pendingEnrollment = null;
    var savedTokens = false;

    try {
      final response = await authenticate();
      final token = response.data;
      if (token?.accessToken == null || token?.refreshToken == null) {
        throw Exception(
          response.message ?? 'Login failed, please try again later',
        );
      }

      // 游客期间的请求结果不含个人状态，不能留给新账号。
      SchoolScope.instance.invalidate();
      await _storage.saveTokens(token!);
      savedTokens = true;
      final user = await _fetchCurrentUser();
      await _storage.saveUser(user);

      state = AsyncData(
        AuthState.authenticated(
          AuthSession(
            accessToken: token.accessToken,
            refreshToken: token.refreshToken,
            user: user,
          ),
        ),
      );
      await PushNotificationService.instance.syncCurrentToken();
      return true;
    } on SchoolEnrollmentRequired catch (required) {
      _pendingEnrollment = required;
      state = AsyncData(current.copyWith(isSubmitting: false));
      return false;
    } catch (error) {
      if (savedTokens) await _clearStoredSessionSafely();
      if (!ref.mounted) return false;
      state = AsyncData(
        savedTokens
            ? AuthState.unauthenticated(errorMessage: _normalizeError(error))
            : current.copyWith(
                isSubmitting: false,
                errorMessage: _normalizeError(error),
              ),
      );
      return false;
    }
  }

  Future<bool> confirmMembership({String? inviteCode}) {
    final ticket = _pendingEnrollment?.ticket;
    final pending = _pendingEnrollment;
    if (ticket == null) return Future.value(false);
    return _signIn(
      () => _authService.confirmMembership(
        ticket: ticket,
        inviteCode: inviteCode,
      ),
    ).then((success) {
      // 邀请码有误时凭证仍然有效，可以重试。
      if (!success) _pendingEnrollment ??= pending;
      return success;
    });
  }

  Future<void> sendLoginCode({required String account, String? captchaToken}) async {
    try {
      final response = await _authService.sendLoginCode(
        SendCodeRequest(account: account, captchaToken: captchaToken),
      );
      _loginFlow = AuthService.flowIdOf(response.data);
    } catch (error) {
      final current = state.asData?.value ?? AuthState.unauthenticated();
      state = AsyncData(current.copyWith(errorMessage: _normalizeError(error)));
      rethrow;
    }
  }

  Future<bool> loginByCode({required String account, required String code}) =>
      _signIn(
        () => _authService.loginByCode(
          LoginByCodeRequest(
            account: account,
            code: code,
            deviceType: ApiService.resolveDeviceType(),
            flowId: _loginFlow,
          ),
        ),
      );

  /// 发送注册验证码，返回流程标识。
  Future<String> register({
    required String account,
    required String password,
    required String name,
    required String captchaToken,
  }) async {
    final request = UserCreateDto(
      account: account,
      password: password,
      name: name,
      captchaToken: captchaToken,
    );
    var flowId = '';
    await _runGuestAction(() async {
      flowId = (await _authService.register(request)).data ?? '';
      if (flowId.isEmpty) throw Exception('Registration failed');
    });
    _registration = request;
    return flowId;
  }

  /// 以同一份注册信息重新发送验证码。
  Future<String> resendRegistrationCode(String captchaToken) {
    final request = _registration;
    if (request == null) throw StateError('No registration in progress');
    return register(
      account: request.account,
      password: request.password,
      name: request.name,
      captchaToken: captchaToken,
    );
  }

  Future<bool> verifyRegistration({
    required String flowId,
    required String account,
    required String code,
  }) => _signIn(
    () => _authService.verifyRegistrationCode(
      flowId: flowId,
      account: account,
      code: code,
    ),
  );

  Future<void> forgotPassword({
    required String account,
    String? captchaToken,
  }) => _runGuestAction(() async {
    final response = await _authService.forgotPassword(
      ForgotPasswordRequest(account: account, captchaToken: captchaToken),
    );
    _resetFlow = AuthService.flowIdOf(response.data);
  });

  Future<void> resetPassword({
    required String token,
    required String newPassword,
    String? account,
  }) => _runGuestAction(
    () => _authService.resetPassword(
      ResetPasswordRequest(
        token: token,
        newPassword: newPassword,
        account: account,
        flowId: _resetFlow,
      ),
    ),
  );

  /// 服务端登出同时解除推送绑定；断网时本机仍会退出。
  Future<void> logout({String? location}) async {
    final current = state.asData?.value ?? AuthState.unauthenticated();
    state = AsyncData(current.copyWith(isSubmitting: true, clearError: true));

    try {
      await _authService
          .logout(deviceType: ApiService.resolveDeviceType())
          .timeout(const Duration(seconds: 5));
    } catch (_) {
      // Clearing local session takes priority over logout request failures.
    }

    await _endLocalSession(current.user, location: location);
  }

  Future<void> _endLocalSession(UserDto? user, {String? location}) async {
    PushNotificationService.instance.forgetRegisteredToken();
    await _clearStoredSessionSafely();
    if (user != null) unawaited(SchoolDrafts(user.id).clear());
    if (!ref.mounted) return;
    state = AsyncData(AuthState.unauthenticated());
    SchoolScope.instance.restart(location: location);
  }

  Future<UserDto?> refreshProfile() async {
    final current = state.asData?.value;
    if (current == null || current.session == null) {
      return null;
    }

    try {
      final response = await _userService.getProfile();
      final user = response.data;
      if (user == null) {
        throw Exception(response.message ?? 'Failed to load profile');
      }

      final nextSession = current.session!.copyWith(user: user);
      await _storage.saveUser(user);
      state = AsyncData(current.copyWith(session: nextSession));
      return user;
    } catch (error) {
      state = AsyncData(current.copyWith(errorMessage: _normalizeError(error)));
      rethrow;
    }
  }

  Future<UserDto> updateProfile(UserUpdateDto request) async {
    final current = state.asData?.value;
    if (current == null || current.session == null) {
      throw Exception('Please sign in first');
    }

    state = AsyncData(current.copyWith(isSubmitting: true, clearError: true));
    try {
      final response = await _userService.updateProfile(request);
      // 校内资料不含邮箱等账号信息；西建大从旧接口重新读取。
      final user = SchoolScope.instance.slug == legacySchoolSlug
          ? (await _userService.getProfile()).data
          : response.data;
      if (user == null) {
        throw Exception(response.message ?? 'Profile update failed');
      }

      final nextSession = current.session!.copyWith(user: user);
      await _storage.saveUser(user);
      state = AsyncData(
        current.copyWith(
          session: nextSession,
          isSubmitting: false,
          clearError: true,
        ),
      );
      return user;
    } catch (error) {
      state = AsyncData(
        current.copyWith(
          isSubmitting: false,
          errorMessage: _normalizeError(error),
        ),
      );
      rethrow;
    }
  }

  Future<void> changePassword({
    required String oldPassword,
    required String newPassword,
  }) async {
    final current = state.asData?.value;
    if (current == null || current.session == null) {
      throw Exception('Please sign in first');
    }

    state = AsyncData(current.copyWith(isSubmitting: true, clearError: true));
    try {
      await _userService.changePassword(
        ChangePasswordRequest(
          oldPassword: oldPassword,
          newPassword: newPassword,
        ),
      );
      state = AsyncData(
        current.copyWith(isSubmitting: false, clearError: true),
      );
    } catch (error) {
      state = AsyncData(
        current.copyWith(
          isSubmitting: false,
          errorMessage: _normalizeError(error),
        ),
      );
      rethrow;
    }
  }

  Future<void> sendEmailCode({String purpose = 'verification'}) async {
    await _runAuthenticatedAction(
      () => _authService.sendEmailCode(purpose: purpose),
    );
  }

  Future<void> sendPhoneCode() async {
    await _runAuthenticatedAction(() => _authService.sendPhoneCode());
  }

  Future<void> verifyEmailCode({required String code}) async {
    await _runAuthenticatedAction(
      () => _authService.verifyEmailCode(VerifyCodeRequest(code: code)),
    );
    await refreshProfile();
  }

  Future<void> verifyPhone({required String code}) async {
    await _runAuthenticatedAction(() => _authService.verifyPhone(code: code));
    await refreshProfile();
  }

  Future<bool> handleOAuthCode(String code, {required String codeVerifier}) =>
      _signIn(
        () => _authService.exchangeExternalCode(
          code,
          codeVerifier: codeVerifier,
        ),
      );

  Future<void> clearError() async {
    final current = state.asData?.value;
    if (current == null) {
      return;
    }
    state = AsyncData(current.copyWith(clearError: true));
  }

  Future<void> _runGuestAction(Future<dynamic> Function() action) async {
    final current = state.asData?.value ?? AuthState.unauthenticated();
    state = AsyncData(current.copyWith(isSubmitting: true, clearError: true));

    try {
      await action();
      state = AsyncData(
        current.copyWith(isSubmitting: false, clearError: true),
      );
    } catch (error) {
      state = AsyncData(
        current.copyWith(
          isSubmitting: false,
          errorMessage: _normalizeError(error),
        ),
      );
      rethrow;
    }
  }

  Future<void> _runAuthenticatedAction(
    Future<dynamic> Function() action,
  ) async {
    final current = state.asData?.value;
    if (current == null || current.session == null) {
      throw Exception('Please sign in first');
    }

    state = AsyncData(current.copyWith(isSubmitting: true, clearError: true));

    try {
      await action();
      state = AsyncData(
        current.copyWith(isSubmitting: false, clearError: true),
      );
    } catch (error) {
      state = AsyncData(
        current.copyWith(
          isSubmitting: false,
          errorMessage: _normalizeError(error),
        ),
      );
      rethrow;
    }
  }

  Future<UserDto> _fetchCurrentUser() async {
    final response = await _authService.getInfo();
    final user = response.data;
    if (user == null) {
      throw Exception(response.message ?? 'Failed to load user info');
    }
    return user;
  }

  Future<UserDto> _restoreUserFromSession(AuthSession session) async {
    try {
      return await _fetchCurrentUser();
    } catch (error) {
      // 传输层已处理过令牌刷新；刷新令牌只能使用一次，这里不得重复。
      if (error is DioException ||
          (session.refreshToken?.isNotEmpty ?? false) == false) {
        rethrow;
      }

      final refreshed = await _authService.refresh(
        RefreshRequest(
          refreshToken: session.refreshToken!,
          deviceType: ApiService.resolveDeviceType(),
        ),
      );
      final token = refreshed.data;
      if (token?.accessToken == null || token?.refreshToken == null) {
        throw Exception('Token refresh failed: server returned incomplete token data');
      }

      await _storage.saveTokens(token!);
      return _fetchCurrentUser();
    }
  }

  Future<void> _handleUnauthorized() async {
    if (!ref.mounted) return;
    final session = await _storage.readSession();
    // 游客的 401 不涉及会话。
    if (session == null) return;
    await _endLocalSession(session.user);
  }

  Future<void> _clearStoredSessionSafely() async {
    try {
      await _storage.clear();
    } catch (_) {
      // Local cleanup should not block auth state transitions.
    }
  }

  String _normalizeError(Object error) {
    return extractErrorFromException(error);
  }
}
