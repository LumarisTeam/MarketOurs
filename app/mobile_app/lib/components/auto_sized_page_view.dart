import 'dart:math' as math;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter/scheduler.dart';

/// PageView that sizes itself to the natural height of its pages.
///
/// Pages lay out at their natural height, however tall the PageView is, and the
/// PageView takes the height of the tallest one measured — otherwise switching
/// back from a short tab to a tall one would overflow it. The neighbours of the
/// current page are kept laid out, so with two pages the height never jumps.
/// This lets the widget live inside a page-level scroll view.
///
/// The PageView is [_bleed] wider than this widget on each side, and pages keep
/// that distance from its edges, so that it does not cut off card shadows.
class AutoSizedPageView extends StatefulWidget {
  const AutoSizedPageView({
    super.key,
    required this.controller,
    required this.children,
    this.onPageChanged,
  });

  final PageController controller;
  final List<Widget> children;
  final ValueChanged<int>? onPageChanged;

  @override
  State<AutoSizedPageView> createState() => _AutoSizedPageViewState();
}

class _AutoSizedPageViewState extends State<AutoSizedPageView> {
  /// The side margin of pages on a phone, so swiped pages reach the screen edge.
  static const double _bleed = 16;

  final Map<int, double> _pageHeights = <int, double>{};

  double get _height {
    if (_pageHeights.isEmpty) return 0;
    return _pageHeights.values.reduce(math.max);
  }

  @override
  void didUpdateWidget(covariant AutoSizedPageView oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.children.length < oldWidget.children.length) {
      _pageHeights.removeWhere((index, _) => index >= widget.children.length);
    }
  }

  void _setPageHeight(int index, double height) {
    if (!mounted || _pageHeights[index] == height) return;
    setState(() => _pageHeights[index] = height);
  }

  void _handlePageChanged(int index) => widget.onPageChanged?.call(index);

  @override
  Widget build(BuildContext context) {
    return LayoutBuilder(
      builder: (context, constraints) {
        return SizedBox(
          height: _height,
          child: OverflowBox(
            minWidth: constraints.maxWidth + 2 * _bleed,
            maxWidth: constraints.maxWidth + 2 * _bleed,
            child: ClipRect(
              clipper: const _ShadowClipper(),
              child: PageView(
                controller: widget.controller,
                clipBehavior: Clip.none,
                // Lays out the neighbouring pages before they are swiped to.
                allowImplicitScrolling: true,
                onPageChanged: _handlePageChanged,
                children: [
                  for (var i = 0; i < widget.children.length; i++)
                    Padding(
                      padding: const EdgeInsets.symmetric(horizontal: _bleed),
                      child: OverflowBox(
                        alignment: Alignment.topCenter,
                        minHeight: 0,
                        maxHeight: double.infinity,
                        child: _MeasureSize(
                          onChange: (size) => _setPageHeight(i, size.height),
                          child: widget.children[i],
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ),
        );
      },
    );
  }
}

/// Leaves room for a card shadow above and below the pages.
class _ShadowClipper extends CustomClipper<Rect> {
  const _ShadowClipper();

  static const double _shadowExtent = 24;

  @override
  Rect getClip(Size size) => Rect.fromLTRB(
    0,
    -_shadowExtent,
    size.width,
    size.height + _shadowExtent,
  );

  @override
  bool shouldReclip(_ShadowClipper oldClipper) => false;
}

class _MeasureSize extends SingleChildRenderObjectWidget {
  const _MeasureSize({required this.onChange, required super.child});

  final ValueChanged<Size> onChange;

  @override
  RenderObject createRenderObject(BuildContext context) {
    return _RenderMeasureSize(onChange);
  }

  @override
  void updateRenderObject(
    BuildContext context,
    covariant _RenderMeasureSize renderObject,
  ) {
    renderObject.onChange = onChange;
  }
}

class _RenderMeasureSize extends RenderProxyBox {
  _RenderMeasureSize(this.onChange);

  ValueChanged<Size> onChange;
  Size? _lastSize;

  @override
  void performLayout() {
    super.performLayout();
    final size = child?.size;
    if (size == null || size == _lastSize) {
      return;
    }
    _lastSize = size;
    final callback = onChange;
    SchedulerBinding.instance.addPostFrameCallback((_) => callback(size));
  }
}
