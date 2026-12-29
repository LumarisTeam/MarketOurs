import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/components/app_skeletons.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/pages/home/widgets/home_tab_bar.dart';
import 'package:mobile_app/providers/home_tab_provider.dart';

Widget _wrap(
  Widget child, {
  Brightness brightness = Brightness.light,
  bool disableAnimations = false,
  Size size = const Size(390, 844),
}) {
  final colors = brightness == Brightness.dark ? McColors.dark : McColors.light;
  return MediaQuery(
    data: MediaQueryData(
      size: size,
      disableAnimations: disableAnimations,
    ),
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
      home: child,
    ),
  );
}

void main() {
  group('AppSkeletonGate anti-flicker timing', () {
    testWidgets('fast load (< delay) never shows skeleton', (tester) async {
      var loading = true;
      late StateSetter setHostState;

      await tester.pumpWidget(
        _wrap(
          StatefulBuilder(
            builder: (context, setState) {
              setHostState = setState;
              return McPageScaffold(
                title: 'Fast',
                child: AppSkeletonGate(
                  isLoading: loading,
                  skeletonBuilder: (_) => const Text('SKELETON'),
                  childBuilder: (_) => const Text('CONTENT'),
                ),
              );
            },
          ),
        ),
      );

      // Initially pending: neither skeleton nor content shown.
      expect(find.text('SKELETON'), findsNothing);
      expect(find.text('CONTENT'), findsNothing);

      // Data returns at 80ms (< 180ms delay).
      await tester.pump(const Duration(milliseconds: 80));
      setHostState(() => loading = false);
      await tester.pump();

      expect(find.text('SKELETON'), findsNothing);
      expect(find.text('CONTENT'), findsOneWidget);

      // Advancing past delay never retroactively shows skeleton.
      await tester.pump(const Duration(milliseconds: 300));
      expect(find.text('SKELETON'), findsNothing);
      expect(find.text('CONTENT'), findsOneWidget);
    });

    testWidgets(
      'borderline load holds skeleton for minDisplayDuration then crossfades',
      (tester) async {
        var loading = true;
        late StateSetter setHostState;

        await tester.pumpWidget(
          _wrap(
            StatefulBuilder(
              builder: (context, setState) {
                setHostState = setState;
                return McPageScaffold(
                  title: 'Borderline',
                  child: AppSkeletonGate(
                    isLoading: loading,
                    skeletonBuilder: (_) => const Text('SKELETON'),
                    childBuilder: (_) => const Text('CONTENT'),
                  ),
                );
              },
            ),
          ),
        );

        // At 180ms skeleton appears.
        await tester.pump(const Duration(milliseconds: 180));
        expect(find.text('SKELETON'), findsOneWidget);
        expect(find.text('CONTENT'), findsNothing);

        // Data returns 40ms later (t = 220ms), still inside 320ms minDisplay.
        await tester.pump(const Duration(milliseconds: 40));
        setHostState(() => loading = false);
        await tester.pump();

        expect(find.text('SKELETON'), findsOneWidget);
        expect(find.text('CONTENT'), findsNothing);

        // Still held at t = 460ms (280ms elapsed since skeleton appeared).
        await tester.pump(const Duration(milliseconds: 240));
        expect(find.text('SKELETON'), findsOneWidget);
        expect(find.text('CONTENT'), findsNothing);

        // At t = 500ms (320ms elapsed), transitions to content.
        await tester.pump(const Duration(milliseconds: 40));
        await tester.pump(const Duration(milliseconds: 200));
        expect(find.text('CONTENT'), findsOneWidget);
        expect(find.text('SKELETON'), findsNothing);
      },
    );

    testWidgets(
      'slow load switches to content immediately once minDisplay has elapsed',
      (tester) async {
        var loading = true;
        late StateSetter setHostState;

        await tester.pumpWidget(
          _wrap(
            StatefulBuilder(
              builder: (context, setState) {
                setHostState = setState;
                return McPageScaffold(
                  title: 'Slow',
                  child: AppSkeletonGate(
                    isLoading: loading,
                    skeletonBuilder: (_) => const Text('SKELETON'),
                    childBuilder: (_) => const Text('CONTENT'),
                  ),
                );
              },
            ),
          ),
        );

        // Wait past delay + minDisplay (180 + 320 = 500ms).
        await tester.pump(const Duration(milliseconds: 600));
        expect(find.text('SKELETON'), findsOneWidget);

        // Now data arrives -> switches immediately (no additional hold).
        setHostState(() => loading = false);
        await tester.pump();
        await tester.pump(const Duration(milliseconds: 200));
        expect(find.text('CONTENT'), findsOneWidget);
        expect(find.text('SKELETON'), findsNothing);
      },
    );
  });

  group('AppSliverSkeletonGate anti-flicker timing', () {
    testWidgets('skips skeleton on fast load and holds on borderline load', (
      tester,
    ) async {
      var loading = true;
      late StateSetter setHostState;

      await tester.pumpWidget(
        _wrap(
          StatefulBuilder(
            builder: (context, setState) {
              setHostState = setState;
              return McPageScaffold(
                title: 'Sliver',
                slivers: [
                  AppSliverSkeletonGate(
                    isLoading: loading,
                    skeletonSliverBuilder: (_) =>
                        const PostFeedSkeletonSliver(itemCount: 2),
                    sliverBuilder: (_) =>
                        const SliverToBoxAdapter(child: Text('LOADED_FEED')),
                  ),
                ],
              );
            },
          ),
        ),
      );

      // Before delay: no skeleton yet.
      expect(find.byType(PostCardSkeleton), findsNothing);
      expect(find.text('LOADED_FEED'), findsNothing);

      // After delay (180ms): skeleton appears.
      await tester.pump(const Duration(milliseconds: 180));
      expect(find.byType(PostCardSkeleton), findsWidgets);

      // Finish loading at 230ms -> held until 500ms.
      await tester.pump(const Duration(milliseconds: 50));
      setHostState(() => loading = false);
      await tester.pump();
      expect(find.byType(PostCardSkeleton), findsWidgets);
      expect(find.text('LOADED_FEED'), findsNothing);

      // Complete minDisplayDuration + fade.
      await tester.pump(const Duration(milliseconds: 300));
      await tester.pump(const Duration(milliseconds: 200));
      expect(find.text('LOADED_FEED'), findsOneWidget);
      expect(find.byType(PostCardSkeleton), findsNothing);
    });
  });

  group('Two-stage media and tab bar skeletons', () {
    testWidgets(
      'AppMediaSkeleton and AppAvatarSkeleton stay calm before shimmerDelay',
      (tester) async {
        await tester.pumpWidget(
          _wrap(
            const McPageScaffold(
              title: 'Media',
              child: Column(
                children: [
                  AppMediaSkeleton(width: 120, height: 80),
                  AppAvatarSkeleton(size: 36),
                ],
              ),
            ),
          ),
        );

        // Static surface at t = 0: no shimmer animation yet.
        expect(find.byType(McShimmerLoading), findsNothing);
        expect(find.byType(CupertinoActivityIndicator), findsNothing);

        // After 150ms shimmerDelay: shimmer activates.
        await tester.pump(AppSkeletonTiming.mediaShimmerDelay);
        expect(find.byType(McShimmerLoading), findsNWidgets(2));
      },
    );

    testWidgets(
      'HomeTabBar reveals TabBarLoadingSkeleton only after delay',
      (tester) async {
        await tester.pumpWidget(
          _wrap(
            McPageScaffold(
              title: '首页',
              child: HomeTabBar(
                tabs: const [HomeTab.latest(), HomeTab.hot()],
                selectedKey: const HomeTab.latest().key,
                isLoadingTags: true,
                onSelected: (_) {},
              ),
            ),
          ),
        );

        expect(find.byType(TabBarLoadingSkeleton), findsOneWidget);
        expect(find.byType(McShimmerLoading), findsNothing);
        expect(find.byType(CupertinoActivityIndicator), findsNothing);

        await tester.pump(AppSkeletonTiming.defaultDelay);
        expect(find.byType(McShimmerLoading), findsOneWidget);
      },
    );
  });

  group('Page skeleton presets', () {
    testWidgets('PostFeedSkeletonSliver renders shimmer cards without spinner', (
      tester,
    ) async {
      await tester.pumpWidget(
        _wrap(
          const McPageScaffold(
            title: '首页',
            slivers: [
              PostFeedSkeletonSliver(
                itemCount: 3,
                showSubtitle: true,
                semanticLabel: '正在加载',
              ),
            ],
          ),
        ),
      );

      expect(find.byType(PostCardSkeleton), findsWidgets);
      expect(find.byType(McShimmerLoading), findsWidgets);
      expect(find.byType(McLoading), findsNothing);
      expect(find.byType(CupertinoActivityIndicator), findsNothing);
    });

    testWidgets('PostDetailSkeletonSliver renders hero and comment skeletons', (
      tester,
    ) async {
      await tester.pumpWidget(
        _wrap(
          const McPageScaffold(
            title: '帖子详情',
            slivers: [PostDetailSkeletonSliver(semanticLabel: '正在加载')],
          ),
        ),
      );

      expect(find.byType(CommentListSkeleton), findsOneWidget);
      expect(find.byType(McShimmerLoading), findsWidgets);
      expect(find.byType(McLoading), findsNothing);
    });

    testWidgets(
      'Course, notification, permissions, and profile skeletons render cleanly in light and dark modes',
      (tester) async {
        for (final brightness in [Brightness.light, Brightness.dark]) {
          await tester.pumpWidget(
            _wrap(
              const McPageScaffold(
                title: '评价',
                slivers: [CourseListSkeletonSliver(itemCount: 3)],
              ),
              brightness: brightness,
            ),
          );
          expect(find.byType(CourseSummarySkeleton), findsWidgets);

          await tester.pumpWidget(
            _wrap(
              const McPageScaffold(
                title: '课程详情',
                slivers: [CourseDetailSkeletonSlivers()],
              ),
              brightness: brightness,
            ),
          );
          expect(find.byType(TeacherCommentSkeleton), findsWidgets);

          await tester.pumpWidget(
            _wrap(
              const McPageScaffold(
                title: '通知',
                slivers: [
                  NotificationListSkeletonSliver(
                    twoColumns: true,
                    maxWidth: 1080,
                    itemCount: 4,
                  ),
                ],
              ),
              brightness: brightness,
              size: const Size(1200, 900),
            ),
          );
          expect(find.byType(NotificationTileSkeleton), findsNWidgets(4));

          await tester.pumpWidget(
            _wrap(
              const McPageScaffold(
                title: '权限',
                slivers: [PermissionsSkeletonSliver()],
              ),
              brightness: brightness,
            ),
          );
          expect(find.byType(SectionListSkeleton), findsOneWidget);

          await tester.pumpWidget(
            _wrap(
              const McPageScaffold(
                title: '主页',
                slivers: [PublicProfileSkeletonSliver()],
              ),
              brightness: brightness,
              size: const Size(1200, 900),
            ),
          );
          expect(find.byType(SimplePostCardSkeleton), findsNWidgets(3));
        }
      },
    );

    testWidgets(
      'Inline, settings, school, legal, and media skeletons respect reduced motion',
      (tester) async {
        await tester.pumpWidget(
          _wrap(
            const McPageScaffold(
              title: '杂项',
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  CommentPreviewSkeleton(),
                  PushSettingsSkeleton(),
                  OpenSchoolSkeleton(),
                  DocumentSkeleton(),
                  AppMediaSkeleton(
                    width: 120,
                    height: 80,
                    shimmerDelay: Duration.zero,
                  ),
                  AppAvatarSkeleton(
                    size: 36,
                    shimmerDelay: Duration.zero,
                  ),
                ],
              ),
            ),
            disableAnimations: true,
          ),
        );

        expect(find.byType(McShimmerLoading), findsWidgets);
        expect(find.byType(ShaderMask), findsNothing);
        expect(find.byType(CupertinoActivityIndicator), findsNothing);
      },
    );
  });
}
