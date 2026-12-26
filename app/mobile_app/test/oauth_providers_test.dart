import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    as flutter_l10n;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/models/auth_session.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/pages/auth/login_screen.dart';
import 'package:mobile_app/pages/profile/binding_screen.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/utils/oauth_providers.dart';

void main() {
  group('oauth_providers resolution', () {
    test('resolveEnabledOAuthProviders preserves backend order and normalizes names', () {
      final result = resolveEnabledOAuthProviders([
        'github',
        'wechat',
        'GitHub',
        'unknown',
        'Google',
      ]);

      expect(result.map((e) => e.id).toList(), ['GitHub', 'Weixin', 'Google']);
    });

    test('resolveBindingOAuthProviders hides disabled unbound providers but keeps disabled bound ones', () {
      final user = UserDto(
        id: 'u1',
        name: 'Tester',
        oursId: 'campus-001',
        githubId: null,
        googleId: 'g-1',
        weixinId: null,
      );

      final items = resolveBindingOAuthProviders(['Google'], user);

      expect(items.map((e) => e.meta.id).toList(), ['Google', 'Ours']);
      expect(items[0].isEnabled, isTrue);
      expect(items[0].isBound, isTrue);
      expect(items[1].isEnabled, isFalse);
      expect(items[1].isBound, isTrue);
    });
  });

  Widget wrapApp({
    required Widget home,
    required List<String> enabledProviders,
    UserDto? user,
  }) {
    return ProviderScope(
      overrides: [
        externalOAuthProvidersProvider.overrideWith(
          (ref) async => enabledProviders,
        ),
        if (user != null)
          authControllerProvider.overrideWith(() => _FixedAuthController(user)),
      ],
      child: CupertinoApp(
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
        home: home,
      ),
    );
  }

  testWidgets('LoginScreen hides third-party section when backend list is empty', (
    tester,
  ) async {
    await tester.pumpWidget(
      wrapApp(home: const LoginScreen(), enabledProviders: const []),
    );
    await tester.pumpAndSettle();

    expect(find.text('其他方式登录'), findsNothing);
    expect(find.text('校园账号'), findsNothing);
    expect(find.text('Google'), findsNothing);
  });

  testWidgets('LoginScreen renders only backend-enabled providers in order', (
    tester,
  ) async {
    await tester.pumpWidget(
      wrapApp(
        home: const LoginScreen(),
        enabledProviders: const ['GitHub', 'Google'],
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('其他方式登录'), findsOneWidget);
    expect(find.text('GitHub'), findsOneWidget);
    expect(find.text('Google'), findsOneWidget);
    expect(find.text('校园账号'), findsNothing);
    expect(find.text('微信'), findsNothing);
  });

  testWidgets('BindingScreen shows enabled providers and previously bound disabled providers', (
    tester,
  ) async {
    final user = UserDto(
      id: 'u1',
      name: 'Tester',
      email: 'tester@example.com',
      oursId: 'campus-123',
    );

    await tester.pumpWidget(
      wrapApp(
        home: const BindingScreen(),
        enabledProviders: const ['Google'],
        user: user,
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Google'), findsOneWidget);
    expect(find.text('去绑定'), findsOneWidget);
    expect(find.text('校园账号'), findsOneWidget);
    expect(find.text('已绑定'), findsOneWidget);
    expect(find.text('解绑'), findsOneWidget);
    expect(find.text('GitHub'), findsNothing);
    expect(find.text('微信'), findsNothing);
  });
}

class _FixedAuthController extends AuthController {
  _FixedAuthController(this._user);

  final UserDto _user;

  @override
  Future<AuthState> build() async {
    return AuthState.authenticated(
      AuthSession(
        accessToken: 'token',
        refreshToken: 'refresh',
        user: _user,
      ),
    );
  }
}
