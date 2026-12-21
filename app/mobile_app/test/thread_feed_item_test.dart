import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    hide GlobalCupertinoLocalizations;
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/components/thread_feed_item.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

void main() {
  Widget buildApp({required McColors colors, VoidCallback? onAction}) {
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
          child: ThreadFeedItem(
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
          ),
        ),
      ),
    );
  }

  testWidgets('long-press preview clips with rounded corners and hides divider', (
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

    final previewClips = tester
        .widgetList<ClipRSuperellipse>(find.byType(ClipRSuperellipse))
        .where(
          (clip) => clip.borderRadius == BorderRadius.circular(McRadii.panel),
        )
        .toList();
    expect(previewClips, hasLength(1));

    final previewClipFinder = find.byWidget(previewClips.single);
    final previewContainer = tester.widget<Container>(
      find.descendant(of: previewClipFinder, matching: find.byType(Container)),
    );
    final border = (previewContainer.decoration as BoxDecoration?)?.border
        as Border?;
    expect(border?.bottom.color.a, closeTo(0.0, 0.001));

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
          (clip) => clip.borderRadius == BorderRadius.circular(McRadii.panel),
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
}
