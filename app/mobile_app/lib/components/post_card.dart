import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/models/post.dart';
import 'package:mobile_app/providers/auth_provider.dart';
import 'package:mobile_app/providers/post_feed_provider.dart';
import 'package:mobile_app/router/app_router.dart';
import 'package:mobile_app/services/error_messages.dart';
import 'package:mobile_app/services/follow_service.dart';
import 'package:mobile_app/services/share_service.dart';
import 'package:mobile_app/utils/date_formatters.dart';

import 'app_avatar.dart';
import 'post_image_grid.dart';
import 'thread_feed_item.dart';

/// Feed row of a post. Place it in a section, which draws the card.
class PostCard extends ConsumerWidget {
  const PostCard({super.key, required this.post, this.subtitle});

  final PostDto post;

  /// Extra line between the author and the title, such as a rank.
  final Widget? subtitle;
  static const _shareService = ShareService();

  Future<void> _handleShare(BuildContext context) async {
    try {
      final box = context.findRenderObject() as RenderBox?;
      final origin = box != null && box.hasSize
          ? box.localToGlobal(Offset.zero) & box.size
          : null;
      await _shareService.sharePost(post, sharePositionOrigin: origin);
    } catch (_) {
      if (context.mounted) {
        await McFeedback.showError(
          context,
          message: AppLocalizations.of(context).shareFailed,
        );
      }
    }
  }

  Future<void> _handleDelete(BuildContext context, WidgetRef ref) async {
    final l10n = AppLocalizations.of(context);
    final confirmed = await McFeedback.confirm(
      context,
      message: l10n.postDeleteConfirm,
      title: l10n.postDeleteTitle,
      confirmText: l10n.delete,
      cancelText: l10n.cancel,
      destructive: true,
      barrierDismissible: true,
    );
    if (confirmed != true) return;

    try {
      await ref.read(postServiceProvider).deletePost(post.id);
      if (!context.mounted) return;
      ref.invalidate(homeFeedProvider);
      ref.invalidate(hotFeedProvider);
      ref.invalidate(tagFeedProvider);
      if (context.mounted) {
        await McFeedback.showSuccess(context, message: l10n.postDeleted);
      }
    } catch (error) {
      if (context.mounted) {
        await McFeedback.showError(
          context,
          message: extractErrorFromException(error),
        );
      }
    }
  }

  Future<void> _handleBlock(BuildContext context, WidgetRef ref) async {
    final l10n = AppLocalizations.of(context);
    final targetName = post.author?.name ?? l10n.profileBlock;
    final confirmed = await McFeedback.confirm(
      context,
      message: l10n.blockConfirmMessage(targetName),
      title: l10n.profileBlock,
      confirmText: l10n.profileBlock,
      cancelText: l10n.cancel,
      destructive: true,
      barrierDismissible: true,
    );
    if (confirmed != true) return;

    try {
      final userId = post.userId;
      if (userId == null || userId.isEmpty) return;
      await FollowService().blockUser(userId);
      if (!context.mounted) return;
      ref.invalidate(homeFeedProvider);
      ref.invalidate(hotFeedProvider);
      ref.invalidate(tagFeedProvider);
      if (context.mounted) {
        await McFeedback.showSuccess(context, message: l10n.blockSuccess);
      }
    } catch (error) {
      if (context.mounted) {
        await McFeedback.showError(
          context,
          message: extractErrorFromException(error),
        );
      }
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final title = post.title?.trim().isNotEmpty == true
        ? post.title!.trim()
        : l10n.postUnnamed;
    final content = post.content?.trim();
    final String? excerpt;
    if (content?.isNotEmpty == true) {
      final value = content!;
      excerpt = value.length > 100 ? '${value.substring(0, 100)}...' : value;
    } else {
      excerpt = null;
    }

    final authState = ref.watch(authControllerProvider).asData?.value;
    final user = authState?.user;
    final isOwner = user != null && post.userId == user.id;

    void openPost() => context.push(buildPostDetailLocation(post.id));
    final actions = <McContextMenuAction>[
      McContextMenuAction(
        label: l10n.postDetail,
        icon: CupertinoIcons.text_bubble,
        onPressed: openPost,
      ),
      McContextMenuAction(
        label: l10n.share,
        icon: CupertinoIcons.share,
        onPressed: () => _handleShare(context),
      ),
      if (isOwner)
        McContextMenuAction(
          label: l10n.postEdit,
          icon: CupertinoIcons.pencil,
          onPressed: openPost,
        ),
      if (isOwner)
        McContextMenuAction(
          label: l10n.postDeleteTitle,
          icon: CupertinoIcons.trash,
          isDestructive: true,
          onPressed: () => _handleDelete(context, ref),
        )
      else if (user != null && post.userId?.isNotEmpty == true)
        McContextMenuAction(
          label: l10n.profileBlock,
          icon: CupertinoIcons.person_crop_circle_badge_xmark,
          isDestructive: true,
          onPressed: () => _handleBlock(context, ref),
        ),
    ];

    return ThreadFeedItem(
      leading: AppAvatar(
        url: post.author?.avatar,
        name: post.author?.name,
        size: 36,
      ),
      heading: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            post.author?.name ?? l10n.anonymousUser,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: context.mc.textBody.copyWith(fontWeight: FontWeight.w600),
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
                Text(post.ipLocation!, style: McTextStyles.footnote(context)),
            ],
          ),
        ],
      ),
      subtitle: subtitle,
      onTap: openPost,
      actions: actions,
      media: post.images?.isNotEmpty == true
          ? Padding(
              padding: const EdgeInsets.only(top: McSpacing.sm),
              child: PostImageGrid(
                images: post.images!,
                compact: true,
                padding: const EdgeInsets.only(
                  left: ThreadFeedItem.defaultContentIndent,
                  right: McSpacing.md,
                ),
                heroTagPrefix: 'feed_${post.id}_',
              ),
            )
          : null,
      footer: Padding(
        padding: const EdgeInsets.only(top: 8),
        child: Wrap(
          spacing: McSpacing.md,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            _StatItem(
              icon: post.isLiked == true
                  ? CupertinoIcons.heart_fill
                  : CupertinoIcons.heart,
              label: '${post.likes ?? 0}',
              active: post.isLiked == true,
            ),
            CupertinoButton(
              padding: const EdgeInsets.symmetric(horizontal: 2, vertical: 4),
              minimumSize: Size.zero,
              onPressed: openPost,
              child: _StatItem(
                icon: CupertinoIcons.chat_bubble,
                label: '${post.commentsCount ?? 0}',
              ),
            ),
            _StatItem(icon: CupertinoIcons.eye, label: '${post.watch ?? 0}'),
            CupertinoButton(
              padding: const EdgeInsets.symmetric(horizontal: 2, vertical: 4),
              minimumSize: Size.zero,
              onPressed: () => _handleShare(context),
              child: Icon(
                CupertinoIcons.share,
                size: 16,
                color: context.mc.secondaryLabel,
              ),
            ),
          ],
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const SizedBox(height: 6),
          Text(title, style: McTextStyles.navTitle(context)),
          if (excerpt != null) ...[
            const SizedBox(height: 4),
            Text(
              excerpt,
              style: context.mc.textBody,
              maxLines: 4,
              overflow: TextOverflow.ellipsis,
            ),
          ],
        ],
      ),
    );
  }
}

