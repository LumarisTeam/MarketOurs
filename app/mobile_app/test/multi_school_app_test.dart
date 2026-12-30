import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:feedback_sdk/feedback_sdk.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/main.dart';
import 'package:mobile_app/pages/school/school_switch_tile.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/router/app_router.dart';
import 'package:mobile_app/school/school_drafts.dart';
import 'package:mobile_app/school/school_link.dart';
import 'package:mobile_app/school/school_scope.dart';
import 'package:mobile_app/services/api_service.dart';
import 'package:mobile_app/services/auth_storage.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'support/platform_fakes.dart';
import 'support/school_api.dart';

/// 真实应用（路由、Provider、存储与传输层）对照内存接口。
void main() {
  final binding = TestWidgetsFlutterBinding.ensureInitialized();
  binding.platformDispatcher
    ..localeTestValue = const Locale('zh')
    ..localesTestValue = const [Locale('zh')];
  // testWidgets 默认十分钟，且会覆盖命令行的 --timeout。
  (binding as AutomatedTestWidgetsFlutterBinding).defaultTestTimeout =
      const Timeout(Duration(seconds: 40));
  final scope = SchoolScope.instance;
  final dio = ApiService().dio;
  final original = dio.httpClientAdapter;
  late FakeSchoolApi server;
  late FakeMember alice, bob;

  setUp(() {
    SharedPreferences.setMockInitialValues({});
    FlutterSecureStorage.setMockInitialValues({});
    scope.reset();
    server = FakeSchoolApi()
      ..addSchool('xauat', '西建大')
      ..addSchool(
        'beta',
        '乙校',
        teacherReviews: false,
        hotList: false,
        postReviewRequired: true,
      );
    alice = server.addMember('xauat', server.addAccount('alice@a.test'));
    bob = server.addMember(
      'beta',
      server.addAccount('bob@b.test'),
      role: 'SchoolAdmin',
    );
    dio.httpClientAdapter = server;
  });
  tearDown(() {
    scope.reset();
    dio.httpClientAdapter = original;
  });

  Future<void> settle(WidgetTester tester) async {
    for (var i = 0; i < 25; i++) {
      await tester.pump(const Duration(milliseconds: 100));
    }
  }

  /// 有限推进假时钟直到条件成立；超过上限立即失败。
  Future<void> pumpUntil(
    WidgetTester tester,
    bool Function() condition,
    String description,
  ) async {
    for (var i = 0; i < 80; i++) {
      if (condition()) return;
      await tester.pump(const Duration(milliseconds: 100));
    }
    fail('8 秒（假时钟）内未达成：$description');
  }

  /// Dio 以零延时 Timer 启动请求；在假时钟内直接 await 会永远等待，
  /// 因此须一边推进时钟一边等待结果。
  Future<void> complete(
    WidgetTester tester,
    Future<Object?> pending,
    String description,
  ) async {
    var done = false;
    Object? failure;
    unawaited(
      pending.then<void>(
        (_) => done = true,
        onError: (Object error) {
          failure = error;
          done = true;
        },
      ),
    );
    await pumpUntil(tester, () => done, description);
    if (failure != null) fail('$description 失败：$failure');
  }

  Future<void> start(WidgetTester tester) async {
    fakePathProvider();
    tester.view
      ..physicalSize = const Size(430, 932)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await scope.restore();
    await tester.pumpWidget(const SchoolRoot(child: MarketOursApp()));
    await settle(tester);
    addTearDown(() async => tester.pumpWidget(const SizedBox()));
  }

  GoRouter router(WidgetTester tester) =>
      ProviderScope.containerOf(tester.element(find.byType(MarketOursApp)))
          .read(appRouterProvider);
  String location(WidgetTester tester) =>
      router(tester).routerDelegate.currentConfiguration.last.matchedLocation;
  AuthState auth(WidgetTester tester) =>
      ProviderScope.containerOf(tester.element(find.byType(MarketOursApp)))
          .read(authControllerProvider)
          .asData!
          .value;

  /// 预先保存某校的登录状态，等同于此前登录过。
  Future<void> signedIn(String slug, FakeMember member) async {
    final account = server.accounts.values.firstWhere(
      (a) => a.id == member.accountId,
    );
    final tokens = server.issue(account, member, 'Mobile');
    await const FlutterSecureStorage().write(
      key: 'school.$slug.access_token',
      value: tokens['accessToken'] as String,
    );
    await const FlutterSecureStorage().write(
      key: 'school.$slug.refresh_token',
      value: tokens['refreshToken'] as String,
    );
  }

  Future<void> login(WidgetTester tester, String account) async {
    final fields = find.byType(EditableText);
    await tester.enterText(fields.at(0), account);
    await tester.enterText(fields.at(1), 'Passw0rd');
    await tester.tap(find.byIcon(CupertinoIcons.circle));
    await tester.pump();
    await tester.tap(find.widgetWithText(McButton, '登录'));
    await settle(tester);
  }

  void expectNoForeignTokens() => expect(
    server.requests.where(
      (r) => r.tokenOwner != null && r.path.startsWith('/v2/s/'),
    ),
    everyElement(
      predicate<SentRequest>(
        (r) => r.path.startsWith('/v2/s/${r.tokenOwner}/'),
      ),
    ),
  );

  testWidgets('V31 选校、邀请入校、发帖、评论、举报与审核通知', (tester) async {
    server
      ..addSchool(
        'beta',
        '乙校',
        joinPolicy: 'Invite',
        teacherReviews: false,
        hotList: false,
        postReviewRequired: true,
      )
      ..addAccount('new@b.test');
    await start(tester);
    expect(find.text('西建大'), findsOneWidget);
    await tester.tap(find.byType(SchoolSwitchTile));
    await settle(tester);
    await tester.tap(find.byKey(const ValueKey('school-beta')));
    await settle(tester);
    expect(scope.slug, 'beta');
    expect(find.text('乙校'), findsOneWidget);

    await login(tester, 'new@b.test');
    expect(find.text('加入乙校'), findsOneWidget);
    await tester.enterText(find.byType(EditableText), 'join-code');
    await tester.tap(find.text('确认加入'));
    await settle(tester);
    expect(location(tester), '/');
    expect(find.byType(SchoolSwitchTile), findsNothing);
    expect(find.text('课程评价'), findsNothing, reason: '功能关闭时不显示入口');

    router(tester).push('/post/create');
    await settle(tester);
    await tester.enterText(find.byType(EditableText).at(0), '出售台灯');
    await tester.enterText(find.byType(EditableText).at(1), '九成新');
    await settle(tester);
    await tester.tap(find.widgetWithText(McButton, '发布').last);
    await settle(tester);
    final post = server.posts.values.single;
    expect(post['isReview'], isFalse);
    // 成功提示显示三秒，结束后才进入详情。
    await pumpUntil(
      tester,
      () => location(tester) != '/post/create',
      '发布后离开编辑页',
    );
    expect(location(tester), '/');
    await settle(tester);
    expect(find.text('出售台灯'), findsWidgets);
    final me = auth(tester).user!.id;
    expect(await SchoolDrafts(me).read('post-title'), '', reason: '发布后删除草稿');

    // 另一端的管理员经同一接口审核并评论。
    final admin = server.issue(
      server.accounts['bob@b.test']!,
      bob,
      'Web',
    )['accessToken'];
    Future<void> asAdmin(String method, String path, Object body) =>
        dio.request<Object?>(
          path,
          data: body,
          options: ApiService.anonymousOptions().copyWith(
            method: method,
            headers: {'Authorization': 'Bearer $admin'},
          ),
        );
    await complete(
      tester,
      asAdmin('PUT', '/v2/s/beta/Post/${post['id']}/review', {
        'approved': true,
      }),
      '管理员审核',
    );
    expect(post['isReview'], isTrue);
    await complete(
      tester,
      asAdmin('POST', '/v2/s/beta/Comment', {
        'postId': post['id'],
        'content': '还在吗',
      }),
      '管理员评论',
    );

    router(tester).go('/notifications');
    await settle(tester);
    expect(find.textContaining('出售台灯'), findsWidgets);
    expect(find.textContaining('还在吗'), findsWidgets);

    router(tester).go('/post/${post['id']}');
    await settle(tester);
    expect(find.text('还在吗'), findsOneWidget);
    await tester.ensureVisible(find.text('举报').last);
    await tester.tap(find.text('举报').last);
    await settle(tester);
    await tester.ensureVisible(find.text('提交举报'));
    await tester.pump();
    await tester.tap(find.text('提交举报'));
    await pumpUntil(tester, () => server.reports.isNotEmpty, '举报已提交');
    final comment = server.comments.values.single;
    expect(server.reports.single['targetId'], comment['id']);
    expect(server.reports.single['targetType'], 1, reason: '合同使用数字枚举');
    // 让成功提示的计时器结束。
    await settle(tester);
    await settle(tester);
    expectNoForeignTokens();
  });

  testWidgets('V33 推送落地他校：取消时留在原校，确认后以该校登录状态打开', (tester) async {
    final target = server.addPost('beta', bob, '乙校帖子');
    await signedIn('xauat', alice);
    await start(tester);
    expect(location(tester), '/');
    server.requests.clear();

    final push = SchoolLink.fromPush({
      'type': 'PostReply',
      'schoolSlug': 'beta',
      'deepLink': '/s/beta/post/${target['id']}',
      'targetId': target['id'],
    });
    router(tester).go(push.landing);
    await settle(tester);
    expect(find.text('前往乙校？'), findsOneWidget);
    expect(
      server.requests
          .where((r) => r.path.contains('/beta/'))
          .map((r) => r.path)
          .toSet(),
      {'/v2/s/beta/info'},
    );
    await tester.tap(find.text('留在当前学校'));
    await settle(tester);
    expect([scope.slug, location(tester)], ['xauat', '/']);
    expect(auth(tester).user!.id, alice.id);

    router(tester).go(push.landing);
    await settle(tester);
    await tester.tap(find.text('切换并打开'));
    await settle(tester);
    expect([scope.slug, location(tester)], ['beta', '/post/${target['id']}']);
    expect(find.text('乙校帖子'), findsWidgets);
    expect(auth(tester).status, AuthStatus.unauthenticated, reason: '不携带原校身份');
    expectNoForeignTokens();
    expect(
      server.requests
          .where((r) => r.path.startsWith('/v2/s/beta/'))
          .map((r) => r.tokenOwner),
      everyElement(isNull),
    );

    server.requests.clear();
    await scope.switchTo('xauat');
    await settle(tester);
    expect(auth(tester).user!.id, alice.id, reason: '回到原校后恢复原登录状态');
    expect(
      server.requests
          .where((r) => r.path == '/v2/s/xauat/Auth/me')
          .map((r) => (r.tokenOwner, r.status)),
      contains(('xauat', 200)),
      reason: '恢复学校后重新向服务端鉴权',
    );

    // 目标学校已有登录状态时，确认后以该校身份重新鉴权并打开。
    await signedIn('beta', bob);
    server.requests.clear();
    router(tester).go(push.landing);
    await settle(tester);
    await tester.tap(find.text('切换并打开'));
    await settle(tester);
    expect([scope.slug, location(tester)], ['beta', '/post/${target['id']}']);
    expect(auth(tester).user!.id, bob.id);
    expect(
      server.requests
          .where((r) => r.path == '/v2/s/beta/Auth/me')
          .map((r) => (r.tokenOwner, r.status)),
      contains(('beta', 200)),
    );
    expectNoForeignTokens();
  });

  testWidgets('V33 系统深链：旧链接属于西建大，不支持的地址提示升级', (tester) async {
    final old = server.addPost('xauat', alice, '旧帖子');
    await scope.switchTo('beta');
    await signedIn('beta', bob);
    await start(tester);
    await tester.binding.handlePushRoute(
      'https://lumalis.luckyfishes.site/post/${old['id']}',
    );
    await settle(tester);
    expect(find.text('前往西建大？'), findsOneWidget);
    await tester.tap(find.text('切换并打开'));
    await settle(tester);
    expect(find.text('旧帖子'), findsWidgets);

    router(tester).go('/s/xauat/market/new-feature');
    await settle(tester);
    expect(find.textContaining('请升级应用'), findsOneWidget);
  });

  testWidgets('V34 从旧版升级后直接进入西建大，无须重新登录', (tester) async {
    final tokens = server.issue(
      server.accounts['alice@a.test']!,
      alice,
      'Mobile',
    );
    FlutterSecureStorage.setMockInitialValues({
      'auth.access_token': tokens['accessToken'] as String,
      'auth.refresh_token': tokens['refreshToken'] as String,
    });
    SharedPreferences.setMockInitialValues({
      'auth.user': '{"id":"${alice.id}","name":"alice"}',
    });
    await start(tester);
    expect([scope.slug, location(tester)], ['xauat', '/']);
    expect(auth(tester).user!.email, isNull);
    expect(find.byType(SchoolSwitchTile), findsNothing);
    router(tester).go('/profile');
    await settle(tester);
    expect(find.text('西建大'), findsOneWidget);
    expect(find.text('al****@a.test'), findsOneWidget);
  });

  testWidgets('V33 登出清除本人草稿与会话，换号后没有上一账号的数据', (tester) async {
    server.addMember('xauat', server.addAccount('carol@a.test'));
    await signedIn('xauat', alice);
    await start(tester);
    router(tester).go('/profile');
    await settle(tester);
    expect(find.text('al****@a.test'), findsOneWidget);
    router(tester).push('/post/create');
    await settle(tester);
    await tester.enterText(find.byType(EditableText).at(0), 'alice 的草稿');
    await settle(tester);
    expect(await SchoolDrafts(alice.id).read('post-title'), 'alice 的草稿');

    final before = ProviderScope.containerOf(
      tester.element(find.byType(MarketOursApp)),
    );
    unawaited(before.read(authControllerProvider.notifier).logout());
    await settle(tester);
    expect(location(tester), '/login');
    expect(await SchoolDrafts(alice.id).read('post-title'), '');
    expect(await SecureAuthStorage(slug: 'xauat').readSession(), isNull);
    expect(server.sessions.values.every((s) => s.revoked), isTrue);
    expect(
      ProviderScope.containerOf(tester.element(find.byType(MarketOursApp))),
      isNot(same(before)),
    );

    await login(tester, 'carol@a.test');
    expect(auth(tester).user!.name, 'carol');
    router(tester).go('/profile');
    await settle(tester);
    expect(find.text('ca****@a.test'), findsOneWidget);
    expect(find.text('al****@a.test'), findsNothing);
    router(tester).push('/post/create');
    await settle(tester);
    expect(location(tester), '/post/create');
    expect(find.text('alice 的草稿'), findsNothing);
  });

  testWidgets('V33 离线启动保留登录状态；离线登出仍清除本机数据', (tester) async {
    await signedIn('beta', bob);
    await scope.switchTo('beta');
    SharedPreferences.setMockInitialValues({
      'school.current': 'beta',
      'school.beta.user': '{"id":"${bob.id}","name":"bob"}',
    });
    server.offline = true;
    await start(tester);
    expect([scope.slug, location(tester)], ['beta', '/']);
    expect(auth(tester).status, AuthStatus.authenticated);
    expect(await SecureAuthStorage(slug: 'beta').readRefreshToken(), isNotNull);

    ProviderScope.containerOf(tester.element(find.byType(MarketOursApp)))
        .read(authControllerProvider.notifier)
        .logout();
    await settle(tester);
    expect(location(tester), '/login');
    expect(await SecureAuthStorage(slug: 'beta').readSession(), isNull);
  });

  testWidgets('V17 已属于他校时提示转校，并可用账号会话提交申请', (tester) async {
    await scope.switchTo('beta');
    await start(tester);
    await login(tester, 'alice@a.test');
    expect(find.text('你已加入其他学校'), findsOneWidget);
    expect(await SecureAuthStorage(slug: 'beta').readSession(), isNull);

    await tester.tap(find.text('申请转校'));
    await settle(tester);
    await tester.enterText(find.byType(EditableText).at(0), 'alice@a.test');
    await tester.enterText(find.byType(EditableText).at(1), 'Passw0rd');
    await tester.tap(find.widgetWithText(McButton, '登录').last);
    await settle(tester);
    await tester.tap(find.text('乙校').last);
    await tester.pump();
    await tester.enterText(find.byType(EditableText).last, '转专业');
    await tester.pump();
    await tester.ensureVisible(find.widgetWithText(McButton, '申请转校').last);
    await tester.tap(find.widgetWithText(McButton, '申请转校').last);
    await settle(tester);
    await tester.tap(find.text('确认').last);
    await settle(tester);
    expect(server.transfers.single['targetSlug'], 'beta');
    expect(find.text('待处理'), findsOneWidget);
    expect(
      server.requests
          .where((r) => r.tokenOwner == 'account')
          .map((r) => r.path),
      everyElement(startsWith('/v2/account')),
    );
  });

  testWidgets('只有一所学校时，转校与离开学校按钮均置灰不可点击', (tester) async {
    server.schools.remove('beta');
    await signedIn('xauat', alice);
    await start(tester);

    router(tester).push(AppRoutePaths.account);
    await settle(tester);

    expect(find.text('西建大'), findsOneWidget);
    expect(find.text('正常'), findsOneWidget);
    expect(find.text('当前仅有一所学校，暂不支持转校或离开学校。'), findsOneWidget);
    final transferButton = tester.widget<McButton>(
      find.widgetWithText(McButton, '申请转校'),
    );
    final leaveButton = tester.widget<McButton>(
      find.widgetWithText(McButton, '离开学校'),
    );
    expect(transferButton.onPressed, isNull);
    expect(leaveButton.onPressed, isNull);
  });

  test('V33 反馈标注当前学校', () {
    expect(feedbackConfigFor('beta').school, 'beta');
    expect(feedbackConfigFor('xauat'), isA<FeedbackConfig>());
  });
}
