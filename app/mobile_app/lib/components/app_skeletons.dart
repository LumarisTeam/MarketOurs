import 'dart:async';
import 'dart:math' as math;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../ui/app_slivers.dart';

/// Shared timing defaults that prevent skeleton flicker on fast loads while
/// keeping slower loads calm and smooth.
abstract final class AppSkeletonTiming {
  /// Wait before showing a page/section skeleton so fast loads (<180ms) appear
  /// directly without flashing gray placeholders.
  static const Duration defaultDelay = Duration(milliseconds: 180);

  /// Wait before activating the shimmer sweep on image/avatar placeholders.
  /// Before this threshold, a calm static surface reserves the frame.
  static const Duration mediaShimmerDelay = Duration(milliseconds: 150);

  /// Once a skeleton becomes visible, keep it on screen for at least this long
  /// so responses arriving right after [defaultDelay] do not cause a flash.
  static const Duration defaultMinDisplay = Duration(milliseconds: 320);

  /// Fade duration for skeleton entrance and skeleton-to-content transitions.
  static const Duration defaultFadeDuration = Duration(milliseconds: 180);
}

enum _SkeletonPhase { pending, skeleton, content }

/// Mixin implementing the delay + minimum-display state machine shared by
/// [AppSkeletonGate] and [AppSliverSkeletonGate].
mixin _SkeletonGateMixin<T extends StatefulWidget> on State<T> {
  bool get gateIsLoading;
  Duration get gateDelay;
  Duration get gateMinDisplayDuration;

  late _SkeletonPhase _phase;
  Timer? _delayTimer;
  Timer? _minDisplayTimer;
  bool _minDisplayElapsed = true;
  bool _shouldAnimateNextBuild = false;

  void onPhaseTransition(_SkeletonPhase from, _SkeletonPhase to) {}

  void initGate() {
    if (!gateIsLoading) {
      _phase = _SkeletonPhase.content;
      return;
    }
    if (gateDelay == Duration.zero) {
      _enterSkeleton(fromInit: true);
    } else {
      _phase = _SkeletonPhase.pending;
      _startDelayTimer();
    }
  }

  void updateGate(bool wasLoading) {
    if (wasLoading == gateIsLoading) return;

    if (gateIsLoading) {
      if (_phase == _SkeletonPhase.content) {
        _cancelTimers();
        if (gateDelay == Duration.zero) {
          _transitionTo(_SkeletonPhase.skeleton);
          _startMinDisplayTimer();
        } else {
          _transitionTo(_SkeletonPhase.pending);
          _startDelayTimer();
        }
      }
      // If already in `pending` or `skeleton`, stay there cleanly.
    } else {
      switch (_phase) {
        case _SkeletonPhase.pending:
          _cancelTimers();
          _shouldAnimateNextBuild = false;
          _transitionTo(_SkeletonPhase.content);
        case _SkeletonPhase.skeleton:
          if (_minDisplayElapsed) {
            _cancelTimers();
            _shouldAnimateNextBuild = true;
            _transitionTo(_SkeletonPhase.content);
          }
        // Otherwise wait for `_minDisplayTimer` to complete.
        case _SkeletonPhase.content:
          break;
      }
    }
  }

  void _enterSkeleton({required bool fromInit}) {
    _phase = _SkeletonPhase.skeleton;
    _shouldAnimateNextBuild = !fromInit;
    _startMinDisplayTimer();
  }

  void _startDelayTimer() {
    _delayTimer?.cancel();
    _delayTimer = Timer(gateDelay, () {
      if (!mounted || !gateIsLoading || _phase != _SkeletonPhase.pending) {
        return;
      }
      setState(() {
        _shouldAnimateNextBuild = true;
        _transitionTo(_SkeletonPhase.skeleton);
        _startMinDisplayTimer();
      });
    });
  }

  void _startMinDisplayTimer() {
    _minDisplayTimer?.cancel();
    if (gateMinDisplayDuration == Duration.zero) {
      _minDisplayElapsed = true;
      return;
    }
    _minDisplayElapsed = false;
    _minDisplayTimer = Timer(gateMinDisplayDuration, () {
      if (!mounted) return;
      _minDisplayElapsed = true;
      if (!gateIsLoading && _phase == _SkeletonPhase.skeleton) {
        setState(() {
          _shouldAnimateNextBuild = true;
          _transitionTo(_SkeletonPhase.content);
        });
      }
    });
  }

  void _transitionTo(_SkeletonPhase next) {
    final prev = _phase;
    _phase = next;
    if (prev != next) {
      onPhaseTransition(prev, next);
    }
  }

  void _cancelTimers() {
    _delayTimer?.cancel();
    _delayTimer = null;
    _minDisplayTimer?.cancel();
    _minDisplayTimer = null;
  }

  void disposeGate() {
    _cancelTimers();
  }
}

/// Box-level anti-flicker skeleton controller.
///
/// - Loads finishing within [delay] skip the skeleton entirely.
/// - Once shown, the skeleton stays visible for at least [minDisplayDuration].
/// - Both skeleton entrance and skeleton-to-content swap crossfade smoothly
///   (or swap instantaneously when reduced motion is enabled).
class AppSkeletonGate extends StatefulWidget {
  const AppSkeletonGate({
    super.key,
    required this.isLoading,
    required this.skeletonBuilder,
    required this.childBuilder,
    this.delay = AppSkeletonTiming.defaultDelay,
    this.minDisplayDuration = AppSkeletonTiming.defaultMinDisplay,
    this.fadeDuration = AppSkeletonTiming.defaultFadeDuration,
    this.pendingPlaceholder,
  });

  final bool isLoading;
  final WidgetBuilder skeletonBuilder;
  final WidgetBuilder childBuilder;
  final Duration delay;
  final Duration minDisplayDuration;
  final Duration fadeDuration;
  final Widget? pendingPlaceholder;

  @override
  State<AppSkeletonGate> createState() => _AppSkeletonGateState();
}

