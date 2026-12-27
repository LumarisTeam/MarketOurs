import 'dart:math' as math;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/rendering.dart';
import 'package:luamris_ui/luamris_ui.dart';

import 'app_responsive.dart';

/// Centers [child] in the space that is left above the bottom bar.
///
/// McPageScaffold appends the bar's height after the last sliver, so
/// SliverFillRemaining would center too low and make the page scroll.
class AppCenteredSliver extends StatelessWidget {
  const AppCenteredSliver({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    return SliverLayoutBuilder(
      builder: (context, constraints) => SliverToBoxAdapter(
        child: ConstrainedBox(
          constraints: BoxConstraints(
            minHeight: math.max(
              0,
              constraints.viewportMainAxisExtent -
                  constraints.precedingScrollExtent -
                  MediaQuery.paddingOf(context).bottom,
            ),
          ),
          child: Center(child: child),
        ),
      ),
    );
  }
}

/// Lazily built [McSliverSection] with the page's side margins, centered on
/// wide screens.
class AppSliverSection extends StatelessWidget {
  const AppSliverSection({
    super.key,
    required this.itemCount,
    required this.itemBuilder,
    this.maxWidth = 720,
    this.bottom = McSpacing.xl,
  });

  final int itemCount;
  final NullableIndexedWidgetBuilder itemBuilder;
  final double maxWidth;

  /// Space below the section.
  final double bottom;

  @override
  Widget build(BuildContext context) {
    final margin = AppResponsive.horizontalPadding(
      context,
      tablet: McSpacing.xl,
      desktop: McSpacing.xl,
    );
    return SliverLayoutBuilder(
      builder: (context, constraints) => SliverPadding(
        padding: EdgeInsets.only(
          left: math.max(margin, (constraints.crossAxisExtent - maxWidth) / 2),
          right: math.max(margin, (constraints.crossAxisExtent - maxWidth) / 2),
          bottom: bottom,
        ),
        sliver: McSliverSection(itemCount: itemCount, itemBuilder: itemBuilder),
      ),
    );
  }
}

/// [SliverCrossAxisGroup] that a lazy list can be in. The original drops the
/// scroll correction a list asks for when items above changed their height, so
/// the page would jump while scrolling back up.
class AppSliverCrossAxisGroup extends SliverCrossAxisGroup {
  const AppSliverCrossAxisGroup({super.key, required super.slivers});

  @override
  RenderSliverCrossAxisGroup createRenderObject(BuildContext context) =>
      _RenderAppSliverCrossAxisGroup();
}

class _RenderAppSliverCrossAxisGroup extends RenderSliverCrossAxisGroup {
  @override
  void performLayout() {
    super.performLayout();
    for (var child = firstChild; child != null; child = childAfter(child)) {
      final correction = child.geometry!.scrollOffsetCorrection;
      if (correction != null) {
        geometry = SliverGeometry(scrollOffsetCorrection: correction);
        return;
      }
    }
  }
}
