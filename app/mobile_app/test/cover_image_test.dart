import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mobile_app/components/app_avatar.dart';
import 'package:mobile_app/components/app_network_image.dart';
import 'package:mobile_app/components/cover_image.dart';

Future<Uint8List> _png(int width, int height) async {
  final recorder = ui.PictureRecorder();
  Canvas(recorder).drawColor(const Color(0xFF00AA00), BlendMode.src);
  final image = await recorder.endRecording().toImage(width, height);
  final data = await image.toByteData(format: ui.ImageByteFormat.png);
  return data!.buffer.asUint8List();
}

void main() {
  for (final (source, decoded) in [
    ((400, 200), (80, 40)),
    ((200, 400), (40, 80)),
    ((30, 20), (30, 20)),
  ]) {
    testWidgets('$source covers 40 x 40 as $decoded', (tester) async {
      await tester.pumpWidget(const SizedBox());
      await tester.runAsync(() async {
        final provider = CoverImage.square(
          MemoryImage(await _png(source.$1, source.$2)),
          20,
          2,
        );
        await precacheImage(provider, tester.element(find.byType(SizedBox)));
        late ui.Image image;
        provider
            .resolve(ImageConfiguration.empty)
            .addListener(ImageStreamListener((info, _) => image = info.image));
        expect((image.width, image.height), decoded);
      });
    });
  }

  testWidgets('a thumbnail keeps the proportions of its image', (tester) async {
    await tester.pumpWidget(
      const Directionality(
        textDirection: TextDirection.ltr,
        child: AppNetworkImage(
          url: 'https://example.com/a.jpg',
          width: 40,
          height: 40,
          loadingPlaceholder: SizedBox(),
          errorPlaceholder: SizedBox(),
        ),
      ),
    );
    expect(tester.widget<Image>(find.byType(Image)).image, isA<CoverImage>());
  });

  testWidgets('the initial of a failed avatar is centred', (tester) async {
    await tester.pumpWidget(
      const Directionality(
        textDirection: TextDirection.ltr,
        child: Center(
          child: AppAvatar(url: '/v2/s/other/File/a', name: 'Bob', size: 88),
        ),
      ),
    );
    await tester.pumpAndSettle();
    expect(tester.getCenter(find.text('B')), const Offset(400, 300));
    expect(tester.getSize(find.text('B')).width, lessThan(88));
  });
}
