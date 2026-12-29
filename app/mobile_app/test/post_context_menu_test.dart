import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/components/post_card.dart';
import 'package:mobile_app/components/post_context_menu.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/models/api_response.dart';
import 'package:mobile_app/models/auth_session.dart';
import 'package:mobile_app/models/comment.dart';
import 'package:mobile_app/models/post.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/providers/post_feed_provider.dart';
import 'package:mobile_app/services/post_service.dart';

void main() {
  Widget wrapApp(
    Widget child, {
    McColors colors = McColors.light,
    UserDto? currentUser,
  }) {
    return ProviderScope(
      overrides: [
        authControllerProvider.overrideWith(
          () => _FakeAuthController(currentUser),
        ),
        postServiceProvider.overrideWithValue(_FakePostService()),
      ],
      child: CupertinoApp(
        locale: const Locale('zh'),
        supportedLocales: const [Locale('zh')],
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalMaterialLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
        ],
        builder: (context, inner) => McThemeData.wrap(
          colors: colors,
          locale: const Locale('zh'),
          child: inner!,
        ),
        home: CupertinoPageScaffold(
          child: SafeArea(child: SingleChildScrollView(child: child)),
        ),
      ),
    );
  }

  final samplePost = PostDto(
    id: 'post-1',
    title: '这是测试帖子标题',
    content: '这是一段用于测试长按上下文菜单预览的完整正文内容。' * 4,
    userId: 'author-1',
    author: UserSimpleDto(id: 'author-1', name: 'HE胖虎'),
    createdAt: DateTime(2026, 12, 29, 13, 26),
    ipLocation: '陕西',
    likes: 42,
    watch: 1280,
    commentsCount: 2,
  );

  testWidgets(
    'long press opens X-style preview card with comments and action menu',
    (tester) async {
      var openedPost = 0;
      var actionRan = 0;

      await tester.pumpWidget(
        wrapApp(
          PostContextMenu(
            post: samplePost,
            onOpenPost: () => openedPost++,
            commentsLoader: (_) async => [
              CommentDto(
                id: 'c-1',
                content: '第一条预览评论内容',
                author: UserSimpleDto(id: 'u-2', name: '热心同学'),
                createdAt: DateTime(2026, 12, 29, 14, 0),
              ),
            ],
            actions: [
              PostContextMenuAction(
                label: '举报帖子',
                icon: CupertinoIcons.flag,
                onPressed: () => actionRan++,
              ),
              PostContextMenuAction(
                label: '@HE胖虎',
                icon: CupertinoIcons.person,
                showChevron: true,
                onPressed: () {},
              ),
            ],
            child: const Padding(
              padding: EdgeInsets.all(16),
              child: Text('长按这个帖子'),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.longPress(find.text('长按这个帖子'));
      await tester.pumpAndSettle();

      // Preview card shows post title, stats, and loaded comment.
      expect(find.text('这是测试帖子标题'), findsOneWidget);
      expect(find.text('1280 次查看'), findsOneWidget);
      expect(find.text('第一条预览评论内容'), findsOneWidget);

      // Menu shows actions including @author with chevron.
      expect(find.text('举报帖子'), findsOneWidget);
      expect(find.text('@HE胖虎'), findsOneWidget);

      // Tapping an action dismisses the menu and runs the callback.
      await tester.tap(find.text('举报帖子'));
      await tester.pumpAndSettle();

      expect(actionRan, 1);
      expect(openedPost, 0);
      expect(find.text('举报帖子'), findsNothing);
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets('tapping the preview card pops open post detail', (tester) async {
    var openedPost = 0;

    await tester.pumpWidget(
      wrapApp(
        PostContextMenu(
          post: samplePost,
          onOpenPost: () => openedPost++,
          commentsLoader: (_) async => const <CommentDto>[],
          actions: [
            PostContextMenuAction(
              label: '分享',
              icon: CupertinoIcons.share,
              onPressed: () {},
            ),
          ],
          child: const Padding(
            padding: EdgeInsets.all(16),
            child: Text('长按预览'),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.longPress(find.text('长按预览'));
    await tester.pumpAndSettle();

    expect(find.text('这是测试帖子标题'), findsOneWidget);
    await tester.tap(find.text('这是测试帖子标题'));
    await tester.pumpAndSettle();

    expect(openedPost, 1);
    expect(find.text('分享'), findsNothing);
    expect(tester.takeException(), isNull);
  });

  testWidgets('PostCard long press shows X-style menu for logged-in viewer', (
    tester,
  ) async {
    await tester.pumpWidget(
      wrapApp(
        PostCard(post: samplePost),
        currentUser: UserDto(id: 'viewer-1', name: '普通用户'),
      ),
    );
    await tester.pumpAndSettle();

    await tester.longPress(find.text('这是测试帖子标题'));
    await tester.pump(const Duration(milliseconds: 350));

    expect(find.text('复制内容'), findsOneWidget);
    expect(find.text('举报帖子'), findsOneWidget);
    expect(find.text('@HE胖虎'), findsOneWidget);

    // Dismiss by tapping top-left corner of the backdrop.
    await tester.tapAt(const Offset(4, 4));
    await tester.pumpAndSettle();
    expect(find.text('举报帖子'), findsNothing);
    expect(tester.takeException(), isNull);
  });

  testWidgets('dragging across menu rows highlights and selects on release', (
    tester,
  ) async {
    var firstRan = 0;
    var secondRan = 0;

    await tester.pumpWidget(
      wrapApp(
        PostContextMenu(
          post: samplePost,
          onOpenPost: () {},
          commentsLoader: (_) async => const <CommentDto>[],
          actions: [
            PostContextMenuAction(
              label: '复制内容',
              icon: CupertinoIcons.doc_on_doc,
              onPressed: () => firstRan++,
            ),
            PostContextMenuAction(
              label: '分享',
              icon: CupertinoIcons.share,
              onPressed: () => secondRan++,
            ),
          ],
          child: const Padding(
            padding: EdgeInsets.all(16),
            child: Text('长按滑动选择'),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.longPress(find.text('长按滑动选择'));
    await tester.pumpAndSettle();

    final firstCenter = tester.getCenter(find.text('复制内容'));
    final secondCenter = tester.getCenter(find.text('分享'));
    final gesture = await tester.startGesture(firstCenter);
    await tester.pump();
    await gesture.moveTo(secondCenter);
    await tester.pump();
    await gesture.up();
    await tester.pumpAndSettle();

    expect(firstRan, 0);
    expect(secondRan, 1);
    expect(find.text('分享'), findsNothing);
    expect(tester.takeException(), isNull);
  });
}

class _FakeAuthController extends AuthController {
  _FakeAuthController(this._user);

  final UserDto? _user;

  @override
  Future<AuthState> build() async => _user == null
      ? AuthState.unauthenticated()
      : AuthState.authenticated(AuthSession(user: _user));
}

class _FakePostService extends PostService {
  @override
  Future<ApiResponse<List<CommentDto>>> getPostComments(
    String postId,
    String sortBy,
  ) async {
    return ApiResponse<List<CommentDto>>(
      code: 200,
      message: 'ok',
      data: const <CommentDto>[],
    );
  }
}
