import 'dart:async';
import 'dart:math' as math;
import 'dart:ui' show ImageFilter;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/gestures.dart' show kTouchSlop;
import 'package:flutter/physics.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../l10n/app_localizations.dart';
import '../models/comment.dart';
import '../models/post.dart';
import '../providers/post_feed_provider.dart';
import '../utils/date_formatters.dart';
import 'app_avatar.dart';
import 'app_skeletons.dart';
import 'post_image_grid.dart';
import 'post_tag_pill.dart';

/// A single action entry in [PostContextMenu].
@immutable
class PostContextMenuAction {
  const PostContextMenuAction({
    required this.label,
    required this.icon,
    required this.onPressed,
    this.isDestructive = false,
    this.showChevron = false,
  });

  final String label;
  final IconData icon;
  final VoidCallback onPressed;
  final bool isDestructive;
  final bool showChevron;
}

typedef PostPreviewCommentsLoader = Future<List<CommentDto>> Function(
  String postId,
);

/// X-style long-press Peek & Pop context menu for post list items.
///
/// Long-pressing (or secondary-clicking on desktop) blurs the background,
/// displays a rounded post-detail preview card with top comments, and anchors
/// a floating glass action menu below it. Tapping the preview card pops open
/// the full post detail page.
class PostContextMenu extends ConsumerWidget {
  const PostContextMenu({
    super.key,
    required this.post,
    required this.actions,
    required this.onOpenPost,
    required this.child,
    this.commentsLoader,
  });

  final PostDto post;
  final List<PostContextMenuAction> actions;
  final VoidCallback onOpenPost;
  final Widget child;
  final PostPreviewCommentsLoader? commentsLoader;

  void _openMenu(BuildContext context, WidgetRef ref) {
    if (actions.isEmpty) return;
    McHaptics.heavy();

    final rootNavigator = Navigator.of(context, rootNavigator: true);
    final capturedThemes = InheritedTheme.capture(
      from: context,
      to: rootNavigator.context,
    );
    final capturedGlass = McGlassTheme.capture(context);

    final loader =
        commentsLoader ??
        (String postId) async {
          final response = await ref
              .read(postServiceProvider)
              .getPostComments(postId, 'recent');
          return response.data ?? const <CommentDto>[];
        };

    rootNavigator.push<void>(
      _PostContextMenuRoute(
        post: post,
        actions: actions,
        onOpenPost: onOpenPost,
        commentsLoader: loader,
        wrapThemes: (child) => capturedThemes.wrap(capturedGlass(child)),
      ),
    );
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return GestureDetector(
      behavior: HitTestBehavior.translucent,
      onLongPress: () => _openMenu(context, ref),
      onSecondaryTapDown: (_) => _openMenu(context, ref),
      child: child,
    );
  }
}

class _PostContextMenuRoute extends PopupRoute<void> {
  _PostContextMenuRoute({
    required this.post,
    required this.actions,
    required this.onOpenPost,
    required this.commentsLoader,
    required this.wrapThemes,
  });

  final PostDto post;
  final List<PostContextMenuAction> actions;
  final VoidCallback onOpenPost;
  final PostPreviewCommentsLoader commentsLoader;
  final Widget Function(Widget child) wrapThemes;

  @override
  Color? get barrierColor => null;

  @override
  bool get barrierDismissible => true;

  @override
  String? get barrierLabel => 'Dismiss';

  @override
  Duration get transitionDuration => const Duration(milliseconds: 280);

  @override
  Duration get reverseTransitionDuration => const Duration(milliseconds: 200);

  @override
  Widget buildPage(
    BuildContext context,
    Animation<double> animation,
    Animation<double> secondaryAnimation,
  ) {
    return wrapThemes(
      _PostContextMenuOverlay(
        post: post,
        actions: actions,
        onOpenPost: onOpenPost,
        commentsLoader: commentsLoader,
        animation: animation,
      ),
    );
  }
}

class _PostContextMenuOverlay extends StatefulWidget {
  const _PostContextMenuOverlay({
    required this.post,
    required this.actions,
    required this.onOpenPost,
    required this.commentsLoader,
    required this.animation,
  });

