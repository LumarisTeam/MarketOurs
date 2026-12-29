import 'dart:async';
import 'dart:math' as math;
import 'dart:ui' show ImageFilter;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../l10n/app_localizations.dart';
import '../models/comment.dart';
import '../models/post.dart';
import '../providers/post_feed_provider.dart';
import '../utils/date_formatters.dart';
import 'app_avatar.dart';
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
    final scrimColor = isDark
        ? const Color(0x6B000000)
        : const Color(0x2E000000);

    return AnimatedBuilder(
      animation: widget.animation,
      builder: (context, child) {
        final rawT = widget.animation.value;
        final fadeT = Curves.easeOut.transform(rawT);
        final cardScale = 0.92 + 0.08 * Curves.easeOutCubic.transform(rawT);
        final menuCurve = Curves.easeOutCubic.transform(
          ((rawT - 0.08) / 0.92).clamp(0.0, 1.0),
        );

        return Stack(
          fit: StackFit.expand,
          children: [
            GestureDetector(
              behavior: HitTestBehavior.opaque,
              onTap: () => Navigator.of(context, rootNavigator: true).pop(),
              child: BackdropFilter(
                filter: ImageFilter.blur(
                  sigmaX: 14 * fadeT,
                  sigmaY: 14 * fadeT,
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
                  final menuWidth = math.min(
                    264.0,
                    math.max(216.0, maxContentWidth * 0.68),
                  );
                  // Reserve space for the floating menu below the preview card.
                  final estimatedMenuHeight =
                      widget.actions.length * 48.0 + 16.0;
                  final maxPreviewHeight = math.max(
                    180.0,
                    math.min(
                      constraints.maxHeight * 0.56,
                      constraints.maxHeight - estimatedMenuHeight - 40.0,
                    ),
                  );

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
                            const SizedBox(height: 12),
                            Opacity(
                              opacity: menuCurve,
                              child: Transform.translate(
                                offset: Offset(0, 10 * (1 - menuCurve)),
                                child: Transform.scale(
                                  scale: 0.92 + 0.08 * menuCurve,
                                  alignment: Alignment.topLeft,
                                  child: SizedBox(
                                    width: menuWidth,
                                    child: _PostMenuSheet(
                                      actions: widget.actions,
                                      onSelect: (action) =>
                                          _dismissAndRun(action.onPressed),
                                    ),
                                  ),
                                ),
                              ),
                            ),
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
                  if (loadingComments)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 8),
                      child: Row(
                        children: [
                          const McLoading(compact: true),
                          const SizedBox(width: 8),
                          Text(
                            l10n.postLoading,
                            style: McTextStyles.footnote(context),
                          ),
                        ],
                      ),
                    )
                  else if (comments == null || comments!.isEmpty)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 4),
                      child: Text(
                        l10n.postNoComments,
                        style: McTextStyles.footnote(context),
                      ),
                    )
                  else
                    Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        for (var i = 0; i < comments!.length; i++) ...[
                          if (i > 0) const SizedBox(height: 10),
                          _PreviewCommentRow(comment: comments![i]),
                        ],
                      ],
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

class _PostMenuSheet extends StatelessWidget {
  const _PostMenuSheet({required this.actions, required this.onSelect});

  final List<PostContextMenuAction> actions;
  final ValueChanged<PostContextMenuAction> onSelect;

  @override
  Widget build(BuildContext context) {
    final isDark = context.mc.brightness == Brightness.dark;
    final radius = McGlassTheme.cardRadiusOf(context);

    return DecoratedBox(
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(radius),
        boxShadow: [
          BoxShadow(
            color: const Color(0xFF000000)
                .withValues(alpha: isDark ? 0.42 : 0.14),
            blurRadius: 28,
            offset: const Offset(0, 10),
          ),
        ],
      ),
      child: McGlass(
        radius: radius,
        density: McGlassDensity.thick,
        side: BorderSide(
          color: context.mc.border.withValues(alpha: isDark ? 0.45 : 0.35),
          width: 0.5,
        ),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 6),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              for (final action in actions)
                _PostMenuItemRow(
                  action: action,
                  onTap: () {
                    McHaptics.selection();
                    onSelect(action);
                  },
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _PostMenuItemRow extends StatefulWidget {
  const _PostMenuItemRow({required this.action, required this.onTap});

  final PostContextMenuAction action;
  final VoidCallback onTap;

  @override
  State<_PostMenuItemRow> createState() => _PostMenuItemRowState();
}

class _PostMenuItemRowState extends State<_PostMenuItemRow> {
  bool _pressed = false;

  @override
  Widget build(BuildContext context) {
    final color = widget.action.isDestructive
        ? context.mc.destructive
        : context.mc.label;

    return Semantics(
      button: true,
      label: widget.action.label,
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTapDown: (_) => setState(() => _pressed = true),
        onTapUp: (_) => setState(() => _pressed = false),
        onTapCancel: () => setState(() => _pressed = false),
        onTap: widget.onTap,
        child: AnimatedContainer(
          duration: const Duration(milliseconds: 90),
          height: 46,
          padding: const EdgeInsets.symmetric(horizontal: 12),
          decoration: BoxDecoration(
            color: _pressed
                ? McGlass.controlFillOf(context, pressed: true)
                : const Color(0x00000000),
            borderRadius: BorderRadius.circular(McRadii.control),
          ),
          child: Row(
            children: [
              Icon(widget.action.icon, size: 20, color: color),
              const SizedBox(width: 12),
              Expanded(
                child: Text(
                  widget.action.label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: context.mc.textBody.copyWith(
                    color: color,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ),
              if (widget.action.showChevron) ...[
                const SizedBox(width: 8),
                Icon(
                  CupertinoIcons.chevron_right,
                  size: 14,
                  color: context.mc.secondaryLabel,
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
