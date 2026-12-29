import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:mobile_app/components/post_editor_form.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

void main() {
  testWidgets(
    'composer keeps publish visible on a small screen with keyboard',
    (tester) async {
      tester.view
        ..physicalSize = const Size(320, 568)
        ..devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      addTearDown(tester.view.resetViewInsets);
      final title = TextEditingController();
      final content = TextEditingController();
      addTearDown(title.dispose);
      addTearDown(content.dispose);
      final formKey = GlobalKey<FormState>();
      var submitted = false;

      await tester.pumpWidget(
        CupertinoApp(
          locale: const Locale('zh'),
          localizationsDelegates: const [
            GlobalCupertinoLocalizations.delegate,
            ...AppLocalizations.localizationsDelegates,
          ],
          supportedLocales: AppLocalizations.supportedLocales,
          builder: (context, child) => McThemeData.wrap(child: child!),
          home: CupertinoPageScaffold(
            child: SafeArea(
              child: Form(
                key: formKey,
                child: PostEditorForm(
                  layout: PostEditorLayout.page,
                  titleController: title,
                  contentController: content,
                  selectedTag: null,
                  existingImages: const [],
                  localImages: const [],
                  tagEmptyText: '无标签',
                  submitLabel: '发布',
                  titleValidator: (value) =>
                      value?.trim().isEmpty == true ? '请输入标题' : null,
                  onSubmit: () {
                    submitted = formKey.currentState!.validate();
                  },
                  onPickImages: () {},
                ),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('发布'));
      await tester.pumpAndSettle();
      expect(submitted, isFalse);
      expect(find.text('请输入标题'), findsOneWidget);
      await tester.enterText(find.byType(McField).first, '校园生活');
      tester.view.viewInsets = const FakeViewPadding(bottom: 260);
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(tester.getBottomLeft(find.text('发布')).dy, lessThan(308));
      await tester.tap(find.text('发布'));
      await tester.pump();
      expect(submitted, isTrue);
    },
  );

  testWidgets(
    'caret of a long post stays between the app bar and the keyboard',
    (tester) async {
      tester.view
        ..physicalSize = const Size(390, 844)
        ..devicePixelRatio = 1
        ..padding = const FakeViewPadding(top: 59, bottom: 34)
        ..viewPadding = const FakeViewPadding(top: 59, bottom: 34);
      addTearDown(tester.view.reset);
      final title = TextEditingController();
      final text = List.generate(60, (i) => 'line $i').join('\n');
      final content = TextEditingController(text: text);
      addTearDown(title.dispose);
      addTearDown(content.dispose);

      await tester.pumpWidget(
        CupertinoApp(
          locale: const Locale('zh'),
          localizationsDelegates: const [
            GlobalCupertinoLocalizations.delegate,
            GlobalMaterialLocalizations.delegate,
            ...AppLocalizations.localizationsDelegates,
          ],
          supportedLocales: AppLocalizations.supportedLocales,
          builder: (context, child) => McThemeData.wrap(child: child!),
          home: McPageScaffold.builder(
            title: '发布帖子',
            bodyBuilder: (context, _) => PostEditorForm(
              layout: PostEditorLayout.page,
              titleController: title,
              contentController: content,
              selectedTag: null,
              existingImages: const [],
              localImages: const [],
              tagEmptyText: '无标签',
              submitLabel: '发布',
              onSubmit: () {},
            ),
          ),
        ),
      );
      await tester.showKeyboard(find.byType(EditableText).last);
      tester.view
        ..padding = const FakeViewPadding(top: 59)
        ..viewInsets = const FakeViewPadding(bottom: 336);
      await tester.pumpAndSettle();

      final barBottom = tester.getBottomLeft(find.byType(McAppBar)).dy;
      final buttonTop = tester
          .getTopLeft(find.widgetWithText(McButton, '发布'))
          .dy;
      Future<void> expectCaretVisible(int line) async {
        tester.testTextInput.updateEditingValue(
          TextEditingValue(
            text: text,
            selection: TextSelection.collapsed(
              offset: text.indexOf('line $line'),
            ),
          ),
        );
        await tester.pumpAndSettle();
        final editable = tester
            .state<EditableTextState>(find.byType(EditableText).last)
            .renderEditable;
        final caret = editable.getLocalRectForCaret(content.selection.extent);
        final top = editable.localToGlobal(caret.topLeft).dy;
        expect(top, greaterThanOrEqualTo(barBottom), reason: 'line $line');
        expect(top + caret.height, lessThanOrEqualTo(buttonTop));
      }

      await expectCaretVisible(59);
      for (var line = 58; line >= 0; line -= 2) {
        await expectCaretVisible(line);
      }
    },
  );

  testWidgets(
    'submitting disables fields cleanly without gray fill boxes or clear button',
    (tester) async {
      final title = TextEditingController(text: '我也不知道，测试一下');
      final content = TextEditingController();
      addTearDown(title.dispose);
      addTearDown(content.dispose);

      await tester.pumpWidget(
        CupertinoApp(
          locale: const Locale('zh'),
          localizationsDelegates: const [
            GlobalCupertinoLocalizations.delegate,
            GlobalMaterialLocalizations.delegate,
            ...AppLocalizations.localizationsDelegates,
          ],
          supportedLocales: AppLocalizations.supportedLocales,
          builder: (context, child) => McThemeData.wrap(child: child!),
          home: CupertinoPageScaffold(
            child: SafeArea(
              child: PostEditorForm(
                layout: PostEditorLayout.page,
                isSubmitting: true,
                uploadProgress: 1.0,
                titleController: title,
                contentController: content,
                selectedTag: null,
                existingImages: const [],
                localImages: const [],
                tagEmptyText: '无标签',
                submitLabel: '发布中...',
                onSubmit: null,
              ),
            ),
          ),
        ),
      );

      final textFields = find.byType(CupertinoTextField);
      expect(textFields, findsNWidgets(2));
      for (var i = 0; i < 2; i++) {
        final tfFinder = textFields.at(i);
        final tf = tester.widget<CupertinoTextField>(tfFinder);
        expect(tf.enabled, isFalse);
        expect(tf.clearButtonMode, OverlayVisibilityMode.never);

        final containers = tester.widgetList<Container>(
          find.descendant(of: tfFinder, matching: find.byType(Container)),
        );
        for (final container in containers) {
          expect(container.color, isNull);
          final decoration = container.decoration;
          if (decoration is BoxDecoration) {
            expect(decoration.color, isNull);
          }
        }
      }
    },
  );
}
