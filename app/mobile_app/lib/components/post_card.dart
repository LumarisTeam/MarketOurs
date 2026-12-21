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

class PostCard extends ConsumerWidget {
  const PostCard({super.key, required this.post});

  final PostDto post;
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
          Row(
            children: [
              Text(
                formatEditedRelativeDateTime(
                  post.createdAt,
                  post.updatedAt,
                  l10n: l10n,
                ),
                style: context.mc.textLabel,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
              ),
              if (post.ipLocation?.isNotEmpty == true)
                ...[
                  const SizedBox(width: 8),
                  Text(post.ipLocation!, style: context.mc.textLabel)
                ],
            ],
          ),
        ],
      ),
      onTap: openPost,
      actions: actions,
      swipeActions: [
        McSwipeActionItem(
          label: l10n.share,
          icon: CupertinoIcons.share,
          onPressed: () => _handleShare(context),
        ),
      ],
      media: post.images?.isNotEmpty == true
          ? Padding(
              padding: const EdgeInsets.only(top: 10),
              child: PostImageGrid(
                images: post.images!,
                compact: true,
                padding: const EdgeInsets.only(
                  left: ThreadFeedItem.defaultContentIndent,
                  right: 16,
                ),
                heroTagPrefix: 'feed_${post.id}_',
              ),
            )
          : null,
      footer: Padding(
        padding: const EdgeInsets.only(top: 8),
        child: Wrap(
          spacing: 20,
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
              padding: EdgeInsets.zero,
              minimumSize: const Size(44, 44),
              onPressed: openPost,
              child: _StatItem(
                icon: CupertinoIcons.chat_bubble,
                label: '${post.commentsCount ?? 0}',
              ),
            ),
            _StatItem(icon: CupertinoIcons.eye, label: '${post.watch ?? 0}'),
            CupertinoButton(
              padding: EdgeInsets.zero,
              minimumSize: const Size(44, 44),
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
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const SizedBox(height: 2),
          Text(
            title,
            style: context.mc.textBody.copyWith(
              fontWeight: FontWeight.w600,
              height: 1.35,
            ),
          ),
          if (excerpt != null) ...[
            const SizedBox(height: 2),
            Text(
              excerpt,
              style: context.mc.textBody.copyWith(height: 1.5),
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
          style: TextStyle(
            fontSize: 13,
            fontWeight: FontWeight.w500,
            color: resolvedColor,
          ),
        ),
      ],
    );
  }
}

class SimplePostCard extends StatelessWidget {
  const SimplePostCard({super.key, required this.post});

  final PostDto post;
  static const _shareService = ShareService();

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return McCard.elevated(
      padding: EdgeInsets.zero,
      onPressed: () => context.push(buildPostDetailLocation(post.id)),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  post.title?.trim().isNotEmpty == true
                      ? post.title!.trim()
                      : l10n.postUnnamed,
                  style: TextStyle(
                    fontSize: 17,
                    fontWeight: FontWeight.w700,
                    color: context.mc.foreground,
                  ),
                ),
                const SizedBox(height: 8),
                if (post.content?.trim().isNotEmpty == true)
                  Text(
                    post.content!.trim(),
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(
                      height: 1.5,
                      color: context.mc.secondaryLabel,
                    ),
                  )
                else if (post.images?.isNotEmpty == true)
                  PostImageGrid(
                    images: post.images!,
                    enableViewer: false,
                    compact: true,
                  ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
            decoration: BoxDecoration(
              border: Border(
                top: BorderSide(
                  color: context.mc.border.withValues(alpha: 0.3),
                ),
              ),
            ),
            child: Row(
              children: [
                _StatItem(
                  icon: CupertinoIcons.heart,
                  label: '${post.likes ?? 0}',
                  active: false,
                ),
                const SizedBox(width: 24),
                _StatItem(
                  icon: CupertinoIcons.eye,
                  label: '${post.watch ?? 0}',
                ),
                const SizedBox(width: 24),
                Text(
                  'IP属地: ${post.ipLocation?.isNotEmpty == true ? post.ipLocation! : '未知'}',
                  style: TextStyle(
                    fontSize: 12,
                    color: context.mc.secondaryLabel,
                  ),
                ),
                const Spacer(),
                CupertinoButton(
                  padding: EdgeInsets.zero,
                  minimumSize: Size.zero,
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
