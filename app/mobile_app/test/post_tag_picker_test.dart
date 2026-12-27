import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/components/post_tag_selector.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/models/post.dart';

void main() {
  final tags = [
    PostTagDto(id: 't1', name: '二手'),
    PostTagDto(id: 't2', name: '求助'),
  ];

  Future<PostTagDto?> pick(
    WidgetTester tester,
    Future<void> Function() choose,
  ) async {
    PostTagDto? result;
    var done = false;
    await tester.pumpWidget(
      CupertinoApp(
        locale: const Locale('zh'),
        supportedLocales: AppLocalizations.supportedLocales,
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
        ],
        builder: (context, child) =>
            McThemeData.wrap(colors: McColors.light, child: child!),
        home: Builder(
          builder: (context) => CupertinoButton(
            onPressed: () async {
              result = await showPostTagPicker(
                context,
                tags: tags,
                // As from the post, another instance than the one in the list.
                selectedTag: PostTagDto(id: 't1', name: '二手'),
              );
              done = true;
            },
            child: const Text('open'),
          ),
        ),
      ),
    );
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();
    await choose();
    await tester.pumpAndSettle();
    expect(done, isTrue);
    return result;
  }

  testWidgets('tapping outside keeps the tag', (tester) async {
    final tag = await pick(tester, () => tester.tapAt(const Offset(20, 20)));
    expect(tag?.id, 't1');
  });

  testWidgets('cancel keeps the tag', (tester) async {
    final tag = await pick(tester, () => tester.tap(find.text('取消')));
    expect(tag?.id, 't1');
  });

  testWidgets('another tag can be chosen', (tester) async {
    final tag = await pick(tester, () => tester.tap(find.text('求助')));
    expect(tag?.id, 't2');
  });

  testWidgets('no tag clears it', (tester) async {
    late String label;
    final tag = await pick(tester, () async {
      label = AppLocalizations.of(tester.element(find.byType(McActionSheet)))
          .postCreateNoTag;
      await tester.tap(find.text(label));
    });
    expect(tag, isNull);
  });
}
