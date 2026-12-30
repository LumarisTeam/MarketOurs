import 'dart:convert';
import 'dart:typed_data';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:dio/dio.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    as flutter_l10n;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/pages/school/join_school_screen.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/school/school_models.dart';
import 'package:mobile_app/school/school_scope.dart';
import 'package:mobile_app/school/school_service.dart';
import 'package:mobile_app/services/api_service.dart';
import 'package:mobile_app/services/auth_service.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// 只记录请求并返回固定结果，不产生网络访问。
class _Recorder implements HttpClientAdapter {
  final requests = <RequestOptions>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    final Object data = switch (options.path) {
      '/v2/auth/external-providers' => <String>['Ours'],
      '/v2/auth/verify-captcha' => 'proof',
      _ => {
        'status': 'EnrollmentRequired',
        'ticket': 't',
        'joinPolicy': 'Open',
      },
    };
    return ResponseBody.fromString(
      jsonEncode({'code': 200, 'errorCode': 0, 'message': '', 'data': data}),
      200,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

class _PendingController extends AuthController {
  _PendingController(this.policy);

  final String policy;

  @override
  Future<AuthState> build() async => AuthState.unauthenticated();

  @override
  SchoolEnrollmentRequired? get pendingEnrollment =>
      SchoolEnrollmentRequired(ticket: 't', joinPolicy: policy);
}

void main() {
  final dio = ApiService().dio;
  final original = dio.httpClientAdapter;
  late _Recorder recorder;

  setUp(() {
    SharedPreferences.setMockInitialValues({});
    FlutterSecureStorage.setMockInitialValues({});
    SchoolScope.instance.reset();
    dio.httpClientAdapter = recorder = _Recorder();
  });
  tearDown(() => dio.httpClientAdapter = original);

  test('F02 平台认证能力使用无学校地址，不带令牌', () async {
    expect(await AuthService().getExternalProviders(), ['Ours']);
    await AuthService().verifyCaptcha(
      token: 't',
      x: 1,
      scene: CaptchaScene.login,
      channel: 'email',
    );
    expect(recorder.requests.map((r) => r.path), [
      '/v2/auth/external-providers',
      '/v2/auth/verify-captcha',
    ]);
    expect(
      recorder.requests.any((r) => r.headers.containsKey('Authorization')),
      isFalse,
    );
  });

  test('F03 地址只含摘要，兑换提交原值，每次发起都不同', () async {
    // RFC 7636 附录 B 的样例。
    expect(
      AuthService.oauthChallenge('dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk'),
      'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM',
    );
    final verifier = AuthService.createOAuthVerifier();
    expect(verifier, matches(RegExp(r'^[\w-]{43}$')));
    expect(AuthService.createOAuthVerifier(), isNot(verifier));
    final url = Uri.parse(
      AuthService().buildExternalLoginUrl(
        provider: 'Ours',
        returnUrl: AuthService.mobileOAuthCallbackUrl,
        codeVerifier: verifier,
      ),
    );
    expect(
      url.queryParameters['codeChallenge'],
      AuthService.oauthChallenge(verifier),
    );
    expect(url.toString(), isNot(contains(verifier)));
    await expectLater(
      AuthService().exchangeExternalCode('code', codeVerifier: verifier),
      throwsA(isA<SchoolEnrollmentRequired>()),
    );
    expect(recorder.requests.single.data['codeVerifier'], verifier);
  });

  for (final policy in [
    'Open',
    'VerifiedDomain',
    'CampusSSO',
    'Invite',
    'InviteOrReview',
  ]) {
    testWidgets('F06 $policy 学校的入校页可以填写邀请码', (tester) async {
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authControllerProvider.overrideWith(
              () => _PendingController(policy),
            ),
            currentSchoolProvider.overrideWith(
              (ref) async => throw StateError('offline'),
            ),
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
            home: const JoinSchoolScreen(),
          ),
        ),
      );
      await tester.pump(const Duration(milliseconds: 100));
      if (policy == 'Invite') {
        final button = find.widgetWithText(McButton, '确认加入');
        expect(tester.widget<McButton>(button).onPressed, isNull);
        await tester.enterText(find.byType(EditableText), 'code');
        await tester.pump();
        expect(tester.widget<McButton>(button).onPressed, isNotNull);
      }
      if (policy == 'InviteOrReview') {
        expect(find.text('提交入校申请'), findsOneWidget);
        expect(find.byType(EditableText), findsNWidgets(2));
        await tester.enterText(find.byType(EditableText).first, 'code');
        await tester.pump();
        expect(find.text('确认加入'), findsOneWidget);
      }
      expect(find.byType(EditableText), findsOneWidget);
      await tester.pumpWidget(const SizedBox());
      await tester.pump(const Duration(seconds: 1));
    });
  }
}
