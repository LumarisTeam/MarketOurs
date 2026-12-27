import 'dart:async';

import 'package:app_links/app_links.dart';
import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    as flutter_l10n;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/pages/auth/oauth_webview_screen.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/school/school_service.dart';
import 'package:mobile_app/services/auth_service.dart';
import 'package:mobile_app/services/error_messages.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// 只记录调用，不产生网络访问。
class _FakeSchoolService extends SchoolService {
  String? started;
  final confirmed = <(String, String)>[];
  Object? failure;

  @override
  Future<String> bindIdentity(
    String provider,
    String returnUrl, {
    required String codeVerifier,
  }) async {
    started = codeVerifier;
    return 'https://api.invalid/v2/auth/external-bind?intent=synthetic';
  }

  @override
  Future<void> confirmBinding(
    String code, {
    required String codeVerifier,
  }) async {
    confirmed.add((code, codeVerifier));
    if (failure != null) throw failure!;
  }
}

class _GuestController extends AuthController {
  @override
  Future<AuthState> build() async => AuthState.unauthenticated();
}

void main() {
  final binding = TestWidgetsFlutterBinding.ensureInitialized();
  (binding as AutomatedTestWidgetsFlutterBinding).defaultTestTimeout =
      const Timeout(Duration(seconds: 40));
  const links = MethodChannel('com.llfbandit.app_links/messages');
  const events = EventChannel('com.llfbandit.app_links/events');
  final messenger = binding.defaultBinaryMessenger;
  StreamSubscription<Uri>? keepAlive;

  setUp(() {
    SharedPreferences.setMockInitialValues({});
    FlutterSecureStorage.setMockInitialValues({});
    messenger.setMockMethodCallHandler(links, (_) async => null);
    messenger.setMockStreamHandler(
      events,
      MockStreamHandler.inline(onListen: (_, _) {}),
    );
  });
  // AppLinks 是进程内单例，最后一个监听者离开时会关闭内部流；保留一个监听者，使各用例都能收到链接。
  setUp(() => keepAlive ??= AppLinks().uriLinkStream.listen((_) {}));
  tearDownAll(() => keepAlive?.cancel());
  tearDown(() {
    messenger.setMockMethodCallHandler(links, null);
    messenger.setMockStreamHandler(events, null);
  });

  Future<_FakeSchoolService> open(WidgetTester tester) async {
    final service = _FakeSchoolService();
    final router = GoRouter(
      routes: [
        GoRoute(path: '/', builder: (_, _) => const Text('origin')),
        GoRoute(
          path: '/bind',
          builder: (_, _) =>
              const OAuthWebViewScreen(provider: 'Ours', purpose: 'bind'),
        ),
      ],
    );
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          schoolServiceProvider.overrideWithValue(service),
          authControllerProvider.overrideWith(_GuestController.new),
        ],
        child: CupertinoApp.router(
          routerConfig: router,
          locale: const Locale('zh'),
          localizationsDelegates: [
            AppLocalizations.delegate,
            GlobalMaterialLocalizations.delegate,
            flutter_l10n.GlobalMaterialLocalizations.delegate,
            flutter_l10n.GlobalWidgetsLocalizations.delegate,
            GlobalCupertinoLocalizations.delegate,
            flutter_l10n.GlobalCupertinoLocalizations.delegate,
          ],
          supportedLocales: AppLocalizations.supportedLocales,
          builder: (context, child) => McThemeData.wrap(
            colors: McColors.light,
            locale: const Locale('zh'),
            child: child!,
          ),
        ),
      ),
    );
    router.push('/bind');
    for (var i = 0; i < 10; i++) {
      await tester.pump(const Duration(milliseconds: 100));
    }
    return service;
  }

  Future<void> deliver(WidgetTester tester, String uri) async {
    // 与系统投递深链接相同的平台消息。
    messenger.handlePlatformMessage(
      events.name,
      events.codec.encodeSuccessEnvelope(uri),
      (_) {},
    );
    await tester.runAsync(
      () => Future<void>.delayed(const Duration(milliseconds: 50)),
    );
    for (var i = 0; i < 10; i++) {
      await tester.pump(const Duration(milliseconds: 100));
    }
  }

  Future<void> close(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox());
    await tester.pump(const Duration(seconds: 10));
  }

  testWidgets('R05 回跳后由本页提交发起时的校验值', (tester) async {
    final service = await open(tester);
    expect(service.started, hasLength(43));
    await deliver(
      tester,
      'marketours://oauth-callback?bindCode=code-1&provider=Ours',
    );
    expect(service.confirmed, [('code-1', service.started!)]);
    await close(tester);
  });

  testWidgets('R05 不带一次性代码的回跳不算成功', (tester) async {
    final service = await open(tester);
    expect(find.byType(OAuthWebViewScreen), findsOneWidget);
    await deliver(tester, 'marketours://oauth-callback?bound=Ours');
    expect(service.confirmed, isEmpty);
    expect(find.text('绑定成功'), findsNothing);
    // 链接确实送达：页面已按失败返回。
    expect(find.byType(OAuthWebViewScreen), findsNothing);
    await close(tester);
  });

  testWidgets('R05 服务端拒绝确认时不显示绑定成功', (tester) async {
    final service = await open(tester);
    service.failure = StateError('refused');
    await deliver(
      tester,
      'marketours://oauth-callback?bindCode=code-2&provider=Ours',
    );
    expect(service.confirmed, hasLength(1));
    expect(find.text('绑定成功'), findsNothing);
    await close(tester);
  });

  test('R01 未认领账号的错误说明认领方式', () {
    expect(errorMessageFromCode(2013), anyOf(contains('忘记密码'), contains('Forgot password')));
    expect(
      AuthService.oauthChallenge(AuthService.createOAuthVerifier()),
      hasLength(43),
    );
  });
}