  final PostDto post;
  final List<PostContextMenuAction> actions;
  final VoidCallback onOpenPost;
  final PostPreviewCommentsLoader commentsLoader;
  final Animation<double> animation;

  @override
  State<_PostContextMenuOverlay> createState() =>
      _PostContextMenuOverlayState();
}

class _PostContextMenuOverlayState extends State<_PostContextMenuOverlay> {
  List<CommentDto>? _comments;
  bool _loadingComments = true;

  @override
  void initState() {
    super.initState();
    unawaited(_loadComments());
  }

  Future<void> _loadComments() async {
    try {
      final result = await widget.commentsLoader(widget.post.id);
      if (!mounted) return;
      setState(() {
        _comments = result.take(3).toList(growable: false);
        _loadingComments = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _comments = const <CommentDto>[];
        _loadingComments = false;
      });
    }
  }

  void _dismissAndRun(VoidCallback callback) {
    Navigator.of(context, rootNavigator: true).pop();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      callback();
    });
  }

  @override
  Widget build(BuildContext context) {
    final isDark = context.mc.brightness == Brightness.dark;
    final isLiquid = McGlassTheme.isLiquid(context);
    final reduceMotion = McMotion.reduceMotionOf(context);
    final scrimColor = isDark
        ? const Color(0x66000000)
        : const Color(0x29000000);

    return AnimatedBuilder(
      animation: widget.animation,
      builder: (context, child) {
        final rawT = widget.animation.value;
        final fadeT = reduceMotion ? rawT : Curves.easeOut.transform(rawT);
        final cardScale = reduceMotion
            ? 1.0
            : 0.92 + 0.08 * Curves.easeOutCubic.transform(rawT);
        final menuCurve = reduceMotion
            ? rawT
            : Curves.easeOutCubic.transform(
                ((rawT - 0.06) / 0.94).clamp(0.0, 1.0),
              );

        return Stack(
          fit: StackFit.expand,
          children: [
            GestureDetector(
              behavior: HitTestBehavior.opaque,
              onTap: () => Navigator.of(context, rootNavigator: true).pop(),
              child: BackdropFilter(
                filter: ImageFilter.blur(
                  sigmaX: 10 * fadeT,
                  sigmaY: 10 * fadeT,
                ),
                child: ColoredBox(
                  color: scrimColor.withValues(alpha: scrimColor.a * fadeT),
                ),
              ),
            ),
            SafeArea(
              child: LayoutBuilder(
                builder: (context, constraints) {
                  final maxContentWidth = math.min(
                    520.0,
                    constraints.maxWidth - 32,
                  );
                  final menuWidth = math.min(250.0, maxContentWidth);
                  // Reserve space for the floating menu below the preview card.
                  final estimatedMenuHeight =
                      widget.actions.length * 44.0 + 16.0;
                  final maxPreviewHeight = math.max(
                    180.0,
                    math.min(
                      constraints.maxHeight * 0.56,
                      constraints.maxHeight - estimatedMenuHeight - 40.0,
                    ),
                  );

                  final menuPanel = SizedBox(
                    width: menuWidth,
                    child: _PostMenuSheet(
                      actions: widget.actions,
                      onSelect: (action) => _dismissAndRun(action.onPressed),
                    ),
                  );

                  final Widget animatedMenu;
                  if (reduceMotion) {
                    animatedMenu = Opacity(opacity: menuCurve, child: menuPanel);
                  } else if (isLiquid) {
                    animatedMenu = Opacity(
                      opacity: menuCurve,
                      child: McJellyTransform(
                        value: menuCurve,
                        velocity: 0,
                        from: 0.72,
                        alignment: Alignment.topLeft,
                        child: menuPanel,
                      ),
                    );
                  } else {
                    animatedMenu = Opacity(
                      opacity: menuCurve,
                      child: Transform.translate(
                        offset: Offset(0, -4 * (1 - menuCurve)),
                        child: Transform.scale(
                          scale: 0.94 + 0.06 * menuCurve,
                          alignment: Alignment.topLeft,
                          child: menuPanel,
                        ),
                      ),
                    );
                  }

                  return Center(
                    child: Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 16,
                        vertical: 12,
                      ),
                      child: ConstrainedBox(
                        constraints: BoxConstraints(maxWidth: maxContentWidth),
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Opacity(
                              opacity: fadeT,
                              child: Transform.scale(
                                scale: cardScale,
                                alignment: Alignment.bottomCenter,
                                child: ConstrainedBox(
                                  constraints: BoxConstraints(
                                    maxHeight: maxPreviewHeight,
                                  ),
                                  child: _PostPreviewCard(
                                    post: widget.post,
                                    comments: _comments,
                                    loadingComments: _loadingComments,
                                    onTap: () =>
                                        _dismissAndRun(widget.onOpenPost),
                                  ),
                                ),
                              ),
                            ),
                            const SizedBox(height: 14),
                            animatedMenu,
                          ],
                        ),
                      ),
                    ),
                  );
                },
              ),
            ),
          ],
        );
      },
    );
  }
}

