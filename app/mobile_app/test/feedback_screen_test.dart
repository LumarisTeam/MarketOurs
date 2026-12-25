import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:feedback_sdk/feedback_sdk.dart';
import 'package:flutter_localizations/flutter_localizations.dart'
    show GlobalWidgetsLocalizations;
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show GlobalMaterialLocalizations;
import 'package:shared_preferences/shared_preferences.dart';

import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/pages/feedback/feedback_screen.dart';

void main() {
  testWidgets('moving the cursor up never hides it under the app bar', (
    tester,
  ) async {
    SharedPreferences.setMockInitialValues({});
    await FeedbackSdk.init(
      const FeedbackConfig(
        baseUrl: 'https://example.invalid',
        appName: 'test',
        sn: 'test',
        centerId: 'test',
        school: 'test',
      ),
    );
    tester.view
      ..physicalSize = const Size(390, 844)
      ..devicePixelRatio = 1
      ..padding = const FakeViewPadding(top: 59)
      ..viewInsets = const FakeViewPadding(bottom: 336);
    addTearDown(tester.view.reset);

    await tester.pumpWidget(
      CupertinoApp(
        locale: const Locale('zh'),
        supportedLocales: const [Locale('zh')],
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalMaterialLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
        ],
        builder: (context, child) => McThemeData.wrap(
          colors: McColors.light,
          locale: const Locale('zh'),
          child: child!,
        ),
        home: const FeedbackScreen(),
      ),
    );
    await tester.pump();

    final field = find.byType(EditableText).first;
    await tester.showKeyboard(field);
    await tester.enterText(field, List.filled(12, 'line').join('\n'));
    await tester.pumpAndSettle();

    final page = tester.state<ScrollableState>(find.byType(Scrollable).first);
    page.position.jumpTo(page.position.maxScrollExtent);
    await tester.pumpAndSettle();

    final editable = tester.state<EditableTextState>(field);
    editable.userUpdateTextEditingValue(
      editable.textEditingValue.copyWith(
        selection: const TextSelection.collapsed(offset: 0),
      ),
      SelectionChangedCause.keyboard,
    );
    await tester.pumpAndSettle();

    final render = editable.renderEditable;
    final cursor = render.localToGlobal(
      render.getLocalRectForCaret(const TextPosition(offset: 0)).topLeft,
    );
    final barBottom = tester.getBottomLeft(find.byType(McAppBar)).dy;
    expect(cursor.dy, greaterThanOrEqualTo(barBottom));
  });
}
