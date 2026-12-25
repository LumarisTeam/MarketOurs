import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/components/thread_feed_item.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

void main() {
  Widget buildApp({
    required McColors colors,
    VoidCallback? onAction,
    bool scrollable = false,
  }) {
    final item = ThreadFeedItem(
      leading: const SizedBox(width: 36, height: 36),
      heading: const Text('sujun'),
      actions: [
        McContextMenuAction(
          label: '详情',
          icon: CupertinoIcons.text_bubble,
          onPressed: onAction ?? () {},
        ),
        McContextMenuAction(
          label: '屏蔽',
          icon: CupertinoIcons.person_crop_circle_badge_xmark,
          isDestructive: true,
          onPressed: () {},
        ),
      ],
      swipeActions: const [],
      child: const Text('测试帖子内容'),
    );
    return CupertinoApp(
      locale: const Locale('zh'),
      supportedLocales: const [Locale('zh')],
      localizationsDelegates: const [
        AppLocalizations.delegate,
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
      builder: (context, child) => McThemeData.wrap(
        colors: colors,
        locale: const Locale('zh'),
        child: child!,
      ),
      home: CupertinoPageScaffold(
        child: SafeArea(
          child: scrollable ? SingleChildScrollView(child: item) : item,
        ),
      ),
    );
  }

  testWidgets('long-press preview clips with rounded corners', (
    tester,
  ) async {
    await tester.pumpWidget(buildApp(colors: McColors.light));
    await tester.pumpAndSettle();

    expect(find.byType(ClipRSuperellipse), findsNothing);

    final press = await tester.startGesture(
      tester.getCenter(find.text('测试帖子内容')),
    );
    await tester.pump(const Duration(milliseconds: 200));
    await tester.pump(const Duration(seconds: 1));
    await press.up();
    await tester.pumpAndSettle();

    expect(find.byType(CupertinoContextMenuAction), findsNWidgets(2));

    expect(
      find.byWidgetPredicate(
        (widget) =>
            widget is ClipRSuperellipse &&
            widget.borderRadius == BorderRadius.circular(McRadii.card),
      ),
      findsOneWidget,
    );

    Navigator.of(
      tester.element(find.byType(CupertinoContextMenuAction).first),
      rootNavigator: true,
    ).pop();
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
  });

  testWidgets('dark mode long-press preview uses elevated card surface', (
    tester,
  ) async {
    await tester.pumpWidget(buildApp(colors: McColors.dark));
    await tester.pumpAndSettle();

    final press = await tester.startGesture(
      tester.getCenter(find.text('测试帖子内容')),
    );
    await tester.pump(const Duration(milliseconds: 200));
    await tester.pump(const Duration(seconds: 1));
    await press.up();
    await tester.pumpAndSettle();

    final previewClip = tester
        .widgetList<ClipRSuperellipse>(find.byType(ClipRSuperellipse))
        .singleWhere(
          (clip) => clip.borderRadius == BorderRadius.circular(McRadii.card),
        );
    final previewSurface = tester.widget<ColoredBox>(
      find
          .descendant(
            of: find.byWidget(previewClip),
            matching: find.byType(ColoredBox),
          )
          .first,
    );
    expect(previewSurface.color, McColors.dark.card);

    Navigator.of(
      tester.element(find.byType(CupertinoContextMenuAction).first),
      rootNavigator: true,
    ).pop();
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
  });

  testWidgets('Liquid Glass long press lifts a rounded card and slides to select', (
    tester,
  ) async {
    McGlassTheme.debugLiquidSupportedOverride = true;
    addTearDown(() => McGlassTheme.debugLiquidSupportedOverride = null);
    var ran = 0;
    await tester.pumpWidget(
      buildApp(
        colors: McColors.dark,
        onAction: () => ran++,
        // Natural height, as in a feed: the menu needs space next to the row.
        scrollable: true,
      ),
    );
    await tester.pumpAndSettle();
    expect(find.byType(ClipRSuperellipse), findsNothing);

    final press = await tester.startGesture(
      tester.getCenter(find.text('测试帖子内容')),
    );
    await tester.pump(const Duration(milliseconds: 600));
    await tester.pumpAndSettle();

    final lifted = find.byWidgetPredicate(
      (widget) =>
          widget is ClipRSuperellipse &&
          widget.borderRadius == BorderRadius.circular(McRadii.liquidCard),
    );
    expect(
      find.descendant(of: lifted, matching: find.text('测试帖子内容')),
      findsOneWidget,
    );
    final surface = tester.widget<ColoredBox>(
      find.descendant(of: lifted, matching: find.byType(ColoredBox)).first,
    );
    expect(surface.color, McColors.dark.card);

    await press.moveTo(tester.getCenter(find.text('详情')));
    await tester.pump();
    await press.up();
    await tester.pumpAndSettle();

    expect(ran, 1);
    expect(find.text('详情'), findsNothing);
    expect(tester.takeException(), isNull);
  });
}
