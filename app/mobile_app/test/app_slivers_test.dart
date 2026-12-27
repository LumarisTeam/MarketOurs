import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mobile_app/ui/app_slivers.dart';

void main() {
  testWidgets('a list in a cross axis group does not jump when items above '
      'have grown', (tester) async {
    final controller = ScrollController();
    addTearDown(controller.dispose);
    Widget build(double firstHeight) => Directionality(
      textDirection: TextDirection.ltr,
      child: CustomScrollView(
        controller: controller,
        slivers: [
          AppSliverCrossAxisGroup(
            slivers: [
              SliverList.builder(
                itemCount: 60,
                itemBuilder: (_, i) => SizedBox(
                  height: i < 3 ? firstHeight : 100,
                  child: Text('$i'),
                ),
              ),
              const SliverToBoxAdapter(child: SizedBox(height: 50)),
            ],
          ),
        ],
      ),
    );

    await tester.pumpWidget(build(100));
    controller.jumpTo(2800);
    await tester.pump();
    await tester.pumpWidget(build(400));

    while (controller.offset > 300) {
      final before = {
        for (var i = 0; i < 60; i++)
          if (find.text('$i').evaluate().isNotEmpty)
            i: tester.getTopLeft(find.text('$i')).dy,
      };
      controller.jumpTo(controller.offset - 20);
      await tester.pump();
      expect(controller.position.maxScrollExtent, greaterThan(0));
      for (final MapEntry(:key, :value) in before.entries) {
        if (find.text('$key').evaluate().isEmpty) continue;
        expect(tester.getTopLeft(find.text('$key')).dy, closeTo(value + 20, 1));
      }
    }
  });
}
