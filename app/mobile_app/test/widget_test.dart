import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:go_router/go_router.dart';

import 'package:mobile_app/main.dart';
import 'package:mobile_app/models/api_response.dart';
import 'package:mobile_app/models/auth.dart';
import 'package:mobile_app/models/auth_session.dart';
import 'package:mobile_app/models/post.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/providers/home_tab_provider.dart';
import 'package:mobile_app/providers/post_feed_provider.dart';
import 'package:mobile_app/services/auth_service.dart';
import 'package:mobile_app/services/auth_storage.dart';
import 'package:mobile_app/services/error_messages.dart';
import 'package:mobile_app/ui/app_responsive.dart';

void main() {
  final binding = TestWidgetsFlutterBinding.ensureInitialized();
  // Widget tests default to en_US, while this suite asserts the Chinese copy.
  binding.platformDispatcher
    ..localeTestValue = const Locale('zh')
    ..localesTestValue = const [Locale('zh')];

  testWidgets('shows login when no local token exists', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(_TestAuthStorage()),
          authServiceProvider.overrideWithValue(_FakeAuthService()),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier()),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    expect(find.text('登录'), findsWidgets);
    expect(find.text('还没有账号？去注册'), findsOneWidget);
  });

  for (final width in [320.0, 390.0]) {
    testWidgets('login form fits a $width pixel phone in both modes', (
      tester,
    ) async {
      tester.view
        ..physicalSize = Size(width, 844)
        ..devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authStorageProvider.overrideWithValue(_TestAuthStorage()),
            authServiceProvider.overrideWithValue(_FakeAuthService()),
          ],
          child: const MarketOursApp(),
        ),
      );
      await tester.pumpAndSettle();

      final loginButton = find.widgetWithText(McButton, '登录');
      final accountField = find.byType(McField).first;
      expect(
        tester.getSize(loginButton).width,
        tester.getSize(accountField).width,
      );
      expect(tester.takeException(), isNull);

      await tester.tap(find.text('验证码登录'));
      await tester.pumpAndSettle();
      // Step 1 of OTP login collects the email/phone first; the 6-digit code
      // lives on the dedicated LoginVerifyScreen after slider captcha.
      expect(find.byType(McCodeField), findsNothing);
      final sendCodeButton = find.widgetWithText(McButton, '发送验证码');
      expect(sendCodeButton, findsOneWidget);
      expect(tester.takeException(), isNull);

      await tester.tap(find.byIcon(CupertinoIcons.circle));
      await tester.pump();
      await tester.tap(sendCodeButton);
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.text('请输入账号'), findsOneWidget);
    });
  }

  testWidgets('code login verify screen renders paste menu without error', (
    tester,
  ) async {
    tester.view
      ..physicalSize = const Size(390, 844)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(_TestAuthStorage()),
          authServiceProvider.overrideWithValue(_FakeAuthService()),
        ],
        child: const MarketOursApp(),
      ),
    );
    await tester.pumpAndSettle();

    final router = GoRouter.of(tester.element(find.text('登录').first));
    router.push('/login/verify?account=demo%40example.com');
    await tester.pumpAndSettle();

    expect(find.text('输入验证码'), findsOneWidget);
    expect(find.text('验证码已发送至 demo@example.com'), findsOneWidget);
    final codeField = find.byType(McCodeField);
    expect(codeField, findsOneWidget);

    // Long-pressing a cell opens the Cupertino paste toolbar; Flutter's
    // GlobalCupertinoLocalizations must be registered so it never throws.
    final firstCellCenter =
        tester.getTopLeft(codeField) + const Offset(24, 32);
    await tester.longPressAt(firstCellCenter);
    await tester.pumpAndSettle();

    expect(tester.takeException(), isNull);
    expect(find.text('粘贴'), findsOneWidget);
  });

  test('extractErrorFromException maps strictly from errorCode and hides raw server/Dio text', () {
    final requestOptions = RequestOptions(path: '/Auth/reset-password');
    final validationError = DioException.badResponse(
      statusCode: 400,
      requestOptions: requestOptions,
      response: Response(
        requestOptions: requestOptions,
        statusCode: 400,
        data: {
          'title': 'One or more validation errors occurred.',
          'status': 400,
          'errors': {
            'NewPassword': ['raw backend field text'],
          },
        },
      ),
    );
    expect(
      extractErrorCode(validationError),
      AppErrorCodes.parameterValidationFailed,
    );
    expect(
      extractErrorFromException(validationError),
      errorMessageFromCode(AppErrorCodes.parameterValidationFailed),
    );
    expect(
      extractErrorFromException(validationError),
      isNot(contains('raw backend field text')),
    );

    final apiCodeError = DioException.badResponse(
      statusCode: 401,
      requestOptions: requestOptions,
      response: Response(
        requestOptions: requestOptions,
        statusCode: 401,
        data: {
          'code': 401,
          'errorCode': AppErrorCodes.verificationCodeInvalid,
          'message': 'raw server internal message',
          'detail': 'stack trace detail',
        },
      ),
    );
    expect(
      extractErrorCode(apiCodeError),
      AppErrorCodes.verificationCodeInvalid,
    );
    expect(
      extractErrorFromException(apiCodeError),
      errorMessageFromCode(AppErrorCodes.verificationCodeInvalid),
    );
    expect(
      extractErrorFromException(apiCodeError),
      isNot(contains('raw server internal message')),
    );

    final opaque400 = DioException.badResponse(
      statusCode: 400,
      requestOptions: requestOptions,
      response: Response(
        requestOptions: requestOptions,
        statusCode: 400,
        data: 'bad request',
      ),
    );
    expect(
      extractErrorCode(opaque400),
      AppErrorCodes.parameterValidationFailed,
    );
    expect(
      extractErrorFromException(opaque400),
      errorMessageFromCode(AppErrorCodes.parameterValidationFailed),
    );
    expect(
      extractErrorFromException(opaque400),
      isNot(contains('RequestOptions.validateStatus')),
    );

    expect(
      extractErrorFromException(Exception('internal secret stack')),
      isNot(contains('internal secret stack')),
    );
  });

  testWidgets('shows home when token restore succeeds', (tester) async {
    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier()),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    expect(find.text('首页'), findsWidgets);
    expect(find.text('热榜'), findsWidgets);
    expect(find.byIcon(CupertinoIcons.plus), findsOneWidget);
  });

  testWidgets('uses bottom navigation on phone width', (tester) async {
    tester.view
      ..physicalSize = const Size(390, 844)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier()),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    expect(find.byType(McBottomBar), findsOneWidget);
    expect(
      find.byKey(const ValueKey('main-shell-tablet-side-navigation')),
      findsNothing,
    );
  });

  testWidgets('uses side navigation on tablet width and switches tabs', (
    tester,
  ) async {
    tester.view
      ..physicalSize = const Size(1024, 768)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier()),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    final sideNavigation = find.byKey(
      const ValueKey('main-shell-tablet-side-navigation'),
    );

    expect(sideNavigation, findsOneWidget);
    expect(find.byType(McBottomBar), findsNothing);
    expect(
      find.descendant(of: sideNavigation, matching: find.text('热榜')),
      findsNothing,
    );

    // 热榜 is now a top tab on the home page instead of a bottom navigation
    // destination.
    await tester.tap(find.byKey(const ValueKey('home-tab-hot')));
    await tester.pumpAndSettle();

    expect(find.text('热榜暂时为空'), findsOneWidget);
  });

  testWidgets('renders tag tabs and switches between home tabs', (
    tester,
  ) async {
    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier()),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          tagFeedProvider.overrideWith2((tagId) => _FakeTagFeedNotifier()),
          postTagsProvider.overrideWith(
            (ref) async => [
              PostTagDto(id: 'tag-1', name: '数码', isActive: true),
            ],
          ),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    expect(find.byKey(const ValueKey('home-tab-latest')), findsOneWidget);
    expect(find.byKey(const ValueKey('home-tab-hot')), findsOneWidget);
    expect(find.byKey(const ValueKey('home-tab-tag:tag-1')), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('home-tab-hot')));
    await tester.pumpAndSettle();
    expect(find.text('热榜暂时为空'), findsOneWidget);
    expect(
      find.byKey(const ValueKey('home-responsive-search-field')),
      findsNothing,
    );

    await tester.tap(find.byKey(const ValueKey('home-tab-tag:tag-1')));
    await tester.pumpAndSettle();
    expect(find.text('这个标签下还没有帖子'), findsOneWidget);
    expect(
      find.byKey(const ValueKey('home-responsive-search-field')),
      findsOneWidget,
    );

    await tester.tap(find.byKey(const ValueKey('home-tab-latest')));
    await tester.pumpAndSettle();
    expect(find.text('还没有帖子'), findsOneWidget);
  });

  testWidgets('pins home tab bar under the navigation bar while scrolling', (
    tester,
  ) async {
    tester.view
      ..physicalSize = const Size(390, 844)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(
            () => _FakeHomeFeedNotifier(posts: _scrollTestPosts),
          ),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    final tabBar = find.byKey(const ValueKey('home-tab-bar'));
    expect(tabBar, findsOneWidget);

    await tester.drag(find.byType(CustomScrollView), const Offset(0, -300));
    await tester.pumpAndSettle();

    // McAppBar is 56 logical pixels tall, and the pinned tab bar must sit right
    // below it instead of overlapping it.
    expect(tester.getTopLeft(tabBar).dy, closeTo(56, 1));
  });

  testWidgets('uses a readable single column home feed on desktop width', (
    tester,
  ) async {
    tester.view
      ..physicalSize = const Size(1366, 900)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(
            () => _FakeHomeFeedNotifier(posts: _demoPosts),
          ),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    expect(find.byKey(const ValueKey('home-feed-columns-1')), findsOneWidget);
    expect(find.text('桌面响应式帖子 A'), findsOneWidget);
    expect(find.text('桌面响应式帖子 B'), findsOneWidget);
    expect(find.byType(McSidebar), findsOneWidget);
    expect(find.byType(McToolBar), findsOneWidget);
    expect(
      find.byKey(const ValueKey('macos-titlebar-reservation')),
      findsNothing,
    );

    final toggle = find.byKey(const ValueKey('main-shell-sidebar-toggle'));
    await tester.tap(toggle);
    await tester.pumpAndSettle();
    expect(find.byType(McSidebar), findsNothing);
    expect(tester.getTopLeft(toggle).dx, greaterThanOrEqualTo(80));

    await tester.tap(toggle);
    await tester.pumpAndSettle();
    expect(find.byType(McSidebar), findsOneWidget);

    final router = GoRouter.of(tester.element(find.byType(McSidebar)));
    router.push('/profile/bindings');
    await tester.pumpAndSettle();
    expect(
      find.byKey(const ValueKey('macos-titlebar-reservation')),
      findsOneWidget,
    );
    router.pop();
    await tester.pumpAndSettle();
    expect(find.byType(McSidebar), findsOneWidget);
    expect(
      find.byKey(const ValueKey('macos-titlebar-reservation')),
      findsNothing,
    );
  }, variant: const TargetPlatformVariant({TargetPlatform.macOS}));

  testWidgets('submits home search keyword to feed notifier', (tester) async {
    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );
    final feed = _FakeHomeFeedNotifier();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(() => feed),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    await tester.enterText(
      find.byKey(const ValueKey('home-responsive-search-field')),
      '  相机  ',
    );
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    expect(feed.lastSearchKeyword, '相机');
  });

  testWidgets('first back on home refreshes and shows exit hint', (
    tester,
  ) async {
    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'access', refreshToken: 'refresh'),
    );
    final feed = _FakeHomeFeedNotifier();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(user: _demoUser),
          ),
          homeFeedProvider.overrideWith(() => feed),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    await tester.binding.handlePopRoute();
    await tester.pump();

    expect(feed.refreshCallCount, 1);
    expect(find.text('再按一次退出应用'), findsOneWidget);

    await tester.pump(const Duration(seconds: 3));
    await tester.pumpAndSettle();
  });

  testWidgets('responsive helpers classify desktop layout', (tester) async {
    tester.view
      ..physicalSize = const Size(1366, 900)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    late bool isDesktop;
    late bool isWideTwoPane;
    late int columns;

    await tester.pumpWidget(
      CupertinoApp(
        home: Builder(
          builder: (context) {
            isDesktop = AppResponsive.isDesktop(context);
            isWideTwoPane = AppResponsive.isWideTwoPane(context);
            columns = AppResponsive.listColumnCount(context);
            return const SizedBox.shrink();
          },
        ),
      ),
    );

    expect(isDesktop, isTrue);
    expect(isWideTwoPane, isTrue);
    expect(columns, 2);
  });

  testWidgets('restores session by refreshing expired access token', (
    tester,
  ) async {
    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'expired', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(
              user: _demoUser,
              getInfoError: Exception('token expired'),
              refreshTokenResult: TokenDto(
                accessToken: 'refreshed-access',
                refreshToken: 'refreshed-refresh',
              ),
            ),
          ),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier()),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    expect(find.text('首页'), findsWidgets);
    expect(storage.session?.accessToken, 'refreshed-access');
    expect(storage.session?.refreshToken, 'refreshed-refresh');
    expect(storage.session?.user?.id, _demoUser.id);
  });

  testWidgets('clears invalid restored token and returns to login', (
    tester,
  ) async {
    final storage = _TestAuthStorage(
      session: AuthSession(accessToken: 'bad-access', refreshToken: 'refresh'),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStorageProvider.overrideWithValue(storage),
          authServiceProvider.overrideWithValue(
            _FakeAuthService(getInfoError: Exception('token expired')),
          ),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier()),
          hotFeedProvider.overrideWith(() => _FakeHotFeedNotifier()),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: const MarketOursApp(),
      ),
    );

    await tester.pumpAndSettle();

    expect(find.text('登录'), findsWidgets);
    expect(storage.session, isNull);
  });

  test('login stores tokens and authenticates user', () async {
    final storage = _TestAuthStorage();
    final container = ProviderContainer(
      overrides: [
        authStorageProvider.overrideWithValue(storage),
        authServiceProvider.overrideWithValue(
          _FakeAuthService(
            loginToken: TokenDto(
              accessToken: 'new-access',
              refreshToken: 'new-refresh',
            ),
            user: _demoUser,
          ),
        ),
      ],
    );
    addTearDown(container.dispose);

    await container.read(authControllerProvider.future);
    final success = await container
        .read(authControllerProvider.notifier)
        .login(account: 'demo@example.com', password: 'secret123');

    final authState = container.read(authControllerProvider).asData?.value;

    expect(success, isTrue);
    expect(authState?.status, AuthStatus.authenticated);
    expect(storage.session?.accessToken, 'new-access');
    expect(storage.session?.user?.name, _demoUser.name);
  });

  test('logout clears session and resets auth state', () async {
    final storage = _TestAuthStorage(
      session: AuthSession(
        accessToken: 'existing-access',
        refreshToken: 'existing-refresh',
        user: _demoUser,
      ),
    );
    final container = ProviderContainer(
      overrides: [
        authStorageProvider.overrideWithValue(storage),
        authServiceProvider.overrideWithValue(
          _FakeAuthService(user: _demoUser),
        ),
      ],
    );
    addTearDown(container.dispose);

    await container.read(authControllerProvider.future);
    await container.read(authControllerProvider.notifier).logout();

    final authState = container.read(authControllerProvider).asData?.value;

    expect(authState?.status, AuthStatus.unauthenticated);
    expect(storage.session, isNull);
  });

  test('selectTag keeps the dynamic tag tab when switching tabs', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);

    container
        .read(homeTabControllerProvider.notifier)
        .selectTag('tag-9', name: '旧物');

    var state = container.read(homeTabControllerProvider);
    expect(state.selected.kind, HomeTabKind.tag);
    expect(state.selected.tagId, 'tag-9');
    expect(state.selected.tagName, '旧物');
    expect(state.extraTags.single.tagId, 'tag-9');

    container.read(homeTabControllerProvider.notifier).selectHot();
    state = container.read(homeTabControllerProvider);
    expect(state.selected.kind, HomeTabKind.hot);
    expect(state.extraTags.single.tagId, 'tag-9');
  });
}