class _PostPreviewCard extends StatelessWidget {
  const _PostPreviewCard({
    required this.post,
    required this.comments,
    required this.loadingComments,
    required this.onTap,
  });

  final PostDto post;
  final List<CommentDto>? comments;
  final bool loadingComments;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final isDark = context.mc.brightness == Brightness.dark;
    final radius = McGlassTheme.isLiquid(context) ? 26.0 : 20.0;
    final title = post.title?.trim().isNotEmpty == true
        ? post.title!.trim()
        : l10n.postUnnamed;
    final content = post.content?.trim() ?? '';
    final images = post.images ?? const <String>[];
    final authorName = post.author?.name ?? l10n.anonymousUser;

    final timePart = formatHmTime(post.createdAt);
    final datePart = formatYmdDate(post.createdAt, separator: '/');
    final timestamp = [
      if (timePart.isNotEmpty) timePart,
      if (datePart.isNotEmpty) datePart,
    ].join(' · ');

    return GestureDetector(
      onTap: onTap,
      child: DecoratedBox(
        decoration: BoxDecoration(
          borderRadius: BorderRadius.circular(radius),
          boxShadow: [
            BoxShadow(
              color: const Color(0xFF000000)
                  .withValues(alpha: isDark ? 0.45 : 0.18),
              blurRadius: 32,
              offset: const Offset(0, 12),
            ),
          ],
        ),
        child: ClipRSuperellipse(
          borderRadius: BorderRadius.circular(radius),
          child: DecoratedBox(
            decoration: BoxDecoration(
              color: context.mc.card,
              border: Border.all(
                color: context.mc.border.withValues(alpha: isDark ? 0.5 : 0.35),
                width: 0.5,
              ),
              borderRadius: BorderRadius.circular(radius),
            ),
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                mainAxisSize: MainAxisSize.min,
                children: [
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.center,
                    children: [
                      AppAvatar(
                        url: post.author?.avatar,
                        name: post.author?.name,
                        size: 38,
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              authorName,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: context.mc.textBody.copyWith(
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                            Wrap(
                              spacing: McSpacing.xs,
                              children: [
                                Text(
                                  formatEditedRelativeDateTime(
                                    post.createdAt,
                                    post.updatedAt,
                                    l10n: l10n,
                                  ),
                                  style: McTextStyles.footnote(context),
                                ),
                                if (post.ipLocation?.isNotEmpty == true)
                                  Text(
                                    post.ipLocation!,
                                    style: McTextStyles.footnote(context),
                                  ),
                              ],
                            ),
                          ],
                        ),
                      ),
                      if (post.tag?.name?.trim().isNotEmpty == true) ...[
                        const SizedBox(width: 8),
                        PostTagPill(tag: post.tag, clickable: false),
                      ],
                    ],
                  ),
                  const SizedBox(height: 12),
                  Text(title, style: McTextStyles.navTitle(context)),
                  if (content.isNotEmpty) ...[
                    const SizedBox(height: 6),
                    Text(
                      content,
                      style: context.mc.textBody.copyWith(height: 1.45),
                    ),
                  ],
                  if (images.isNotEmpty) ...[
                    const SizedBox(height: 10),
                    PostImageGrid(
                      images: images,
                      compact: true,
                      enableViewer: false,
                      padding: EdgeInsets.zero,
                    ),
                  ],
                  const SizedBox(height: 12),
                  Wrap(
                    spacing: 10,
                    runSpacing: 4,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: [
                      if (timestamp.isNotEmpty)
                        Text(timestamp, style: McTextStyles.footnote(context)),
                      Text(
                        '${post.watch ?? 0} 次查看',
                        style: McTextStyles.footnote(context)
                            .copyWith(fontWeight: FontWeight.w500),
                      ),
                      Text(
                        '${post.likes ?? 0} 赞',
                        style: McTextStyles.footnote(context),
                      ),
                      Text(
                        '${post.commentsCount ?? 0} 评论',
                        style: McTextStyles.footnote(context),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  Container(
                    height: 0.5,
                    color: context.mc.border.withValues(alpha: 0.45),
                  ),
                  const SizedBox(height: 10),
                  Row(
                    children: [
                      Text(
                        l10n.postCommentSortNewest,
                        style: McTextStyles.footnote(context).copyWith(
                          fontWeight: FontWeight.w600,
                          color: context.mc.secondaryLabel,
                        ),
                      ),
                      const Spacer(),
                      Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Text(
                            l10n.postDetailTitle,
                            style: McTextStyles.footnote(context),
                          ),
                          const SizedBox(width: 2),
                          Icon(
                            CupertinoIcons.chevron_right,
                            size: 12,
                            color: context.mc.secondaryLabel,
                          ),
                        ],
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                  AppSkeletonGate(
                    isLoading: loadingComments,
                    skeletonBuilder: (_) => const CommentPreviewSkeleton(),
                    childBuilder: (_) => comments == null || comments!.isEmpty
                        ? Padding(
                            padding: const EdgeInsets.symmetric(vertical: 4),
                            child: Text(
                              l10n.postNoComments,
                              style: McTextStyles.footnote(context),
                            ),
                          )
                        : Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              for (var i = 0; i < comments!.length; i++) ...[
                                if (i > 0) const SizedBox(height: 10),
                                _PreviewCommentRow(comment: comments![i]),
                              ],
                            ],
                          ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _PreviewCommentRow extends StatelessWidget {
  const _PreviewCommentRow({required this.comment});

  final CommentDto comment;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final authorName = comment.author?.name ?? l10n.anonymousUser;
    final body = comment.content?.trim() ?? '';

    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        AppAvatar(
          url: comment.author?.avatar,
          name: comment.author?.name,
          size: 28,
        ),
        const SizedBox(width: 8),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Flexible(
                    child: Text(
                      authorName,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: McTextStyles.footnote(context).copyWith(
                        fontWeight: FontWeight.w600,
                        color: context.mc.label,
                      ),
                    ),
                  ),
                  const SizedBox(width: 6),
                  Text(
                    formatRelativeDateTime(comment.createdAt, l10n),
                    style: McTextStyles.footnote(context),
                  ),
                ],
              ),
              if (body.isNotEmpty) ...[
                const SizedBox(height: 2),
                Text(
                  body,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: McTextStyles.subhead(context),
                ),
              ],
            ],
          ),
        ),
      ],
    );
  }
}

