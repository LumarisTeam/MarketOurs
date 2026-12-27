import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/components/report_sheet.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/models/api_response.dart';
import 'package:mobile_app/models/auth_session.dart';
import 'package:mobile_app/models/comment.dart';
import 'package:mobile_app/models/like_toggle_result.dart';
import 'package:mobile_app/models/post.dart';
import 'package:mobile_app/models/report.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/pages/post/post_detail_screen.dart';
import 'package:mobile_app/pages/post/widgets/post_detail_comment_widgets.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/providers/post_feed_provider.dart';
import 'package:mobile_app/services/post_service.dart';
import 'package:mobile_app/services/report_service.dart';

class _FakeReportService implements ReportService {
  final List<CreateReportRequest> requests = [];

  @override
  Future<ApiResponse> createReport(CreateReportRequest request) async {
    requests.add(request);
    return ApiResponse(code: 200, message: 'ok', data: null);
  }
}

class _FakePostService extends PostService {
  _FakePostService(this.post, {this.comments = const []});

  final PostDto post;
  final List<CommentDto> comments;
  PostUpdateDto? update;

  @override
  Future<ApiResponse<LikeToggleResult>> likePost(String id) async =>
      ApiResponse(
        code: 200,
        message: 'ok',
        data: LikeToggleResult(
          isLiked: true,
          isDisliked: false,
          likeCount: 2,
          dislikeCount: 0,
        ),
      );

  @override
  Future<ApiResponse<List<PostTagDto>>> getPostTags() async =>
      ApiResponse(code: 200, message: 'ok', data: [post.tag!]);

  @override
  Future<ApiResponse<PostDto>> updatePost(
    String id,
    PostUpdateDto request,
  ) async {
    update = request;
    return ApiResponse(code: 200, message: 'ok', data: post);
  }

  @override
  Future<ApiResponse<PostDto>> getPost(String id) async {
    return ApiResponse<PostDto>(code: 200, message: 'ok', data: post);
  }

  @override
  Future<ApiResponse<List<CommentDto>>> getPostComments(
    String id,
    String type,
  ) async {
    return ApiResponse<List<CommentDto>>(
      code: 200,
      message: 'ok',
      data: comments,
    );
  }
}

class _StaticAuthController extends AuthController {
  _StaticAuthController(this._user);

  final UserDto? _user;

  @override
  Future<AuthState> build() async {
    if (_user == null) {
      return const AuthState(status: AuthStatus.unauthenticated);
    }
    return AuthState(
      status: AuthStatus.authenticated,
      session: AuthSession(accessToken: 'token', user: _user),
    );
  }
}

Widget _wrapApp(Widget home) {
  return CupertinoApp(
    locale: const Locale('zh'),
    localizationsDelegates: const [
      AppLocalizations.delegate,
      GlobalMaterialLocalizations.delegate,
      GlobalCupertinoLocalizations.delegate,
      GlobalWidgetsLocalizations.delegate,
    ],
    supportedLocales: AppLocalizations.supportedLocales,
    builder: (context, child) => McThemeData.wrap(
      colors: McColors.light,
      locale: const Locale('zh'),
      child: child!,
    ),
    home: home,
  );
}