class _FakeAuthService extends AuthService {
  _FakeAuthService({
    this.user,
    this.loginToken,
    this.getInfoError,
    this.refreshTokenResult,
  });

  final UserDto? user;
  final TokenDto? loginToken;
  final Object? getInfoError;
  final TokenDto? refreshTokenResult;
  int _getInfoAttempts = 0;

  @override
  Future<ApiResponse<TokenDto>> login(LoginRequest request) async {
    return ApiResponse<TokenDto>(
      message: 'ok',
      data:
          loginToken ??
          TokenDto(accessToken: 'access-token', refreshToken: 'refresh-token'),
    );
  }

  @override
  Future<ApiResponse<UserDto>> getInfo() async {
    _getInfoAttempts += 1;
    if (getInfoError != null &&
        (refreshTokenResult == null || _getInfoAttempts == 1)) {
      throw getInfoError!;
    }
    return ApiResponse<UserDto>(message: 'ok', data: user ?? _demoUser);
  }

  @override
  Future<ApiResponse<TokenDto>> refresh(RefreshRequest request) async {
    return ApiResponse<TokenDto>(
      message: 'ok',
      data:
          refreshTokenResult ??
          TokenDto(
            accessToken: 'refreshed-access',
            refreshToken: 'refreshed-refresh',
          ),
    );
  }

