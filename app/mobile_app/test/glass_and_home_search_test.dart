import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/models/auth_session.dart';
import 'package:mobile_app/models/post.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/pages/home/home_screen.dart';
import 'package:mobile_app/pages/profile/profile_screen.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/providers/glass_style_provider.dart';
import 'package:mobile_app/providers/post_feed_provider.dart';
import 'package:shared_preferences/shared_preferences.dart';

class _StaticAuthController extends AuthController {
  @override
  Future<AuthState> build() async => AuthState(
    status: AuthStatus.authenticated,
    session: AuthSession(
      accessToken: 'token',
      user: UserDto(id: 'u1', name: '测试用户'),
    ),
  );
}

class _FakeHomeFeedNotifier extends HomeFeedNotifier {
  _FakeHomeFeedNotifier(this._posts);

  final List<PostDto> _posts;

  @override
  Future<HomeFeedState> build() async => HomeFeedState(
    posts: _posts,
    pageIndex: 1,
    hasNextPage: false,
    isLoadingMore: false,
    isRefreshing: false,
    keyword: '',
  );
}

Widget _wrapWithGlass(Widget child) {
  return Consumer(
    builder: (context, ref, _) {
      final style = ref.watch(glassStyleNotifierProvider);
      return CupertinoApp(
        locale: const Locale('zh'),
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalMaterialLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
        ],
        builder: (context, appChild) => McGlassTheme(
          style: style,
          child: McThemeData.wrap(
            colors: McColors.light,
            locale: const Locale('zh'),
            child: appChild!,
          ),
        ),
        home: child,
      );
    },
  );
}

void main() {
  testWidgets('liquid glass switch toggles McGlassTheme style', (tester) async {
    SharedPreferences.setMockInitialValues({});
    McGlassTheme.debugLiquidSupportedOverride = true;
    addTearDown(() => McGlassTheme.debugLiquidSupportedOverride = null);

    final container = ProviderContainer(
      overrides: [
        authControllerProvider.overrideWith(_StaticAuthController.new),
      ],
    );
    addTearDown(container.dispose);

    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: _wrapWithGlass(const ProfileScreen()),
      ),
    );
    await tester.pumpAndSettle();

    final switchFinder = find.byKey(const ValueKey('liquid-glass-switch'));
    await tester.drag(
      find.byType(Scrollable).first,
      const Offset(0, -360),
    );
    await tester.pumpAndSettle();

    expect(container.read(glassStyleNotifierProvider), McGlassStyle.liquid);
    expect(tester.widget<McSwitch>(switchFinder).value, isTrue);

    await tester.tap(switchFinder);
    await tester.pumpAndSettle();

    expect(container.read(glassStyleNotifierProvider), McGlassStyle.frosted);
    expect(tester.widget<McSwitch>(switchFinder).value, isFalse);
  });

  testWidgets('home search moves into AppBar when scrolled down', (
    tester,
  ) async {
    final posts = List.generate(
      12,
      (i) => PostDto(
        id: 'p$i',
        title: '帖子标题 $i',
        content: '这是一段用于测试滚动的帖子正文内容 $i',
        author: UserSimpleDto(id: 'u$i', name: '作者$i'),
        createdAt: DateTime(2026, 12, 25),
      ),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authControllerProvider.overrideWith(_StaticAuthController.new),
          homeFeedProvider.overrideWith(() => _FakeHomeFeedNotifier(posts)),
          postTagsProvider.overrideWith((ref) async => const <PostTagDto>[]),
        ],
        child: _wrapWithGlass(const HomeScreen()),
      ),
    );
    await tester.pumpAndSettle();

    // At top: AppBar shows title, not search field.
    expect(find.byKey(const ValueKey('home-appbar-title')), findsOneWidget);
    expect(
      find.byKey(const ValueKey('home-appbar-search-field')),
      findsNothing,
    );

    // Scroll down: search field appears in AppBar.
    await tester.drag(find.byType(CustomScrollView).first, const Offset(0, -240));
    await tester.pumpAndSettle();

    expect(
      find.byKey(const ValueKey('home-appbar-search-field')),
      findsOneWidget,
    );
    expect(find.byKey(const ValueKey('home-appbar-title')), findsNothing);
  });
}