class _AppSkeletonGateState extends State<AppSkeletonGate>
    with _SkeletonGateMixin<AppSkeletonGate> {
  @override
  bool get gateIsLoading => widget.isLoading;

  @override
  Duration get gateDelay => widget.delay;

  @override
  Duration get gateMinDisplayDuration => widget.minDisplayDuration;

  @override
  void initState() {
    super.initState();
    initGate();
  }

  @override
  void didUpdateWidget(covariant AppSkeletonGate oldWidget) {
    super.didUpdateWidget(oldWidget);
    updateGate(oldWidget.isLoading);
  }

  @override
  void dispose() {
    disposeGate();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final reduced = McMotion.reduceMotionOf(context);
    final duration = reduced || !_shouldAnimateNextBuild
        ? Duration.zero
        : widget.fadeDuration;

    final Widget activeChild = switch (_phase) {
      _SkeletonPhase.pending => KeyedSubtree(
        key: const ValueKey('skeleton-gate-pending'),
        child: widget.pendingPlaceholder ?? const SizedBox.shrink(),
      ),
      _SkeletonPhase.skeleton => KeyedSubtree(
        key: const ValueKey('skeleton-gate-skeleton'),
        child: widget.skeletonBuilder(context),
      ),
      _SkeletonPhase.content => KeyedSubtree(
        key: const ValueKey('skeleton-gate-content'),
        child: widget.childBuilder(context),
      ),
    };

    return AnimatedSwitcher(
      duration: duration,
      switchInCurve: Curves.easeOutCubic,
      switchOutCurve: Curves.easeInCubic,
      layoutBuilder: (currentChild, previousChildren) => Stack(
        alignment: Alignment.topCenter,
        children: [
          ...previousChildren,
          ?currentChild,
        ],
      ),
      child: activeChild,
    );
  }
}

/// Sliver counterpart of [AppSkeletonGate] for [CustomScrollView] /
/// [McPageScaffold.slivers].
class AppSliverSkeletonGate extends StatefulWidget {
  const AppSliverSkeletonGate({
    super.key,
    required this.isLoading,
    required this.skeletonSliverBuilder,
    required this.sliverBuilder,
    this.delay = AppSkeletonTiming.defaultDelay,
    this.minDisplayDuration = AppSkeletonTiming.defaultMinDisplay,
    this.fadeDuration = AppSkeletonTiming.defaultFadeDuration,
  });

  final bool isLoading;
  final WidgetBuilder skeletonSliverBuilder;
  final WidgetBuilder sliverBuilder;
  final Duration delay;
  final Duration minDisplayDuration;
  final Duration fadeDuration;

  @override
  State<AppSliverSkeletonGate> createState() => _AppSliverSkeletonGateState();
}

class _AppSliverSkeletonGateState extends State<AppSliverSkeletonGate>
    with
        SingleTickerProviderStateMixin,
        _SkeletonGateMixin<AppSliverSkeletonGate> {
  late final AnimationController _fadeController;
  late final CurvedAnimation _fadeAnimation;

  @override
  bool get gateIsLoading => widget.isLoading;

  @override
  Duration get gateDelay => widget.delay;

  @override
  Duration get gateMinDisplayDuration => widget.minDisplayDuration;

  @override
  void initState() {
    super.initState();
    _fadeController = AnimationController(
      vsync: this,
      duration: widget.fadeDuration,
      value: 1,
    );
    _fadeAnimation = CurvedAnimation(
      parent: _fadeController,
      curve: Curves.easeOutCubic,
    );
    initGate();
  }

  @override
  void onPhaseTransition(_SkeletonPhase from, _SkeletonPhase to) {
    final animate =
        _shouldAnimateNextBuild &&
        mounted &&
        !McMotion.reduceMotionOf(context) &&
        widget.fadeDuration > Duration.zero;
    if (to == _SkeletonPhase.skeleton || to == _SkeletonPhase.content) {
      if (animate) {
        _fadeController.forward(from: 0);
      } else {
        _fadeController.value = 1;
      }
    }
  }

  @override
  void didUpdateWidget(covariant AppSliverSkeletonGate oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.fadeDuration != widget.fadeDuration) {
      _fadeController.duration = widget.fadeDuration;
    }
    updateGate(oldWidget.isLoading);
  }

  @override
  void dispose() {
    disposeGate();
    _fadeAnimation.dispose();
    _fadeController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return switch (_phase) {
      _SkeletonPhase.pending => const SliverToBoxAdapter(
        child: SizedBox.shrink(),
      ),
      _SkeletonPhase.skeleton => SliverFadeTransition(
        opacity: _fadeAnimation,
        sliver: widget.skeletonSliverBuilder(context),
      ),
      _SkeletonPhase.content => SliverFadeTransition(
        opacity: _fadeAnimation,
        sliver: widget.sliverBuilder(context),
      ),
    };
  }
}

/// Delays mounting and fading in a standalone skeleton widget (e.g. tab bar
/// loading pills, load-more items, or overlays) so brief loads stay quiet.
class AppDelayedReveal extends StatefulWidget {
  const AppDelayedReveal({
    super.key,
    required this.child,
    this.delay = AppSkeletonTiming.defaultDelay,
    this.fadeDuration = AppSkeletonTiming.defaultFadeDuration,
    this.placeholder,
  });

  final Widget child;
  final Duration delay;
  final Duration fadeDuration;
  final Widget? placeholder;

  @override
  State<AppDelayedReveal> createState() => _AppDelayedRevealState();
}

class _AppDelayedRevealState extends State<AppDelayedReveal> {
  Timer? _timer;
  late bool _visible;