  @override
  Future<ApiResponse<String>> register(UserCreateDto request) async {
    return ApiResponse<String>(message: 'ok', data: 'reg-token');
  }

  @override
  Future<ApiResponse> sendRegistrationCode(
    String regToken, {
    String? captchaToken,
  }) async {
    return ApiResponse(message: 'ok');
  }

  @override
  Future<ApiResponse<UserDto>> verifyRegistration(
    VerifyRegistrationRequest request,
  ) async {
    return ApiResponse<UserDto>(message: 'ok', data: user ?? _demoUser);
  }

  @override
  Future<ApiResponse> forgotPassword(ForgotPasswordRequest request) async {
    return ApiResponse(message: 'ok');
  }

  @override
  Future<ApiResponse> resetPassword(ResetPasswordRequest request) async {
    return ApiResponse(message: 'ok');
  }

  @override
  Future<ApiResponse> logout({String deviceType = 'Web'}) async {
    return ApiResponse(message: 'ok');
  }

  @override
  Future<List<String>> getExternalProviders() async {
    return const <String>['Google', 'GitHub'];
  }
}

class _FakeHomeFeedNotifier extends HomeFeedNotifier {
  _FakeHomeFeedNotifier({this.posts = const []});

  final List<PostDto> posts;
  String? lastSearchKeyword;
  int refreshCallCount = 0;