class _PostMenuSheet extends StatefulWidget {
  const _PostMenuSheet({required this.actions, required this.onSelect});

  final List<PostContextMenuAction> actions;
  final ValueChanged<PostContextMenuAction> onSelect;

  @override
  State<_PostMenuSheet> createState() => _PostMenuSheetState();
}

class _PostMenuSheetState extends State<_PostMenuSheet> {
  static const double _liquidExtraRadius = 6;
  static const EdgeInsets _padding = EdgeInsets.symmetric(
    horizontal: 6,
    vertical: 6,
  );

  final GlobalKey _panelKey = GlobalKey();
  final GlobalKey _rowsKey = GlobalKey();
  final List<GlobalKey> _rowKeys = <GlobalKey>[];

  int? _activeIndex;
  Rect? _highlight;
  int? _selectionPointer;
  Offset? _pointerStart;
  bool _dragging = false;

  void _ensureRowKeys() {
    while (_rowKeys.length < widget.actions.length) {
      _rowKeys.add(GlobalKey());
    }
  }

  void _updateSelection(Offset position, {required bool isLiquid}) {
    final panel = _panelKey.currentContext?.findRenderObject() as RenderBox?;
    final rows = _rowsKey.currentContext?.findRenderObject();
    int? active;
    Rect? highlight;

    if (panel != null &&
        panel.attached &&
        (Offset.zero & panel.size).contains(panel.globalToLocal(position))) {
      for (var index = 0; index < widget.actions.length; index++) {
        if (index >= _rowKeys.length) continue;
        final row =
            _rowKeys[index].currentContext?.findRenderObject() as RenderBox?;
        if (row != null &&
            row.attached &&
            (Offset.zero & row.size).contains(row.globalToLocal(position))) {
          active = index;
          if (isLiquid) {
            highlight =
                row.localToGlobal(Offset.zero, ancestor: rows) & row.size;
          }
          break;
        }
      }
    }

    if (_activeIndex == active && _highlight == highlight) return;
    if (active != null && active != _activeIndex && _dragging) {
      McHaptics.selection();
    }
    setState(() {
      _activeIndex = active;
      _highlight = highlight;
    });
  }

