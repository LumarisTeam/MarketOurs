import 'package:dio/dio.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mobile_app/models/auth.dart';
import 'package:mobile_app/models/comment.dart';
import 'package:mobile_app/models/post.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/school/school_drafts.dart';
import 'package:mobile_app/school/school_image.dart';
import 'package:mobile_app/school/school_link.dart';
import 'package:mobile_app/school/school_models.dart';
import 'package:mobile_app/school/school_scope.dart';
import 'package:mobile_app/school/school_service.dart';
import 'package:mobile_app/services/api_service.dart';
import 'package:mobile_app/services/auth_service.dart';
import 'package:mobile_app/services/auth_storage.dart';
import 'package:mobile_app/services/comment_service.dart';
import 'package:mobile_app/services/error_messages.dart';
import 'package:mobile_app/services/file_service.dart';
import 'package:mobile_app/services/post_service.dart';
import 'package:mobile_app/services/share_service.dart';
import 'package:mobile_app/services/user_service.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'support/platform_fakes.dart';
import 'support/school_api.dart';

/// 真实传输层、网关与会话存储对照内存接口。
void main() {
  final binding = TestWidgetsFlutterBinding.ensureInitialized();
  (binding as AutomatedTestWidgetsFlutterBinding).defaultTestTimeout =
      const Timeout(Duration(seconds: 40));
  final scope = SchoolScope.instance;
  final api = ApiService();
  final original = api.dio.httpClientAdapter;
  late FakeSchoolApi server;
  late FakeMember alice, bob;
  var ended = 0;

  test('待审和拒绝保留入校凭证，不建立会话', () {
    for (final status in ['ReviewPending', 'ReviewRejected']) {
      expect(
        () => tokenFromOutcome(<String, dynamic>{
          'status': status,
          'joinPolicy': 'InviteOrReview',
          'ticket': 't',
        }),
        throwsA(
          isA<SchoolEnrollmentRequired>()
              .having((e) => e.reviewStatus, 'reviewStatus', status)
              .having((e) => e.ticket, 'ticket', 't'),
        ),
      );
    }
  });

  setUp(() {
    SharedPreferences.setMockInitialValues({});
    FlutterSecureStorage.setMockInitialValues({});
    scope.reset();
    ended = 0;
    server = FakeSchoolApi()
      ..addSchool('xauat', '西建大')
      ..addSchool('beta', '乙校');
    alice = server.addMember('xauat', server.addAccount('alice@a.test'));
    bob = server.addMember('beta', server.addAccount('bob@b.test'));
    api.dio.httpClientAdapter = server;
  });
  tearDown(() {
    scope.reset();
    api.dio.httpClientAdapter = original;
  });

  /// 与 AuthController 相同的装配方式：每次进入学校都绑定该校的会话存储。
  Future<SecureAuthStorage> enter(String slug) async {
    if (scope.slug != slug) await scope.switchTo(slug);
    final storage = SecureAuthStorage();
    api.configureAuth(
      storage: storage,
      onUnauthorized: () async {
        if (await storage.readSession() == null) return;
        ended++;
        await storage.clear();
      },
    );
    return storage;
  }

  Future<SecureAuthStorage> signIn(String slug, String login) async {
    final storage = await enter(slug);
    final result = await AuthService().login(
      LoginRequest(account: login, password: 'Passw0rd', deviceType: 'Mobile'),
    );
    await storage.saveTokens(result.data!);
    return storage;
  }

  Matcher failsWith(int status) => throwsA(
    isA<DioException>().having((e) => e.response?.statusCode, 'status', status),
  );
  final isCancelled = throwsA(
    isA<DioException>().having((e) => e.type, 'type', DioExceptionType.cancel),
  );

  test('V32 V33 各校会话分开保存，浏览外校不携带原校令牌', () async {
    await signIn('xauat', 'alice@a.test');
    server.addPost('beta', bob, '乙校帖子');
    await enter('beta');
    server.requests.clear();
    final page = (await PostService().getPosts()).data!;
    expect(page.items.single.title, '乙校帖子');
    expect(page.items.single.userId, bob.id);
    expect(page.totalCount, 1);
    await expectLater(UserService().getProfile(), failsWith(401));
    expect(server.requests.map((r) => r.tokenOwner), everyElement(isNull));

    await enter('xauat');
    expect((await UserService().getProfile()).data!.id, alice.id);
    expect(server.requests.last.tokenOwner, 'xauat');
  });

  test('V33 切校后存储尚未重新绑定时，旧令牌也不会发往新学校', () async {
    await signIn('xauat', 'alice@a.test');
    await scope.switchTo('beta');
    server.requests.clear();
    await PostService().getPosts();
    expect(server.requests.single.tokenOwner, isNull);
  });

  test('V32 切校取消在途请求，迟到的响应不返回给页面', () async {
    await signIn('xauat', 'alice@a.test');
    server.addPost('xauat', alice, '甲校帖子');
    final gate = server.hold(RegExp(r'GET /v2/s/xauat/Post$'));
    final late = expectLater(PostService().getPosts(), isCancelled);
    await pumpEventQueue();
    expect(server.requests.last.isHeld, isTrue);
    await scope.switchTo('beta');
    gate.complete();
    await late;
  });

  test('V32 并发请求只刷新一次，且学校与设备不变', () async {
    server.tokenLifetime = const Duration(seconds: 5);
    final storage = await signIn('xauat', 'alice@a.test');
    server
      ..tokenLifetime = const Duration(minutes: 20)
      ..requests.clear();
    await Future.wait([
      PostService().getPosts(),
      PostService().getPostTags(),
      PostService().getHotPosts(),
      UserService().getProfile(),
    ]);
    expect(
      server.requests
          .where((r) => r.path.endsWith('/refresh'))
          .map((r) => r.path),
      ['/v2/s/xauat/Auth/refresh'],
    );
    expect(server.requests.where((r) => r.status >= 400), isEmpty);
    expect(
      (await storage.readRefreshToken()),
      server.sessions.values.first.refresh,
    );
  });

  test('V33 断网或刷新服务故障时保留会话，被拒绝时才结束', () async {
    server.tokenLifetime = const Duration(seconds: 5);
    final storage = await signIn('beta', 'bob@b.test');
    server.tokenLifetime = const Duration(minutes: 20);

    server.offline = true;
    await expectLater(UserService().getProfile(), throwsA(isA<DioException>()));
    server
      ..offline = false
      ..refreshStatus = 503;
    await expectLater(UserService().getProfile(), failsWith(503));
    expect(await storage.readRefreshToken(), isNotNull);
    expect(ended, 0);

    server.refreshStatus = 0;
    for (final session in server.sessions.values) {
      session.revoked = true;
    }
    await expectLater(UserService().getProfile(), throwsA(isA<DioException>()));
    expect(await storage.readSession(), isNull);
    expect(ended, 1);
  });

  test('V33 会话撤销后对象返回 404 时确认身份并结束会话', () async {
    final storage = await signIn('beta', 'bob@b.test');
    final post = server.addPost('beta', bob, '待审', isReview: false);
    expect(
      (await PostService().getPost(post['id'] as String)).data!.title,
      '待审',
    );
    await expectLater(PostService().getPost('none'), failsWith(404));
    expect(await storage.readSession(), isNotNull, reason: '普通 404 不影响会话');
    server.sessions.values.single.revoked = true;
    await expectLater(
      PostService().getPost(post['id'] as String),
      throwsA(isA<DioException>()),
    );
    expect(await storage.readSession(), isNull);
  });

  test('V34 旧版会话移入西建大并通过 V2 刷新', () async {
    server.tokenLifetime = const Duration(seconds: 5);
    final tokens = server.issue(
      server.accounts['alice@a.test']!,
      alice,
      'Mobile',
    );
    server.tokenLifetime = const Duration(minutes: 20);
    FlutterSecureStorage.setMockInitialValues({
      'auth.access_token': tokens['accessToken'] as String,
      'auth.refresh_token': tokens['refreshToken'] as String,
    });
    SharedPreferences.setMockInitialValues({
      'auth.user': '{"id":"${alice.id}","name":"alice"}',
    });
    final storage = await enter('xauat');
    expect((await storage.readSession())!.user!.id, alice.id);
    await PostService().getPosts();
    expect(server.requests.first.path, '/v2/s/xauat/Auth/refresh');
    const secure = FlutterSecureStorage();
    expect(await secure.read(key: 'auth.refresh_token'), isNull);
    expect(
      (await SharedPreferences.getInstance()).getString('auth.user'),
      isNull,
    );
    expect(await SecureAuthStorage(slug: 'beta').readSession(), isNull);
  });

  test('V34 所有学校统一使用 V2 资料、改密与联系方式接口，未映射旧路径一律拒绝', () async {
    for (final (slug, login, member) in [
      ('xauat', 'alice@a.test', alice),
      ('beta', 'bob@b.test', bob),
    ]) {
      await signIn(slug, login);
      server.requests.clear();
      final profile = (await UserService().getProfile()).data!;
      expect(profile.id, member.id);
      expect(profile.email, isNull, reason: '登录标识由 /v2/account 统一提供');
      final overview = await SchoolService().overview();
      expect(overview.maskedEmail, contains('****'));
      await api.dio.put('/User/profile', data: {'info': '保留简介'});
      await api.dio.put('/User/profile', data: {'name': '新昵称'});
      expect(member.info, '保留简介');
      expect(
        server.requests.map((r) => r.path),
        everyElement(startsWith('/v2/')),
        reason: '$slug 不应再发出任何旧版业务请求',
      );
    }

    await signIn('xauat', 'alice@a.test');
    server.requests.clear();
    await expectLater(
      api.dio.put(
        '/User/password',
        data: {'oldPassword': 'a', 'newPassword': 'b'},
      ),
      failsWith(404),
    );
    await expectLater(api.dio.get('/Auth/captcha-challenge'), failsWith(404));
    await expectLater(api.dio.get('/Auth/external-providers'), failsWith(404));
    await expectLater(api.dio.post('/Auth/verify-captcha'), failsWith(404));
    expect(server.requests, isEmpty, reason: '未命中 V2 映射时不回退 V1');

    await signIn('beta', 'bob@b.test');
    server.requests.clear();
    await UserService().changePassword(
      ChangePasswordRequest(oldPassword: 'Passw0rd', newPassword: 'New-Pass-1'),
    );
    final flow = await SchoolService().sendContactCode('new@b.test');
    await SchoolService().changeContact(
      flowId: flow,
      contact: 'new@b.test',
      code: '123456',
    );
    expect(server.requests.map((r) => r.path), [
      '/v2/account/password',
      '/v2/account/contact/send-code',
      '/v2/account/contact',
    ]);
  });

  test('V31 注册、邀请入校、上传、发帖、评论树与角色按合同转换', () async {
    server.addSchool(
      'beta',
      '乙校',
      joinPolicy: 'Invite',
      postReviewRequired: true,
    );
    final storage = await enter('beta');
    final auth = AuthService();
    final flowId = (await auth.register(
      UserCreateDto(
        account: 'new@b.test',
        password: 'Passw0rd',
        name: '小新',
        captchaToken: 'proof',
      ),
    )).data!;
    late SchoolEnrollmentRequired required;
    try {
      await auth.verifyRegistrationCode(
        flowId: flowId,
        account: 'new@b.test',
        code: '123456',
      );
      fail('应要求确认入校');
    } on SchoolEnrollmentRequired catch (e) {
      required = e;
    }
    expect(required.joinPolicy, 'Invite');
    await expectLater(
      auth.confirmMembership(ticket: required.ticket!, inviteCode: 'wrong'),
      throwsA(
        isA<DioException>().having(
          extractErrorCode,
          'code',
          AppErrorCodes.invitationInvalid,
        ),
      ),
    );
    final token = (await auth.confirmMembership(
      ticket: required.ticket!,
      inviteCode: 'join-code',
    )).data!;
    await storage.saveTokens(token);

    final key = (await FileService().getUploadKey()).data!['key'] as String;
    final form = FormData.fromMap({
      'file': MultipartFile.fromBytes(FakeSchoolApi.pixel, filename: 'a.png'),
    });
    final uploaded = await api.dio.post(
      '/File/upload/stream',
      data: form,
      queryParameters: {'key': key},
    );
    final images = (uploaded.data['data'] as List).cast<String>();
    expect(images.single, startsWith('/v2/s/beta/File/'));
    expect(server.requests.last.query, isEmpty, reason: '凭证不进入地址');

    final post = (await PostService().createPost(
      PostCreateDto(
        title: '台灯',
        content: '九成新',
        images: images,
        userId: '',
        uploadKey: key,
      ),
    )).data!;
    expect(post.isReview, isFalse);
    final comments = CommentService();
    final root = (await comments.createComment(
      CommentCreateDto(content: '一', userId: '', postId: post.id),
    )).data!;
    await comments.replyToComment(
      root.id,
      CommentCreateDto(content: '二', userId: '', postId: post.id),
    );
    final tree = (await PostService().getPostComments(post.id, 'recent')).data!;
    expect(tree.single.repliedComments!.single.content, '二');
  });

  test('V33 链接、二维码与推送只按其声明的学校落地', () {
    SchoolLink? parse(String value) => SchoolLink.parse(Uri.parse(value));
    expect(parse('https://lumalis.luckyfishes.site/post/p1')!.slug, 'xauat');
    expect(
      parse('https://lumalis.luckyfishes.site/s/beta/post/p1')!.slug,
      'beta',
    );
    expect(parse('marketours://s/beta/post/p1')!.location, '/post/p1');
    for (final bad in [
      'https://evil.test/s/beta/post/p1',
      'javascript:alert(1)',
      '/s/BAD_/post/1',
      'marketours://oauth-callback?authCode=x',
      '//evil.test/post/1',
    ]) {
      expect(parse(bad), isNull, reason: bad);
    }
    expect(parse('/s/beta/market/new-feature')!.isSupported, isFalse);

    final push = SchoolLink.fromPush({
      'type': 'PostReply',
      'schoolSlug': 'beta',
      'deepLink': '/s/beta/post/p1',
      'targetId': 'p1',
      'params': '{}',
    });
    expect([push.slug, push.location], ['beta', '/post/p1']);
    final review = SchoolLink.fromPush({
      'schoolSlug': 'beta',
      'deepLink': '/s/beta/notifications',
      'targetId': 'review-1',
    });
    expect(review.location, '/notifications');
    expect(SchoolLink.fromPush({'targetId': 'old'}).slug, 'xauat');
    expect(
      SchoolLink.fromPush({
        'schoolSlug': 'beta',
        'deepLink': 'https://evil.test/x',
      }).location,
      '/notifications',
    );
    expect(push.landing, startsWith('/open-school?'));
  });

  test('V33 分享地址包含当前学校', () async {
    expect(
      const ShareService().buildPostShareUrl('p1'),
      endsWith('/s/xauat/post/p1'),
    );
    await scope.switchTo('beta');
    expect(
      const ShareService().buildPostShareUrl('p1'),
      endsWith('/s/beta/post/p1'),
    );
  });

  test('V33 草稿按学校与成员隔离，旧页面不能写入新学校', () async {
    final drafts = SchoolDrafts('m1');
    final controller = TextEditingController();
    await drafts.attach('post-title', controller);
    controller.text = '甲校草稿';
    await pumpEventQueue();
    expect(await SchoolDrafts('m1').read('post-title'), '甲校草稿');
    expect(await SchoolDrafts('m2').read('post-title'), '');
    await scope.switchTo('beta');
    expect(await SchoolDrafts('m1').read('post-title'), '');
    controller.text = '切校后的输入';
    await pumpEventQueue();
    expect(await SchoolDrafts('m1').read('post-title'), '');
    await drafts.clear();
    final prefs = await SharedPreferences.getInstance();
    expect(prefs.getKeys().where((k) => k.startsWith('draft.')), isEmpty);
  });

  testWidgets('V33 私有图片凭授权读取，只属于当前学校，登出后不可再用', (tester) async {
    fakePathProvider();
    await tester.runAsync(() async {
      server.addSchool('beta', '乙校', readPolicy: 'MembersOnly');
      final path = server.addFile('beta');
      await signIn('beta', 'bob@b.test');
      final provider = schoolImageProvider(path)! as PrivateSchoolImage;
      Future<bool> loads(ImageProvider image) async {
        final done = ValueNotifier<bool?>(null);
        final listener = ImageStreamListener(
          (_, _) => done.value = true,
          onError: (_, _) => done.value = false,
        );
        final stream = image.resolve(ImageConfiguration.empty)
          ..addListener(listener);
        for (var i = 0; done.value == null && i < 100; i++) {
          await Future<void>.delayed(const Duration(milliseconds: 10));
        }
        stream.removeListener(listener);
        return done.value ?? false;
      }

      expect(await loads(provider), isTrue);
      expect(server.requests.last.tokenOwner, 'beta');
      expect(PaintingBinding.instance.imageCache.currentSize, 1);

      scope.restart();
      expect(PaintingBinding.instance.imageCache.currentSize, 0);
      expect(await loads(provider), isFalse, reason: '旧代次的图片不能再取用');

      await enter('xauat');
      expect(schoolImageProvider(path), isNull);
      expect(schoolImageProvider('${ApiService.baseUrl}$path'), isNull);
      expect(isPrivateSchoolImage('/uploads/a.png'), isFalse);
      expect(schoolImageProvider('/uploads/a.png'), isNotNull);
    });
  });

  test('V31 学校错误码显示固定文案，不回显服务端文字', () async {
    server.schools['beta']!['status'] = 'Suspended';
    await enter('beta');
    try {
      await SchoolService().info('beta');
      fail('应失败');
    } on DioException catch (error) {
      expect(extractErrorCode(error), AppErrorCodes.schoolSuspended);
      expect(extractErrorFromException(error), isNot(contains('server text')));
    }
  });
}