  @override
  Future<HomeFeedState> build() async {
    return HomeFeedState(
      posts: posts,
      pageIndex: 1,
      hasNextPage: false,
      isLoadingMore: false,
      isRefreshing: false,
      keyword: '',
    );
  }

  @override
  Future<void> search(String keyword) async {
    lastSearchKeyword = keyword.trim();
    state = AsyncData(
      HomeFeedState(
        posts: posts,
        pageIndex: 1,
        hasNextPage: false,
        isLoadingMore: false,
        isRefreshing: false,
        keyword: lastSearchKeyword!,
      ),
    );
  }

  @override
  Future<void> refresh() async {
    refreshCallCount += 1;
    state = AsyncData(
      HomeFeedState(
        posts: posts,
        pageIndex: 1,
        hasNextPage: false,
        isLoadingMore: false,
        isRefreshing: false,
        keyword: state.asData?.value.keyword ?? '',
      ),
    );
  }
}

class _FakeHotFeedNotifier extends HotFeedNotifier {
  @override
  Future<HotFeedState> build() async {
    return const HotFeedState(posts: [], isRefreshing: false);
  }
}

class _FakeTagFeedNotifier extends TagFeedNotifier {
  _FakeTagFeedNotifier() : super('');

  @override
  Future<HomeFeedState> build() async {
    return const HomeFeedState(
      posts: [],
      pageIndex: 1,
      hasNextPage: false,
      isLoadingMore: false,
      isRefreshing: false,
      keyword: '',
    );
  }
}