  void _resetPointer() {
    _selectionPointer = null;
    _pointerStart = null;
    _dragging = false;
  }

  void _endPointer() {
    final index = _dragging ? _activeIndex : null;
    _resetPointer();
    if (_activeIndex != null || _highlight != null) {
      setState(() {
        _activeIndex = null;
        _highlight = null;
      });
    }
    if (index != null && index >= 0 && index < widget.actions.length) {
      McHaptics.selection();
      widget.onSelect(widget.actions[index]);
    }
  }

  void _cancelPointer() {
    _resetPointer();
    if (_activeIndex != null || _highlight != null) {
      setState(() {
        _activeIndex = null;
        _highlight = null;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    _ensureRowKeys();
    final m = context.mc;
    final isLiquid = McGlassTheme.isLiquid(context);
    final reduceMotion = McMotion.reduceMotionOf(context);
    final panelRadius = isLiquid
        ? McRadii.card + _liquidExtraRadius
        : McRadii.card;
    final rowRadius = isLiquid
        ? math.max(McRadii.navigation, panelRadius - _padding.vertical / 2)
        : McRadii.navigation;
    final side = BorderSide(
      color: m.border.withValues(alpha: 0.4),
      width: 0.5,
    );

    final content = Listener(
      key: _panelKey,
      behavior: HitTestBehavior.opaque,
      onPointerDown: (event) {
        if (_selectionPointer != null) return;
        _selectionPointer = event.pointer;
        _pointerStart = event.position;
        _dragging = false;
        if (isLiquid) {
          _updateSelection(event.position, isLiquid: true);
        }
      },
      onPointerMove: (event) {
        if (_selectionPointer != event.pointer) return;
        if (!_dragging &&
            (event.position - _pointerStart!).distance <= kTouchSlop) {
          return;
        }
        _dragging = true;
        _updateSelection(event.position, isLiquid: isLiquid);
      },
      onPointerUp: (event) {
        if (_selectionPointer != event.pointer) return;
        if (_dragging) {
          _updateSelection(event.position, isLiquid: isLiquid);
        }
        _endPointer();
      },
      onPointerCancel: (event) {
        if (_selectionPointer == event.pointer) {
          _cancelPointer();
        }
      },
      child: Padding(
        padding: _padding,
        child: Stack(
          key: _rowsKey,
          children: [
            if (isLiquid)
              Positioned.fill(
                child: _MenuGlideHighlight(
                  row: _highlight,
                  color: McGlass.contentFillOf(context),
                  radius: rowRadius,
                  animate: !reduceMotion,
                ),
              ),
            Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                for (var index = 0; index < widget.actions.length; index++)
                  _PostMenuItemRow(
                    key: _rowKeys[index],
                    action: widget.actions[index],
                    highlighted: _activeIndex == index && _highlight == null,
                    fillsOnPress: !isLiquid,
                    radius: rowRadius,
                    onTap: () {
                      McHaptics.selection();
                      widget.onSelect(widget.actions[index]);
                    },
                  ),
              ],
            ),
          ],
        ),
      ),
    );

    final surface = DefaultTextStyle(
      style: TextStyle(
        color: m.foreground,
        fontSize: 15,
        decoration: TextDecoration.none,
      ),
      child: McGlass(
        radius: panelRadius,
        side: side,
        blurSigma: 22,
        color: m.card.withValues(alpha: 0.94),
        child: content,
      ),
    );

    if (isLiquid) return surface;

    // Liquid Glass draws its own shadow outside the panel; one painted here
    // would show through it. Only add ambient shadow in frosted mode.
    return DecoratedBox(
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(McRadii.card),
        boxShadow: [
          BoxShadow(
            color: const Color(0xFF000000).withValues(
              alpha: m.brightness == Brightness.dark ? 0.42 : 0.16,
            ),
            blurRadius: 28,
            spreadRadius: -4,
            offset: const Offset(0, 10),
          ),
        ],
      ),
      child: surface,
    );
  }
}

