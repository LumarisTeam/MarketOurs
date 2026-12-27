import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/components/cover_image.dart';
import 'package:mobile_app/components/post_card.dart';
import 'package:mobile_app/components/post_image_grid.dart';
import 'package:mobile_app/components/thread_feed_item.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/models/post.dart';
import 'package:mobile_app/models/user.dart';
import 'package:mobile_app/pages/post/image_viewer_screen.dart';
import 'package:mobile_app/providers/auth_provider.dart';

void main() {
  Widget wrapApp(Widget child) {
    return ProviderScope(
      overrides: [
        authControllerProvider.overrideWith(_EmptyAuthController.new),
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
        builder: (context, appChild) => McThemeData.wrap(
          colors: McColors.light,
          locale: const Locale('zh'),
          child: appChild!,
        ),
        home: CupertinoPageScaffold(child: child),
      ),
    );
  }

  Widget inSection(Widget row) => SingleChildScrollView(
    child: McSection(margin: const EdgeInsets.all(16), children: [row]),
  );

  testWidgets('renders nothing when image list is empty', (tester) async {
    await tester.pumpWidget(wrapApp(const PostImageGrid(images: [])));

    expect(find.byType(ListView), findsNothing);
    expect(find.byType(Hero), findsNothing);
  });

  for (final count in [1, 3]) {
    testWidgets('$count image(s) are decoded to fill their tile', (
      tester,
    ) async {
      tester.view
        ..physicalSize = const Size(1170, 2532)
        ..devicePixelRatio = 3;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(
        wrapApp(
          Center(
            child: PostImageGrid(
              images: [for (var i = 0; i < count; i++) 'https://e.com/$i.jpg'],
              compact: true,
            ),
          ),
        ),
      );
      final image =
          tester.widget<Image>(find.byType(Image).first).image as CoverImage;
      final height = (count == 1 ? 260 : 220) * 3;
      // A photo is as tall as the tile, a long screenshot as wide as it.
      expect(image.targetSize(4000, 3000).height, height);
      final long = image.targetSize(1080, 8000);
      expect(long.width, greaterThanOrEqualTo((height * 0.65).floor()));
      expect(long.width, lessThan(height));
    });
  }

  testWidgets('renders single image aligned with content indent without list', (
    tester,
  ) async {
    tester.view
      ..physicalSize = const Size(390, 844)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    await tester.pumpWidget(
      wrapApp(
        const PostImageGrid(
          images: ['https://example.com/single.jpg'],
          padding: EdgeInsets.only(left: 64, right: 16),
        ),
      ),
    );
    await tester.pump();

    expect(find.byType(ListView), findsNothing);
    final heroFinder = find.byType(Hero);
    expect(heroFinder, findsOneWidget);
    expect(tester.getTopLeft(heroFinder).dx, closeTo(64, 0.5));
  });

  testWidgets(
    'PostCard carousel scrolls to both edges of its section card',
    (tester) async {
      tester.view
        ..physicalSize = const Size(390, 844)
        ..devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      final images = List<String>.generate(
        11,
        (i) => 'https://example.com/photo_$i.jpg',
      );
      final post = PostDto(
        id: 'post-threads-1',
        title: '测试多图帖子',
        author: UserSimpleDto(id: 'u1', name: 'Alph4rc'),
        images: images,
        createdAt: DateTime(2026, 10, 9),
      );

      await tester.pumpWidget(wrapApp(inSection(PostCard(post: post))));
      await tester.pump();

      final carouselFinder = find.byKey(const ValueKey('post-image-carousel'));
      expect(carouselFinder, findsOneWidget);

      final listView = tester.widget<ListView>(carouselFinder);
      expect(listView.scrollDirection, Axis.horizontal);

      // Carousel itself spans the full width of the card.
      final carouselRect = tester.getRect(carouselFinder);
      expect(carouselRect.left, closeTo(16, 0.5));
      expect(carouselRect.right, closeTo(374, 0.5));

      // First image starts aligned with the text column (64px indent).
      final firstHero = find.byType(Hero).first;
      expect(
        tester.getTopLeft(firstHero).dx,
        closeTo(16 + ThreadFeedItem.defaultContentIndent, 0.5),
      );

      // Dragging horizontally scrolls the image carousel past the 64px gutter
      // without revealing McSwipeAction.
      await tester.drag(carouselFinder, const Offset(-320, 0));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 400));

      final scrollable = tester.state<ScrollableState>(
        find.descendant(of: carouselFinder, matching: find.byType(Scrollable)),
      );
      expect(scrollable.position.pixels, greaterThan(100));

      // All 11 images are accessible (no 9-image +N cutoff).
      expect(find.text('+2'), findsNothing);
    },
  );

  testWidgets('tapping an image in PostCard opens ImageViewerScreen', (
    tester,
  ) async {
    tester.view
      ..physicalSize = const Size(390, 844)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final post = PostDto(
      id: 'post-threads-2',
      title: '点击查看大图',
      author: UserSimpleDto(id: 'u1', name: 'Alph4rc'),
      images: const [
        'https://example.com/a.jpg',
        'https://example.com/b.jpg',
      ],
      createdAt: DateTime(2026, 10, 9),
    );

    await tester.pumpWidget(wrapApp(inSection(PostCard(post: post))));
    await tester.pump();

    await tester.tap(find.byType(Hero).first);
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 400));

    expect(find.byType(ImageViewerScreen), findsOneWidget);
  });

  testWidgets('post rows fit a narrow phone with large text', (tester) async {
    tester.view
      ..physicalSize = const Size(320, 640)
      ..devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

    final post = PostDto(
      id: 'post-large-text',
      title: '大字号',
      content: '正文',
      author: UserSimpleDto(id: 'u1', name: 'Alph4rc'),
      createdAt: DateTime(2026, 10, 9),
      updatedAt: DateTime(2026, 11, 9),
      ipLocation: '新疆维吾尔自治区',
      likes: 12345,
      watch: 1234567,
    );

    await tester.pumpWidget(
      wrapApp(
        SingleChildScrollView(
          child: McSection(
            children: [
              PostCard(post: post),
              SimplePostCard(post: post),
            ],
          ),
        ),
      ),
    );
    await tester.pump();

    expect(tester.takeException(), isNull);
    expect(find.text('新疆维吾尔自治区'), findsOneWidget);
  });
}

class _EmptyAuthController extends AuthController {
  @override
  Future<AuthState> build() async => AuthState.unauthenticated();
}