class _TestAuthStorage implements AuthStorage {
  _TestAuthStorage({this.session});

  AuthSession? session;

  @override
  Future<void> clear() async {
    session = null;
  }

  @override
  Future<String?> readAccessToken() async {
    return session?.accessToken;
  }

  @override
  Future<String?> readRefreshToken() async {
    return session?.refreshToken;
  }

  @override
  Future<AuthSession?> readSession() async {
    return session;
  }

  @override
  Future<void> saveTokens(TokenDto token) async {
    session = AuthSession(
      accessToken: token.accessToken,
      refreshToken: token.refreshToken,
      user: session?.user,
    );
  }

  @override
  Future<void> saveUser(UserDto user) async {
    session = (session ?? const AuthSession()).copyWith(user: user);
  }
}

final _demoUser = UserDto(
  id: 'user-1',
  name: '测试用户',
  email: 'demo@example.com',
);

final _scrollTestPosts = [
  for (var i = 0; i < 8; i++)
    PostDto(
      id: 'scroll-post-$i',
      title: '测试帖子 $i',
      content: '用于验证标签栏吸顶效果。',
      userId: _demoUser.id,
      author: UserSimpleDto(id: _demoUser.id, name: _demoUser.name),
      likes: i,
      dislikes: 0,
      watch: i * 10,
      commentsCount: i,
    ),
];

final _demoPosts = [
  PostDto(
    id: 'post-a',
    title: '桌面响应式帖子 A',
    content: '用于验证桌面两列布局。',
    userId: _demoUser.id,
    author: UserSimpleDto(id: _demoUser.id, name: _demoUser.name),
    likes: 1,
    dislikes: 0,
    watch: 12,
    commentsCount: 2,
  ),
  PostDto(
    id: 'post-b',
    title: '桌面响应式帖子 B',
    content: '用于验证第二张卡片。',
    userId: _demoUser.id,
    author: UserSimpleDto(id: _demoUser.id, name: _demoUser.name),
    likes: 3,
    dislikes: 0,
    watch: 24,
    commentsCount: 4,
  ),
];