  @override
  void initState() {
    super.initState();
    _visible = widget.delay == Duration.zero;
    if (!_visible) {
      _timer = Timer(widget.delay, () {
        if (mounted) setState(() => _visible = true);
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final reduced = McMotion.reduceMotionOf(context);
    return AnimatedSwitcher(
      duration: reduced ? Duration.zero : widget.fadeDuration,
      switchInCurve: Curves.easeOutCubic,
      child: _visible
          ? KeyedSubtree(key: const ValueKey('reveal-shown'), child: widget.child)
          : KeyedSubtree(
              key: const ValueKey('reveal-pending'),
              child: widget.placeholder ?? const SizedBox.shrink(),
            ),
    );
  }
}

/// Sliver variant of [AppDelayedReveal] for pagination / load-more skeletons.
class AppSliverDelayedReveal extends StatefulWidget {
  const AppSliverDelayedReveal({
    super.key,
    required this.sliverBuilder,
    this.delay = AppSkeletonTiming.defaultDelay,
    this.fadeDuration = AppSkeletonTiming.defaultFadeDuration,
  });

  final WidgetBuilder sliverBuilder;
  final Duration delay;
  final Duration fadeDuration;

  @override
  State<AppSliverDelayedReveal> createState() => _AppSliverDelayedRevealState();
}

class _AppSliverDelayedRevealState extends State<AppSliverDelayedReveal>
    with SingleTickerProviderStateMixin {
  Timer? _timer;
  late bool _visible;
  late final AnimationController _fadeController;
  late final CurvedAnimation _fadeAnimation;

  @override
  void initState() {
    super.initState();
    _visible = widget.delay == Duration.zero;
    _fadeController = AnimationController(
      vsync: this,
      duration: widget.fadeDuration,
      value: _visible ? 1 : 0,
    );
    _fadeAnimation = CurvedAnimation(
      parent: _fadeController,
      curve: Curves.easeOutCubic,
    );
    if (!_visible) {
      _timer = Timer(widget.delay, () {
        if (!mounted) return;
        setState(() => _visible = true);
        if (McMotion.reduceMotionOf(context) ||
            widget.fadeDuration == Duration.zero) {
          _fadeController.value = 1;
        } else {
          _fadeController.forward(from: 0);
        }
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    _fadeAnimation.dispose();
    _fadeController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    if (!_visible) {
      return const SliverToBoxAdapter(child: SizedBox.shrink());
    }
    return SliverFadeTransition(
      opacity: _fadeAnimation,
      sliver: widget.sliverBuilder(context),
    );
  }
}

/// Wraps skeleton placeholder shapes in [McShimmerLoading].
///
/// Keep opaque card/section backgrounds and hairline borders *outside* this
/// widget so the shimmer [ShaderMask] only sweeps across the skeleton shapes.
class AppShimmer extends StatelessWidget {
  const AppShimmer({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: McShimmerLoading(
        isLoading: true,
        skeleton: child,
        child: const SizedBox.shrink(),
      ),
    );
  }
}

/// Two-stage rectangular placeholder for remote images and media containers:
/// shows a calm static base immediately so cached/fast images never flash, then
/// activates the shimmer sweep after [shimmerDelay] for slower network loads.
class AppMediaSkeleton extends StatefulWidget {
  const AppMediaSkeleton({
    super.key,
    this.width,
    this.height,
    this.borderRadius,
    this.shimmerDelay = AppSkeletonTiming.mediaShimmerDelay,
  });

  final double? width;
  final double? height;
  final BorderRadius? borderRadius;
  final Duration shimmerDelay;

  @override
  State<AppMediaSkeleton> createState() => _AppMediaSkeletonState();
}

class _AppMediaSkeletonState extends State<AppMediaSkeleton> {
  Timer? _timer;
  late bool _shimmerActive;

  @override
  void initState() {
    super.initState();
    _shimmerActive = widget.shimmerDelay == Duration.zero;
    if (!_shimmerActive) {
      _timer = Timer(widget.shimmerDelay, () {
        if (mounted) setState(() => _shimmerActive = true);
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final radius = widget.borderRadius ?? BorderRadius.zero;
    if (!_shimmerActive) {
      return ExcludeSemantics(
        child: Container(
          width: widget.width,
          height: widget.height,
          decoration: BoxDecoration(
            color: context.mc.secondary,
            borderRadius: radius,
          ),
        ),
      );
    }
    return AppShimmer(
      child: McSkeletonBox(
        width: widget.width,
        height: widget.height,
        borderRadius: radius,
      ),
    );
  }
}

/// Two-stage placeholder for circular or rounded avatars:
/// calm static base first, shimmer sweep after [shimmerDelay].
class AppAvatarSkeleton extends StatefulWidget {
  const AppAvatarSkeleton({
    super.key,
    required this.size,
    this.isCircle = true,
    this.borderRadius,
    this.shimmerDelay = AppSkeletonTiming.mediaShimmerDelay,
  });

  final double size;
  final bool isCircle;
  final BorderRadius? borderRadius;
  final Duration shimmerDelay;

  @override
  State<AppAvatarSkeleton> createState() => _AppAvatarSkeletonState();
}

class _AppAvatarSkeletonState extends State<AppAvatarSkeleton> {
  Timer? _timer;
  late bool _shimmerActive;

  @override
  void initState() {
    super.initState();
    _shimmerActive = widget.shimmerDelay == Duration.zero;
    if (!_shimmerActive) {
      _timer = Timer(widget.shimmerDelay, () {
        if (mounted) setState(() => _shimmerActive = true);
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final radius = widget.borderRadius ?? BorderRadius.circular(McRadii.md);
    if (!_shimmerActive) {
      return ExcludeSemantics(
        child: Container(
          width: widget.size,
          height: widget.size,
          decoration: BoxDecoration(
            color: context.mc.secondary,
            shape: widget.isCircle ? BoxShape.circle : BoxShape.rectangle,
            borderRadius: widget.isCircle ? null : radius,
          ),
        ),
      );
    }
    return AppShimmer(
      child: widget.isCircle
          ? McSkeletonCircle(size: widget.size)
          : McSkeletonBox(
              width: widget.size,
              height: widget.size,
              borderRadius: radius,
            ),
    );
  }
}

Widget _hairlineDivider(BuildContext context) => Container(
  height: 0.5,
  color: context.mc.border.withValues(alpha: 0.45),
);

/// Skeleton for a single Threads-style feed row (`PostCard`).
class PostCardSkeleton extends StatelessWidget {
  const PostCardSkeleton({
    super.key,
    this.showSubtitle = false,
    this.showMedia = false,
    this.titleWidthFactor = 0.72,
    this.excerptLastLineFactor = 0.64,
  });

  final bool showSubtitle;
  final bool showMedia;
  final double titleWidthFactor;
  final double excerptLastLineFactor;

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      position: DecorationPosition.foreground,
      decoration: BoxDecoration(
        border: Border(
          bottom: BorderSide(
            color: context.mc.border.withValues(alpha: 0.45),
            width: 0.5,
          ),
        ),
      ),
      child: ColoredBox(
        color: context.mc.groupedBackground,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 14, 16, 12),
          child: AppShimmer(
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Padding(
                  padding: EdgeInsets.only(top: 2),
                  child: McSkeletonCircle(size: 36),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const McSkeletonLine(width: 96, height: 14),
                      const SizedBox(height: 6),
                      const McSkeletonLine(width: 132, height: 11),
                      if (showSubtitle) ...[
                        const SizedBox(height: 6),
                        const McSkeletonLine(width: 88, height: 11),
                      ],
                      const SizedBox(height: 10),
                      FractionallySizedBox(
                        alignment: Alignment.centerLeft,
                        widthFactor: titleWidthFactor,
                        child: const McSkeletonLine(height: 16),
                      ),
                      const SizedBox(height: 8),
                      const McSkeletonLine(
                        width: double.infinity,
                        height: 13,
                      ),
                      const SizedBox(height: 6),
                      FractionallySizedBox(
                        alignment: Alignment.centerLeft,
                        widthFactor: excerptLastLineFactor,
                        child: const McSkeletonLine(height: 13),
                      ),
                      if (showMedia) ...[
                        const SizedBox(height: 10),
                        McSkeletonBox(
                          width: double.infinity,
                          height: 156,
                          borderRadius: BorderRadius.circular(McRadii.md),
                        ),
                      ],
                      const SizedBox(height: 12),
                      const Row(
                        children: [
                          McSkeletonLine(width: 36, height: 12),
                          SizedBox(width: McSpacing.md),
                          McSkeletonLine(width: 36, height: 12),
                          SizedBox(width: McSpacing.md),
                          McSkeletonLine(width: 36, height: 12),
                          SizedBox(width: McSpacing.md),
                          McSkeletonLine(width: 20, height: 12),
                        ],
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Centered single-column skeleton list matching [PostFeedList] / [HotPostList].
class PostFeedSkeletonSliver extends StatelessWidget {
  const PostFeedSkeletonSliver({
    super.key,
    this.itemCount = 5,
    this.showSubtitle = false,
    this.maxWidth = 720,
    this.semanticLabel,
  });

  final int itemCount;
  final bool showSubtitle;
  final double maxWidth;
  final String? semanticLabel;

  static const _titleFactors = [0.76, 0.62, 0.84, 0.68, 0.78];
  static const _excerptFactors = [0.68, 0.54, 0.74, 0.60, 0.50];

  @override
  Widget build(BuildContext context) {
    final sliver = SliverLayoutBuilder(
      builder: (context, constraints) {
        final side = math.max(0.0, (constraints.crossAxisExtent - maxWidth) / 2);
        return SliverPadding(
          padding: EdgeInsets.symmetric(horizontal: side),
          sliver: SliverList.builder(
            itemCount: itemCount,
            itemBuilder: (context, index) => PostCardSkeleton(
              showSubtitle: showSubtitle,
              showMedia: index == 1,
              titleWidthFactor: _titleFactors[index % _titleFactors.length],
              excerptLastLineFactor:
                  _excerptFactors[index % _excerptFactors.length],
            ),
          ),
        );
      },
    );

    if (semanticLabel == null) return sliver;
    return SliverSemantics(label: semanticLabel, sliver: sliver);
  }
}

/// Compact skeleton row for `SimplePostCard` inside an [McSection].
class SimplePostCardSkeleton extends StatelessWidget {
  const SimplePostCardSkeleton({
    super.key,
    this.titleWidthFactor = 0.72,
    this.excerptWidthFactor = 0.88,
  });

  final double titleWidthFactor;
  final double excerptWidthFactor;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(McSpacing.md, 14, McSpacing.md, 12),
      child: AppShimmer(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            FractionallySizedBox(
              alignment: Alignment.centerLeft,
              widthFactor: titleWidthFactor,
              child: const McSkeletonLine(height: 16),
            ),
            const SizedBox(height: 8),
            FractionallySizedBox(
              alignment: Alignment.centerLeft,
              widthFactor: excerptWidthFactor,
              child: const McSkeletonLine(height: 13),
            ),
            const SizedBox(height: 6),
            const FractionallySizedBox(
              alignment: Alignment.centerLeft,
              widthFactor: 0.56,
              child: McSkeletonLine(height: 13),
            ),
            const SizedBox(height: 12),
            const Row(
              children: [
                McSkeletonLine(width: 36, height: 12),
                SizedBox(width: McSpacing.lg),
                McSkeletonLine(width: 36, height: 12),
                SizedBox(width: McSpacing.lg),
                McSkeletonLine(width: 72, height: 12),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

/// Skeleton placeholders for loading tag tabs in [HomeTabBar].
class TabBarLoadingSkeleton extends StatelessWidget {
  const TabBarLoadingSkeleton({
    super.key,
    this.delay = AppSkeletonTiming.defaultDelay,
  });

  final Duration delay;

  @override
  Widget build(BuildContext context) {
    return AppDelayedReveal(
      delay: delay,
      child: const Padding(
        padding: EdgeInsets.symmetric(horizontal: 10),
        child: Center(
          child: AppShimmer(
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                McSkeletonLine(width: 44, height: 14),
                SizedBox(width: 14),
                McSkeletonLine(width: 52, height: 14),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Skeleton matching [PostDetailCommentThread] rows.
class CommentListSkeleton extends StatelessWidget {
  const CommentListSkeleton({
    super.key,
    this.itemCount = 3,
    this.showNestedReply = true,
  });

  final int itemCount;
  final bool showNestedReply;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        for (var i = 0; i < itemCount; i++) ...[
          if (i > 0) _hairlineDivider(context),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
            child: AppShimmer(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const McSkeletonCircle(size: 32),
                      const SizedBox(width: McSpacing.sm),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            const McSkeletonLine(width: 92, height: 13),
                            const SizedBox(height: 5),
                            const McSkeletonLine(width: 68, height: 10),
                            const SizedBox(height: 8),
                            const McSkeletonLine(
                              width: double.infinity,
                              height: 13,
                            ),
                            const SizedBox(height: 6),
                            FractionallySizedBox(
                              alignment: Alignment.centerLeft,
                              widthFactor: i.isEven ? 0.68 : 0.82,
                              child: const McSkeletonLine(height: 13),
                            ),
                            const SizedBox(height: 10),
                            const Row(
                              children: [
                                McSkeletonLine(width: 34, height: 11),
                                SizedBox(width: McSpacing.md),
                                McSkeletonLine(width: 34, height: 11),
                              ],
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                  if (showNestedReply && i == 1)
                    const Padding(
                      padding: EdgeInsets.only(
                        left: 32 + McSpacing.sm,
                        top: McSpacing.md,
                      ),
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          McSkeletonCircle(size: 24),
                          SizedBox(width: McSpacing.xs),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                McSkeletonLine(width: 80, height: 12),
                                SizedBox(height: 6),
                                FractionallySizedBox(
                                  alignment: Alignment.centerLeft,
                                  widthFactor: 0.78,
                                  child: McSkeletonLine(height: 12),
                                ),
                              ],
                            ),
                          ),
                        ],
                      ),
                    ),
                ],
              ),
            ),
          ),
        ],
      ],
    );
  }
}

/// Compact comment skeleton inside [PostContextMenu]'s preview card.
class CommentPreviewSkeleton extends StatelessWidget {
  const CommentPreviewSkeleton({super.key, this.itemCount = 2});

  final int itemCount;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: AppShimmer(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            for (var i = 0; i < itemCount; i++) ...[
              if (i > 0) const SizedBox(height: 10),
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const McSkeletonCircle(size: 20),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        McSkeletonLine(width: i == 0 ? 72 : 88, height: 11),
                        const SizedBox(height: 6),
                        FractionallySizedBox(
                          alignment: Alignment.centerLeft,
                          widthFactor: i == 0 ? 0.92 : 0.68,
                          child: const McSkeletonLine(height: 12),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ],
          ],
        ),
      ),
    );
  }
}

/// Full-page skeleton for [PostDetailScreen] matching [PostDetailHero] + comments.
class PostDetailSkeletonSliver extends StatelessWidget {
  const PostDetailSkeletonSliver({
    super.key,
    this.maxWidth = 720,
    this.semanticLabel,
  });

  final double maxWidth;
  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    final sliver = SliverLayoutBuilder(
      builder: (context, constraints) {
        final side = math.max(0.0, (constraints.crossAxisExtent - maxWidth) / 2);
        return SliverPadding(
          padding: EdgeInsets.symmetric(horizontal: side),
          sliver: SliverToBoxAdapter(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Padding(
                  padding: const EdgeInsets.all(16),
                  child: AppShimmer(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            const McSkeletonCircle(size: 40),
                            const SizedBox(width: McSpacing.sm),
                            const Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  McSkeletonLine(width: 112, height: 15),
                                  SizedBox(height: 6),
                                  McSkeletonLine(width: 156, height: 11),
                                ],
                              ),
                            ),
                            const SizedBox(width: McSpacing.xs),
                            McSkeletonBox(
                              width: 64,
                              height: 30,
                              borderRadius: BorderRadius.circular(15),
                            ),
                          ],
                        ),
                        const SizedBox(height: McSpacing.md),
                        const FractionallySizedBox(
                          alignment: Alignment.centerLeft,
                          widthFactor: 0.88,
                          child: McSkeletonLine(height: 20),
                        ),
                        const SizedBox(height: 8),
                        const FractionallySizedBox(
                          alignment: Alignment.centerLeft,
                          widthFactor: 0.52,
                          child: McSkeletonLine(height: 20),
                        ),
                        const SizedBox(height: McSpacing.sm),
                        McSkeletonBox(
                          width: 72,
                          height: 22,
                          borderRadius: BorderRadius.circular(11),
                        ),
                        const SizedBox(height: McSpacing.md),
                        const McSkeletonLine(
                          width: double.infinity,
                          height: 14,
                        ),
                        const SizedBox(height: 8),
                        const FractionallySizedBox(
                          alignment: Alignment.centerLeft,
                          widthFactor: 0.94,
                          child: McSkeletonLine(height: 14),
                        ),
                        const SizedBox(height: 8),
                        const FractionallySizedBox(
                          alignment: Alignment.centerLeft,
                          widthFactor: 0.86,
                          child: McSkeletonLine(height: 14),
                        ),
                        const SizedBox(height: 8),
                        const FractionallySizedBox(
                          alignment: Alignment.centerLeft,
                          widthFactor: 0.60,
                          child: McSkeletonLine(height: 14),
                        ),
                        const SizedBox(height: McSpacing.md),
                        McSkeletonBox(
                          width: double.infinity,
                          height: 188,
                          borderRadius: BorderRadius.circular(McRadii.md),
                        ),
                        const SizedBox(height: McSpacing.md),
                        const Row(
                          children: [
                            McSkeletonLine(width: 56, height: 16),
                            SizedBox(width: McSpacing.lg),
                            McSkeletonLine(width: 56, height: 16),
                            SizedBox(width: McSpacing.lg),
                            McSkeletonLine(width: 56, height: 16),
                          ],
                        ),
                      ],
                    ),
                  ),
                ),
                _hairlineDivider(context),
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 14, 16, 12),
                  child: AppShimmer(
                    child: Row(
                      children: [
                        const McSkeletonLine(width: 84, height: 16),
                        const Spacer(),
                        McSkeletonBox(
                          width: 112,
                          height: 28,
                          borderRadius: BorderRadius.circular(McRadii.sm),
                        ),
                      ],
                    ),
                  ),
                ),
                _hairlineDivider(context),
                const CommentListSkeleton(itemCount: 3),
              ],
            ),
          ),
        );
      },
    );

    if (semanticLabel == null) return sliver;
    return SliverSemantics(label: semanticLabel, sliver: sliver);
  }
}

/// Skeleton row matching `CourseSummaryCard` in `TeacherCommentsScreen`.
class CourseSummarySkeleton extends StatelessWidget {
  const CourseSummarySkeleton({super.key, this.titleWidthFactor = 0.56});