void main() {
  testWidgets('report sheet requires description for Other and submits it', (
    tester,
  ) async {
    final fakeService = _FakeReportService();
    await tester.pumpWidget(
      _wrapApp(
        Builder(
          builder: (context) => McPageScaffold(
            title: 'Test',
            child: McButton.primary(
              onPressed: () => showReportSheet(
                context,
                targetType: ReportTargetType.post,
                targetId: 'post-1',
                reportService: fakeService,
              ),
              child: const Text('打开举报'),
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('打开举报'));
    await tester.pumpAndSettle();

    // Select "其他"
    await tester.tap(find.text('其他'));
    await tester.pumpAndSettle();
    expect(find.text('补充说明（必填）'), findsOneWidget);

    // Submitting without description is blocked.
    await tester.tap(find.text('提交举报'));
    await tester.pumpAndSettle();
    expect(fakeService.requests, isEmpty);

    // Enter description and submit.
    await tester.enterText(find.byType(McField), '包含不实信息');
    await tester.pump();
    await tester.tap(find.text('提交举报'));
    await tester.pumpAndSettle();

    expect(fakeService.requests, hasLength(1));
    expect(fakeService.requests.single.reason, ReportReason.other);
    expect(fakeService.requests.single.description, '包含不实信息');
  });

  final samplePost = PostDto(
    id: 'p1',
    title: '测试帖子',
    content: '正文内容',
    userId: 'author-1',
    author: UserSimpleDto(id: 'author-1', name: '作者'),
    likes: 1,
    dislikes: 0,
    watch: 10,
    commentsCount: 0,
  );

  testWidgets('non-owner regular user cannot see delete post action', (
    tester,
  ) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authControllerProvider.overrideWith(
            () => _StaticAuthController(
              UserDto(id: 'viewer-1', name: '路人', role: 'User'),
            ),
          ),
          postServiceProvider.overrideWithValue(_FakePostService(samplePost)),
        ],
        child: _wrapApp(const PostDetailScreen(postId: 'p1')),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byIcon(CupertinoIcons.ellipsis));
    await tester.pumpAndSettle();

    expect(find.text('举报帖子'), findsOneWidget);
    expect(find.text('删除帖子'), findsNothing);
    expect(find.text('编辑帖子'), findsNothing);
  });

  testWidgets('post owner sees edit and delete but not report', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authControllerProvider.overrideWith(
            () => _StaticAuthController(
              UserDto(id: 'author-1', name: '作者', role: 'User'),
            ),
          ),
          postServiceProvider.overrideWithValue(_FakePostService(samplePost)),
        ],
        child: _wrapApp(const PostDetailScreen(postId: 'p1')),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byIcon(CupertinoIcons.ellipsis));
    await tester.pumpAndSettle();

    expect(find.text('举报帖子'), findsNothing);
    expect(find.text('编辑帖子'), findsOneWidget);
    expect(find.text('删除帖子'), findsOneWidget);
  });

  testWidgets('admin non-owner sees report and delete but not edit', (
    tester,
  ) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authControllerProvider.overrideWith(
            () => _StaticAuthController(
              UserDto(id: 'admin-1', name: '管理员', role: 'Admin'),
            ),
          ),
          postServiceProvider.overrideWithValue(_FakePostService(samplePost)),
        ],
        child: _wrapApp(const PostDetailScreen(postId: 'p1')),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byIcon(CupertinoIcons.ellipsis));
    await tester.pumpAndSettle();

    expect(find.text('举报帖子'), findsOneWidget);
    expect(find.text('编辑帖子'), findsNothing);
    expect(find.text('删除帖子'), findsOneWidget);
  });

  testWidgets('post detail comment count includes nested replies', (
    tester,
  ) async {
    final nestedComments = [
      CommentDto(
        id: 'c1',
        content: '顶层评论',
        userId: 'u1',
        author: UserSimpleDto(id: 'u1', name: '甲'),
        postId: 'p1',
        repliedComments: [
          CommentDto(
            id: 'c2',
            content: '二级回复',
            userId: 'u2',
            author: UserSimpleDto(id: 'u2', name: '乙'),
            postId: 'p1',
            parentCommentId: 'c1',
            repliedComments: [
              CommentDto(
                id: 'c3',
                content: '三级回复',
                userId: 'u3',
                author: UserSimpleDto(id: 'u3', name: '丙'),
                postId: 'p1',
                parentCommentId: 'c2',
              ),
            ],
          ),
        ],
      ),
    ];

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authControllerProvider.overrideWith(
            () => _StaticAuthController(
              UserDto(id: 'viewer-1', name: '路人', role: 'User'),
            ),
          ),
          postServiceProvider.overrideWithValue(
            _FakePostService(samplePost, comments: nestedComments),
          ),
        ],
        child: _wrapApp(const PostDetailScreen(postId: 'p1')),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('评论 3'), findsOneWidget);
    expect(find.text('评论 1'), findsNothing);
  });

  Future<void> pumpDetail(WidgetTester tester, _FakePostService service) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authControllerProvider.overrideWith(
            () => _StaticAuthController(
              UserDto(id: 'author-1', name: '作者', role: 'User'),
            ),
          ),
          postServiceProvider.overrideWithValue(service),
        ],
        child: _wrapApp(const PostDetailScreen(postId: 'p1')),
      ),
    );
    await tester.pumpAndSettle();
  }

  testWidgets('liking a post keeps its tag and IP location', (tester) async {
    final service = _FakePostService(
      PostDto(
        id: 'p1',
        title: '测试帖子',
        content: '正文内容',
        userId: 'author-1',
        author: UserSimpleDto(id: 'author-1', name: '作者'),
        tagId: 't1',
        tag: PostTagDto(id: 't1', name: '二手'),
        ipLocation: '上海',
        likes: 1,
      ),
    );
    await pumpDetail(tester, service);
    expect(find.textContaining('上海'), findsOneWidget);

    await tester.tap(find.byIcon(CupertinoIcons.heart).first);
    await tester.pumpAndSettle();
    expect(find.text('2'), findsOneWidget);
    expect(find.textContaining('上海'), findsOneWidget);

    await tester.tap(find.byIcon(CupertinoIcons.ellipsis));
    await tester.pumpAndSettle();
    await tester.tap(find.text('编辑帖子'));
    await tester.pumpAndSettle();
    final save = find.byWidgetPredicate((it) => it is McButton).last;
    await tester.ensureVisible(save);
    await tester.tap(save);
    await tester.pumpAndSettle(const Duration(seconds: 1));
    expect(service.update?.tagId, 't1');
  });

  for (final width in [390.0, 1200.0]) {
    testWidgets('long comment lists build lazily at $width', (tester) async {
      tester.view
        ..physicalSize = Size(width, 844)
        ..devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await pumpDetail(
        tester,
        _FakePostService(
          samplePost,
          comments: [
            for (var i = 0; i < 100; i++)
              CommentDto(id: 'c$i', content: '第$i条', userId: 'u', postId: 'p1'),
          ],
        ),
      );
      expect(tester.takeException(), isNull);
      final threads = find.byType(PostDetailCommentThread, skipOffstage: false);
      expect(threads, findsWidgets);
      expect(threads.evaluate().length, lessThan(30));
      expect(
        tester.getSize(threads.first).width,
        width < 720 ? width : lessThan(720),
      );

      await tester.scrollUntilVisible(
        find.text('第99条'),
        2000,
        scrollable: find
            .descendant(
              of: find.byType(CustomScrollView),
              matching: find.byType(Scrollable),
            )
            .first,
      );
      expect(find.text('第99条'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  }
}