/// Gliding Liquid Glass highlight that matches luamris_ui's McPopoverMenu.
class _MenuGlideHighlight extends StatefulWidget {
  const _MenuGlideHighlight({
    required this.row,
    required this.color,
    required this.radius,
    required this.animate,
  });

  final Rect? row;
  final Color color;
  final double radius;
  final bool animate;

  @override
  State<_MenuGlideHighlight> createState() => _MenuGlideHighlightState();
}

class _MenuGlideHighlightState extends State<_MenuGlideHighlight>
    with TickerProviderStateMixin {
  static const SpringDescription _leading = SpringDescription(
    mass: 1,
    stiffness: 620,
    damping: 34,
  );
  static const SpringDescription _trailing = SpringDescription(
    mass: 1,
    stiffness: 260,
    damping: 22,
  );
  static const double _popInset = 8;

  late final AnimationController _top = AnimationController.unbounded(
    vsync: this,
  );
  late final AnimationController _bottom = AnimationController.unbounded(
    vsync: this,
  );
  late final AnimationController _opacity = AnimationController(
    vsync: this,
    duration: const Duration(milliseconds: 90),
    reverseDuration: const Duration(milliseconds: 180),
  );

  @override
  void initState() {
    super.initState();
    _moveTo(widget.row);
  }

  @override
  void didUpdateWidget(_MenuGlideHighlight oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.row != oldWidget.row) _moveTo(widget.row);
  }

  @override
  void dispose() {
    _top.dispose();
    _bottom.dispose();
    _opacity.dispose();
    super.dispose();
  }

  void _moveTo(Rect? row) {
    if (!widget.animate) {
      _opacity.value = row == null ? 0 : 1;
      if (row != null) {
        _top.value = row.top;
        _bottom.value = row.bottom;
      }
      return;
    }
    if (row == null) {
      _opacity.reverse();
      return;
    }
    if (_opacity.value == 0) {
      _top.value = row.top + _popInset;
      _bottom.value = row.bottom - _popInset;
    }
    _opacity.forward();
    final down = row.center.dy >= (_top.value + _bottom.value) / 2;
    _spring(_top, row.top, down ? _trailing : _leading);
    _spring(_bottom, row.bottom, down ? _leading : _trailing);
  }

  void _spring(
    AnimationController edge,
    double target,
    SpringDescription spring,
  ) => edge.animateWith(
    SpringSimulation(spring, edge.value, target, edge.velocity),
  );

  @override
  Widget build(BuildContext context) => CustomPaint(
    painter: _MenuGlideHighlightPainter(
      top: _top,
      bottom: _bottom,
      opacity: _opacity,
      restHeight: widget.row?.height,
      color: widget.color,
      radius: widget.radius,
    ),
  );
}