  final double titleWidthFactor;

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      position: DecorationPosition.foreground,
      decoration: BoxDecoration(
        border: Border(
          bottom: BorderSide(
            color: context.mc.border.withValues(alpha: 0.45),
            width: 0.5,
          ),
        ),
      ),
      child: ColoredBox(
        color: context.mc.groupedBackground,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 14, 16, 12),
          child: AppShimmer(
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Padding(
                  padding: EdgeInsets.only(top: 2),
                  child: McSkeletonCircle(size: 36),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      FractionallySizedBox(
                        alignment: Alignment.centerLeft,
                        widthFactor: titleWidthFactor,
                        child: const McSkeletonLine(height: 16),
                      ),
                      const SizedBox(height: 8),
                      const FractionallySizedBox(
                        alignment: Alignment.centerLeft,
                        widthFactor: 0.36,
                        child: McSkeletonLine(height: 12),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Skeleton row matching `_CommentCard` in `TeacherCommentsScreen`.
class TeacherCommentSkeleton extends StatelessWidget {
  const TeacherCommentSkeleton({super.key, this.bodyWidthFactor = 0.68});

  final double bodyWidthFactor;

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      position: DecorationPosition.foreground,
      decoration: BoxDecoration(
        border: Border(
          bottom: BorderSide(
            color: context.mc.border.withValues(alpha: 0.45),
            width: 0.5,
          ),
        ),
      ),
      child: ColoredBox(
        color: context.mc.groupedBackground,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 14, 16, 12),
          child: AppShimmer(
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Padding(
                  padding: EdgeInsets.only(top: 2),
                  child: McSkeletonCircle(size: 36),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const McSkeletonLine(width: 92, height: 14),
                      const SizedBox(height: 5),
                      const McSkeletonLine(width: 64, height: 11),
                      const SizedBox(height: 8),
                      const FractionallySizedBox(
                        alignment: Alignment.centerLeft,
                        widthFactor: 0.62,
                        child: McSkeletonLine(height: 15),
                      ),
                      const SizedBox(height: 6),
                      const McSkeletonLine(width: double.infinity, height: 13),
                      const SizedBox(height: 6),
                      FractionallySizedBox(
                        alignment: Alignment.centerLeft,
                        widthFactor: bodyWidthFactor,
                        child: const McSkeletonLine(height: 13),
                      ),
                      const SizedBox(height: 8),
                      const Row(
                        children: [
                          McSkeletonCircle(size: 13),
                          SizedBox(width: 4),
                          McSkeletonCircle(size: 13),
                          SizedBox(width: 4),
                          McSkeletonCircle(size: 13),
                          SizedBox(width: 4),
                          McSkeletonCircle(size: 13),
                          SizedBox(width: 4),
                          McSkeletonCircle(size: 13),
                        ],
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Course list skeleton sliver for [TeacherCommentsScreen].
class CourseListSkeletonSliver extends StatelessWidget {
  const CourseListSkeletonSliver({
    super.key,
    this.itemCount = 6,
    this.maxWidth = 720,
    this.semanticLabel,
  });

  final int itemCount;
  final double maxWidth;
  final String? semanticLabel;

  static const _titleFactors = [0.58, 0.44, 0.66, 0.50, 0.62, 0.48];

  @override
  Widget build(BuildContext context) {
    final sliver = SliverLayoutBuilder(
      builder: (context, constraints) {
        final side = math.max(0.0, (constraints.crossAxisExtent - maxWidth) / 2);
        return SliverPadding(
          padding: EdgeInsets.fromLTRB(side, 0, side, McSpacing.xl),
          sliver: SliverList.builder(
            itemCount: itemCount,
            itemBuilder: (context, index) => CourseSummarySkeleton(
              titleWidthFactor: _titleFactors[index % _titleFactors.length],
            ),
          ),
        );
      },
    );

    if (semanticLabel == null) return sliver;
    return SliverSemantics(label: semanticLabel, sliver: sliver);
  }
}

/// Course detail skeleton sliver (rating summary + teacher comments).
class CourseDetailSkeletonSlivers extends StatelessWidget {
  const CourseDetailSkeletonSlivers({
    super.key,
    this.maxWidth = 720,
    this.semanticLabel,
  });

  final double maxWidth;
  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    final content = SliverMainAxisGroup(
      slivers: [
        SliverToBoxAdapter(
          child: McResponsiveCenter(
            maxWidth: maxWidth,
            padding: McResponsive.sliverPagePadding(
              context,
              top: McSpacing.md,
              bottom: McSpacing.xl,
            ),
            child: McSection(
              children: [
                Padding(
                  padding: const EdgeInsets.all(McSpacing.md),
                  child: AppShimmer(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        const McSkeletonLine(width: 148, height: 18),
                        const SizedBox(height: 6),
                        const McSkeletonLine(width: 84, height: 12),
                        const SizedBox(height: McSpacing.sm),
                        for (var i = 0; i < 5; i++)
                          const Padding(
                            padding: EdgeInsets.symmetric(vertical: 5),
                            child: Row(
                              children: [
                                McSkeletonLine(width: 28, height: 11),
                                SizedBox(width: 8),
                                Expanded(
                                  child: McSkeletonLine(height: 8),
                                ),
                                SizedBox(width: 8),
                                McSkeletonLine(width: 24, height: 11),
                              ],
                            ),
                          ),
                      ],
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
        SliverLayoutBuilder(
          builder: (context, constraints) {
            final side = math.max(
              0.0,
              (constraints.crossAxisExtent - maxWidth) / 2,
            );
            return SliverPadding(
              padding: EdgeInsets.fromLTRB(side, 0, side, McSpacing.xl),
              sliver: SliverList.builder(
                itemCount: 3,
                itemBuilder: (context, index) => TeacherCommentSkeleton(
                  bodyWidthFactor: index.isEven ? 0.72 : 0.56,
                ),
              ),
            );
          },
        ),
      ],
    );

    if (semanticLabel == null) return content;
    return SliverSemantics(label: semanticLabel, sliver: content);
  }
}

/// Skeleton row matching `_NotificationTile` inside [McSection] / [AppSliverSection].
class NotificationTileSkeleton extends StatelessWidget {
  const NotificationTileSkeleton({
    super.key,
    this.titleWidthFactor = 0.42,
    this.bodyWidthFactor = 0.72,
  });

  final double titleWidthFactor;
  final double bodyWidthFactor;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(
        horizontal: McSpacing.md,
        vertical: 14,
      ),
      child: AppShimmer(
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const McSkeletonCircle(size: 40),
            const SizedBox(width: McSpacing.sm),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  FractionallySizedBox(
                    alignment: Alignment.centerLeft,
                    widthFactor: titleWidthFactor,
                    child: const McSkeletonLine(height: 15),
                  ),
                  const SizedBox(height: 8),
                  const McSkeletonLine(width: double.infinity, height: 12),
                  const SizedBox(height: 6),
                  FractionallySizedBox(
                    alignment: Alignment.centerLeft,
                    widthFactor: bodyWidthFactor,
                    child: const McSkeletonLine(height: 12),
                  ),
                  const SizedBox(height: 8),
                  const McSkeletonLine(width: 76, height: 10),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Responsive notification list skeleton sliver (1 or 2 columns).
class NotificationListSkeletonSliver extends StatelessWidget {
  const NotificationListSkeletonSliver({
    super.key,
    required this.twoColumns,
    required this.maxWidth,
    this.itemCount = 6,
    this.semanticLabel,
  });

  final bool twoColumns;
  final double maxWidth;
  final int itemCount;
  final String? semanticLabel;

  static const _titleFactors = [0.44, 0.36, 0.50, 0.40, 0.46, 0.38];
  static const _bodyFactors = [0.76, 0.62, 0.84, 0.58, 0.72, 0.66];

  @override
  Widget build(BuildContext context) {
    final Widget sliver;
    if (twoColumns) {
      sliver = SliverToBoxAdapter(
        child: McResponsiveCenter(
          maxWidth: maxWidth,
          padding: McResponsive.sliverPagePadding(context, top: 0),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: McSpacing.sm,
            children: [
              for (var col = 0; col < 2; col++)
                Expanded(
                  child: McSection(
                    children: [
                      for (var i = col; i < itemCount; i += 2)
                        NotificationTileSkeleton(
                          titleWidthFactor:
                              _titleFactors[i % _titleFactors.length],
                          bodyWidthFactor:
                              _bodyFactors[i % _bodyFactors.length],
                        ),
                    ],
                  ),
                ),
            ],
          ),
        ),
      );
    } else {
      sliver = AppSliverSection(
        itemCount: itemCount,
        itemBuilder: (context, index) => NotificationTileSkeleton(
          titleWidthFactor: _titleFactors[index % _titleFactors.length],
          bodyWidthFactor: _bodyFactors[index % _bodyFactors.length],
        ),
      );
    }

    if (semanticLabel == null) return sliver;
    return SliverSemantics(label: semanticLabel, sliver: sliver);
  }
}

/// Reusable grouped [McSection] list skeleton for settings, school pickers,
/// following/blocked lists, and account center cards.
class SectionListSkeleton extends StatelessWidget {
  const SectionListSkeleton({
    super.key,
    this.itemCount = 4,
    this.hasLeading = true,
    this.leadingSize = 40,
    this.leadingIsCircle = true,
    this.hasTrailing = false,
    this.trailingWidth = 56,
    this.trailingHeight = 28,
    this.trailingRadius = 14,
    this.lines = 2,
  }) : assert(lines > 0);

  final int itemCount;
  final bool hasLeading;
  final double leadingSize;
  final bool leadingIsCircle;
  final bool hasTrailing;
  final double trailingWidth;
  final double trailingHeight;
  final double trailingRadius;
  final int lines;

  static const _primaryFactors = [0.58, 0.46, 0.66, 0.52, 0.60];
  static const _secondaryFactors = [0.80, 0.68, 0.74, 0.62, 0.78];

  @override
  Widget build(BuildContext context) {
    return McSection(
      children: [
        for (var i = 0; i < itemCount; i++)
          Padding(
            padding: const EdgeInsets.symmetric(
              horizontal: McSpacing.md,
              vertical: 14,
            ),
            child: AppShimmer(
              child: Row(
                children: [
                  if (hasLeading) ...[
                    leadingIsCircle
                        ? McSkeletonCircle(size: leadingSize)
                        : McSkeletonBox(
                            width: leadingSize,
                            height: leadingSize,
                            borderRadius: BorderRadius.circular(McRadii.sm),
                          ),
                    const SizedBox(width: McSpacing.sm),
                  ],
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        FractionallySizedBox(
                          alignment: Alignment.centerLeft,
                          widthFactor:
                              _primaryFactors[i % _primaryFactors.length],
                          child: const McSkeletonLine(height: 15),
                        ),
                        for (var line = 1; line < lines; line++) ...[
                          const SizedBox(height: 7),
                          FractionallySizedBox(
                            alignment: Alignment.centerLeft,
                            widthFactor:
                                _secondaryFactors[i % _secondaryFactors.length],
                            child: const McSkeletonLine(height: 12),
                          ),
                        ],
                      ],
                    ),
                  ),
                  if (hasTrailing) ...[
                    const SizedBox(width: McSpacing.sm),
                    McSkeletonBox(
                      width: trailingWidth,
                      height: trailingHeight,
                      borderRadius: BorderRadius.circular(trailingRadius),
                    ),
                  ],
                ],
              ),
            ),
          ),
      ],
    );
  }
}

/// Full-page skeleton for [PermissionsScreen].
class PermissionsSkeletonSliver extends StatelessWidget {
  const PermissionsSkeletonSliver({super.key, this.semanticLabel});

  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    final sliver = SliverToBoxAdapter(
      child: McResponsiveCenter(
        maxWidth: McResponsive.readableMaxWidth(context, fallback: 720),
        padding: McResponsive.sliverPagePadding(context),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            McCard.elevated(
              child: AppShimmer(
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    McSkeletonBox(
                      width: 52,
                      height: 52,
                      borderRadius: BorderRadius.circular(McRadii.lg),
                    ),
                    const SizedBox(width: McSpacing.sm),
                    const Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          FractionallySizedBox(
                            alignment: Alignment.centerLeft,
                            widthFactor: 0.56,
                            child: McSkeletonLine(height: 16),
                          ),
                          SizedBox(height: 8),
                          McSkeletonLine(width: double.infinity, height: 12),
                          SizedBox(height: 6),
                          FractionallySizedBox(
                            alignment: Alignment.centerLeft,
                            widthFactor: 0.72,
                            child: McSkeletonLine(height: 12),
                          ),
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(height: McSpacing.xl),
            const SectionListSkeleton(
              itemCount: 3,
              hasLeading: true,
              leadingSize: 28,
              leadingIsCircle: false,
              hasTrailing: true,
              trailingWidth: 56,
              trailingHeight: 24,
              trailingRadius: 12,
              lines: 2,
            ),
            const SizedBox(height: McSpacing.xl),
            AppShimmer(
              child: McSkeletonBox(
                width: double.infinity,
                height: 44,
                borderRadius: BorderRadius.circular(McRadii.md),
              ),
            ),
          ],
        ),
      ),
    );

    if (semanticLabel == null) return sliver;
    return SliverSemantics(label: semanticLabel, sliver: sliver);
  }
}

/// Full-page skeleton for [PushSettingsScreen].
class PushSettingsSkeleton extends StatelessWidget {
  const PushSettingsSkeleton({super.key, this.semanticLabel});

  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    final content = Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const SectionListSkeleton(
          itemCount: 3,
          hasLeading: true,
          leadingSize: 26,
          leadingIsCircle: false,
          hasTrailing: true,
          trailingWidth: 46,
          trailingHeight: 26,
          trailingRadius: 13,
          lines: 2,
        ),
        const SizedBox(height: McSpacing.xl),
        AppShimmer(
          child: McSkeletonBox(
            width: double.infinity,
            height: 44,
            borderRadius: BorderRadius.circular(McRadii.md),
          ),
        ),
      ],
    );

    if (semanticLabel == null) return content;
    return Semantics(label: semanticLabel, child: content);
  }
}

/// Full-page skeleton for [PublicProfileScreen] matching its [McTwoPane] layout.
class PublicProfileSkeletonSliver extends StatelessWidget {
  const PublicProfileSkeletonSliver({super.key, this.semanticLabel});

  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    final sliver = SliverToBoxAdapter(
      child: McResponsiveCenter(
        padding: McResponsive.sliverPagePadding(context),
        child: McTwoPane(
          secondaryFirstOnWide: true,
          stackGap: McSpacing.xl,
          secondary: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const McCard.elevated(
                child: AppShimmer(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      McSkeletonCircle(size: 72),
                      SizedBox(height: McSpacing.md),
                      McSkeletonLine(width: 128, height: 20),
                      SizedBox(height: 8),
                      McSkeletonLine(width: 164, height: 12),
                      SizedBox(height: McSpacing.sm),
                      McSkeletonLine(width: double.infinity, height: 13),
                      SizedBox(height: 6),
                      FractionallySizedBox(
                        alignment: Alignment.centerLeft,
                        widthFactor: 0.72,
                        child: McSkeletonLine(height: 13),
                      ),
                    ],
                  ),
                ),
              ),
              const SizedBox(height: McSpacing.sm),
              const McCard.elevated(
                child: AppShimmer(
                  child: Row(
                    mainAxisAlignment: MainAxisAlignment.spaceAround,
                    children: [
                      Column(
                        children: [
                          McSkeletonLine(width: 36, height: 18),
                          SizedBox(height: 6),
                          McSkeletonLine(width: 48, height: 11),
                        ],
                      ),
                      Column(
                        children: [
                          McSkeletonLine(width: 36, height: 18),
                          SizedBox(height: 6),
                          McSkeletonLine(width: 48, height: 11),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
              const SizedBox(height: McSpacing.sm),
              AppShimmer(
                child: Row(
                  children: [
                    Expanded(
                      child: McSkeletonBox(
                        height: 40,
                        borderRadius: BorderRadius.circular(McRadii.md),
                      ),
                    ),
                    const SizedBox(width: McSpacing.xs),
                    McSkeletonBox(
                      width: 40,
                      height: 40,
                      borderRadius: BorderRadius.circular(McRadii.md),
                    ),
                  ],
                ),
              ),
            ],
          ),
          primary: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              AppShimmer(
                child: McSkeletonBox(
                  width: double.infinity,
                  height: 34,
                  borderRadius: BorderRadius.circular(McRadii.sm),
                ),
              ),
              const SizedBox(height: McSpacing.sm),
              const McSection(
                children: [
                  SimplePostCardSkeleton(
                    titleWidthFactor: 0.74,
                    excerptWidthFactor: 0.90,
                  ),
                  SimplePostCardSkeleton(
                    titleWidthFactor: 0.58,
                    excerptWidthFactor: 0.82,
                  ),
                  SimplePostCardSkeleton(
                    titleWidthFactor: 0.80,
                    excerptWidthFactor: 0.76,
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );

    if (semanticLabel == null) return sliver;
    return SliverSemantics(label: semanticLabel, sliver: sliver);
  }
}

/// Skeleton for [OpenSchoolScreen] while loading target school info.
class OpenSchoolSkeleton extends StatelessWidget {
  const OpenSchoolSkeleton({super.key});

  @override
  Widget build(BuildContext context) {
    return AppShimmer(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const Center(child: McSkeletonLine(width: 180, height: 20)),
          const SizedBox(height: McSpacing.sm),
          const Center(child: McSkeletonLine(width: 240, height: 13)),
          const SizedBox(height: McSpacing.md),
          McSkeletonBox(
            width: double.infinity,
            height: 44,
            borderRadius: BorderRadius.circular(McRadii.md),
          ),
        ],
      ),
    );
  }
}

/// Document / article skeleton used while legal web pages initially load.
class DocumentSkeleton extends StatelessWidget {
  const DocumentSkeleton({super.key, this.semanticLabel});

  final String? semanticLabel;

  @override
  Widget build(BuildContext context) {
    final child = ColoredBox(
      color: context.mc.background,
      child: Padding(
        padding: McResponsive.pagePadding(context),
        child: AppShimmer(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const FractionallySizedBox(
                alignment: Alignment.centerLeft,
                widthFactor: 0.58,
                child: McSkeletonLine(height: 22),
              ),
              const SizedBox(height: McSpacing.xs),
              const McSkeletonLine(width: 120, height: 12),
              const SizedBox(height: McSpacing.lg),
              for (var p = 0; p < 3; p++) ...[
                if (p > 0) const SizedBox(height: McSpacing.lg),
                const McSkeletonLine(width: double.infinity, height: 13),
                const SizedBox(height: 8),
                const FractionallySizedBox(
                  alignment: Alignment.centerLeft,
                  widthFactor: 0.94,
                  child: McSkeletonLine(height: 13),
                ),
                const SizedBox(height: 8),
                const FractionallySizedBox(
                  alignment: Alignment.centerLeft,
                  widthFactor: 0.88,
                  child: McSkeletonLine(height: 13),
                ),
                const SizedBox(height: 8),
                FractionallySizedBox(
                  alignment: Alignment.centerLeft,
                  widthFactor: p == 1 ? 0.52 : 0.68,
                  child: const McSkeletonLine(height: 13),
                ),
              ],
            ],
          ),
        ),
      ),
    );

    if (semanticLabel == null) return child;
    return Semantics(label: semanticLabel, child: child);
  }
}