class _StatItem extends StatelessWidget {
  const _StatItem({
    required this.icon,
    required this.label,
    this.active = false,
  });

  final IconData icon;
  final String label;
  final bool active;

  @override
  Widget build(BuildContext context) {
    final resolvedColor = active
        ? context.mc.destructive
        : context.mc.secondaryLabel;

    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 16, color: resolvedColor),
        const SizedBox(width: 4),
        Text(
          label,
          style: McTextStyles.footnote(context).copyWith(color: resolvedColor),
        ),
      ],
    );
  }
}

/// Post row without its author. Place it in a section, which draws the card.
class SimplePostCard extends StatelessWidget {
  const SimplePostCard({super.key, required this.post});

  final PostDto post;
  static const _shareService = ShareService();

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final content = post.content?.trim() ?? '';
    final images = post.images ?? const <String>[];

    return McFadeButton(
      onTap: () => context.push(buildPostDetailLocation(post.id)),
      child: ColoredBox(
        color: context.mc.card,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(
                McSpacing.md,
                14,
                McSpacing.md,
                0,
              ),
              child: McSeparatorAnchor(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      post.title?.trim().isNotEmpty == true
                          ? post.title!.trim()
                          : l10n.postUnnamed,
                      style: McTextStyles.navTitle(context),
                    ),
                    if (content.isNotEmpty) ...[
                      const SizedBox(height: McSpacing.xxs),
                      Text(
                        content,
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: McTextStyles.subhead(context)
                            .copyWith(color: context.mc.secondaryLabel),
                      ),
                    ],
                  ],
                ),
              ),
            ),
            if (content.isEmpty && images.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: McSpacing.sm),
                child: PostImageGrid(
                  images: images,
                  enableViewer: false,
                  compact: true,
                  padding: const EdgeInsets.symmetric(horizontal: McSpacing.md),
                ),
              ),
            Padding(
              padding: const EdgeInsets.fromLTRB(
                McSpacing.md,
                0,
                McSpacing.md,
                McSpacing.xxs,
              ),
              child: Row(
                children: [
                  Expanded(
                    child: Wrap(
                      spacing: McSpacing.lg,
                      runSpacing: McSpacing.xxs,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        _StatItem(
                          icon: CupertinoIcons.heart,
                          label: '${post.likes ?? 0}',
                        ),
                        _StatItem(
                          icon: CupertinoIcons.eye,
                          label: '${post.watch ?? 0}',
                        ),
                        Text(
                          'IP属地: ${post.ipLocation?.isNotEmpty == true ? post.ipLocation! : '未知'}',
                          style: McTextStyles.footnote(context),
                        ),
                      ],
                    ),
                  ),
                  CupertinoButton(
                    padding: EdgeInsets.zero,
                    minimumSize: const Size.square(McSpacing.minTouchTarget),
                    alignment: AlignmentDirectional.centerEnd,
                    onPressed: () => _handleShare(context),
                    child: Icon(
                      CupertinoIcons.share,
                      size: 18,
                      color: context.mc.secondaryLabel,
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }

  Future<void> _handleShare(BuildContext context) async {
    try {
      final box = context.findRenderObject() as RenderBox?;
      final origin = box != null && box.hasSize
          ? box.localToGlobal(Offset.zero) & box.size
          : null;
      await _shareService.sharePost(post, sharePositionOrigin: origin);
    } catch (_) {
      if (context.mounted) {
        await McFeedback.showError(
          context,
          message: AppLocalizations.of(context).shareFailed,
        );
      }
    }
  }
}
