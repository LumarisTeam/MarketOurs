import 'dart:typed_data';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:luamris_ui/luamris_ui.dart';

void main() {
  testWidgets('image picker grid renders thumbnails and add tile', (
    tester,
  ) async {
    var removed = -1;
    await tester.pumpWidget(
      CupertinoApp(
        home: McThemeData.wrap(
          child: Center(
            child: McImagePickerGrid(
              images: [MemoryImage(Uint8List.fromList(_transparentGif))],
              maxCount: 3,
              onAdd: () {},
              onRemove: (index) => removed = index,
              addLabel: '添加图片',
              addSemanticLabel: '添加图片',
              removeSemanticLabel: '移除图片',
            ),
          ),
        ),
      ),
    );

    expect(tester.takeException(), isNull);
    expect(find.byIcon(CupertinoIcons.plus), findsOneWidget);
    expect(find.byIcon(CupertinoIcons.xmark), findsOneWidget);
    await tester.tap(find.byIcon(CupertinoIcons.xmark));
    expect(removed, 0);
  });
}

const _transparentGif = <int>[
  0x47,
  0x49,
  0x46,
  0x38,
  0x39,
  0x61,
  0x01,
  0x00,
  0x01,
  0x00,
  0x80,
  0x00,
  0x00,
  0x00,
  0x00,
  0x00,
  0xff,
  0xff,
  0xff,
  0x21,
  0xf9,
  0x04,
  0x01,
  0x00,
  0x00,
  0x00,
  0x00,
  0x2c,
  0x00,
  0x00,
  0x00,
  0x00,
  0x01,
  0x00,
  0x01,
  0x00,
  0x00,
  0x02,
  0x02,
  0x44,
  0x01,
  0x00,
  0x3b,
];