class _MenuGlideHighlightPainter extends CustomPainter {
  _MenuGlideHighlightPainter({
    required this.top,
    required this.bottom,
    required this.opacity,
    required this.restHeight,
    required this.color,
    required this.radius,
  }) : super(repaint: Listenable.merge([top, bottom, opacity]));

  final Animation<double> top;
  final Animation<double> bottom;
  final Animation<double> opacity;
  final double? restHeight;
  final Color color;
  final double radius;

  @override
  void paint(Canvas canvas, Size size) {
    if (opacity.value == 0) return;
    final height = math.max(8.0, bottom.value - top.value);
    final stretch = height - (restHeight ?? height);
    final inset = (stretch * 0.12).clamp(-2.0, 7.0);
    canvas.drawRSuperellipse(
      RSuperellipse.fromLTRBR(
        inset,
        top.value,
        size.width - inset,
        top.value + height,
        Radius.circular(math.min(radius, height / 2)),
      ),
      Paint()..color = color.withValues(alpha: color.a * opacity.value),
    );
  }

  @override
  bool shouldRepaint(_MenuGlideHighlightPainter oldDelegate) =>
      restHeight != oldDelegate.restHeight ||
      color != oldDelegate.color ||
      radius != oldDelegate.radius;
}

class _PostMenuItemRow extends StatefulWidget {
  const _PostMenuItemRow({
    super.key,
    required this.action,
    required this.highlighted,
    required this.fillsOnPress,
    required this.radius,
    required this.onTap,
  });

  final PostContextMenuAction action;
  final bool highlighted;
  final bool fillsOnPress;
  final double radius;
  final VoidCallback onTap;

  @override
  State<_PostMenuItemRow> createState() => _PostMenuItemRowState();
}

class _PostMenuItemRowState extends State<_PostMenuItemRow> {
  bool _hovered = false;
  bool _pressed = false;

  void _setHovered(bool value) {
    if (_hovered != value) setState(() => _hovered = value);
  }

  void _setPressed(bool value) {
    if (_pressed != value) setState(() => _pressed = value);
  }

  @override
  Widget build(BuildContext context) {
    final m = context.mc;
    final foreground = widget.action.isDestructive
        ? m.destructive
        : m.foreground;
    final Color background;
    if ((_pressed && widget.fillsOnPress) || widget.highlighted || _hovered) {
      background = m.selectionFill;
    } else {
      background = const Color(0x00000000);
    }

    return Semantics(
      button: true,
      label: widget.action.label,
      child: MouseRegion(
        cursor: SystemMouseCursors.click,
        onEnter: (_) => _setHovered(true),
        onExit: (_) => _setHovered(false),
        child: GestureDetector(
          behavior: HitTestBehavior.opaque,
          onTapDown: (_) => _setPressed(true),
          onTapUp: (_) => _setPressed(false),
          onTapCancel: () => _setPressed(false),
          onTap: widget.onTap,
          child: Container(
            constraints: const BoxConstraints(minHeight: 44),
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            decoration: ShapeDecoration(
              color: background,
              shape: McSmoothCorners.shape(
                BorderRadius.circular(widget.radius),
              ),
            ),
            child: Row(
              children: [
                Icon(widget.action.icon, size: 18, color: foreground),
                const SizedBox(width: 11),
                Expanded(
                  child: Text(
                    widget.action.label,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      fontSize: 15,
                      fontWeight: FontWeight.w500,
                      color: foreground,
                      letterSpacing: -0.2,
                      decoration: TextDecoration.none,
                    ),
                  ),
                ),
                if (widget.action.showChevron) ...[
                  const SizedBox(width: 8),
                  Icon(
                    CupertinoIcons.chevron_right,
                    size: 14,
                    color: m.secondaryLabel,
                  ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }
}
