import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../../../l10n/app_localizations.dart';
import '../../../components/app_avatar.dart';
import '../../../components/app_network_image.dart';
import '../../../models/comment.dart';
import '../../../utils/date_formatters.dart';
import '../image_viewer_screen.dart';

const int postDetailMaxCommentImages = 3;

/// Section row with a comment and, indented to its text, the replies.
class PostDetailCommentThread extends StatelessWidget {
  const PostDetailCommentThread({
    super.key,
    required this.comment,
    required this.currentUserId,
    required this.onAuthorTapForUser,
    required this.onReply,
    required this.onEdit,
    required this.onDelete,
    this.onReport,
    required this.onLike,
    required this.onDislike,
    required this.onReplyChild,
    required this.onEditChild,
    required this.onDeleteChild,
    required this.onLikeChild,
    required this.onDislikeChild,
    required this.likedComments,
    required this.dislikedComments,
  });

  final CommentDto comment;
  final String? currentUserId;
  final ValueChanged<String> onAuthorTapForUser;
  final VoidCallback onReply;
  final VoidCallback? onEdit;
  final VoidCallback? onDelete;
  final ValueChanged<CommentDto>? onReport;
  final VoidCallback onLike;
  final VoidCallback onDislike;
  final ValueChanged<CommentDto> onReplyChild;
  final ValueChanged<CommentDto>? onEditChild;
  final ValueChanged<CommentDto>? onDeleteChild;
  final ValueChanged<CommentDto> onLikeChild;
  final ValueChanged<CommentDto> onDislikeChild;
  final Set<String> likedComments;
  final Set<String> dislikedComments;

  @override
  Widget build(BuildContext context) {
    final flatReplies = _flattenReplies(comment);
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          _CommentCard(
            comment: comment,
            onAuthorTap: comment.userId == null
                ? null
                : () => onAuthorTapForUser(comment.userId!),
            onReply: onReply,
            onEdit: onEdit,
            onDelete: onDelete,
            onReport: onReport == null ? null : () => onReport!(comment),
            onLike: onLike,
            onDislike: onDislike,
            isLiked: likedComments.contains(comment.id),
            isDisliked: dislikedComments.contains(comment.id),
          ),
          for (final flat in flatReplies)
            Padding(
              padding: const EdgeInsets.only(
                left: _CommentCard.textIndent,
                top: McSpacing.md,
              ),
              child: _CommentCard(
                comment: flat.comment,
                isReply: true,
                replyToName: flat.replyTo?.author?.name,
                onAuthorTap: flat.comment.userId == null
                    ? null
                    : () => onAuthorTapForUser(flat.comment.userId!),
                onReply: () => onReplyChild(flat.comment),
                onEdit: currentUserId == flat.comment.userId
                    ? () => onEditChild?.call(flat.comment)
                    : null,
                onDelete: currentUserId == flat.comment.userId
                    ? () => onDeleteChild?.call(flat.comment)
                    : null,
                onReport:
                    currentUserId != null &&
                        currentUserId != flat.comment.userId &&
                        onReport != null
                    ? () => onReport!(flat.comment)
                    : null,
                onLike: () => onLikeChild(flat.comment),
                onDislike: () => onDislikeChild(flat.comment),
                isLiked: likedComments.contains(flat.comment.id),
                isDisliked: dislikedComments.contains(flat.comment.id),
              ),
            ),
        ],
      ),
    );
  }
}

class _FlatReply {
  const _FlatReply({required this.comment, this.replyTo});

  final CommentDto comment;
  final CommentDto? replyTo;
}

List<_FlatReply> _flattenReplies(CommentDto root) {
  final out = <_FlatReply>[];

  void walk(List<CommentDto>? nodes, CommentDto parent, bool parentIsRoot) {
    if (nodes == null) return;
    for (final child in nodes) {
      out.add(
        _FlatReply(comment: child, replyTo: parentIsRoot ? null : parent),
      );
      walk(child.repliedComments, child, false);
    }
  }

  walk(root.repliedComments, root, true);
  out.sort((a, b) {
    final at = a.comment.createdAt;
    final bt = b.comment.createdAt;
    if (at == null || bt == null) return 0;
    return at.compareTo(bt);
  });
  return out;
}

class _CommentCard extends StatelessWidget {
  const _CommentCard({
    required this.comment,
    this.onAuthorTap,
    required this.onReply,
    this.onEdit,
    this.onDelete,
    this.onReport,
    required this.onLike,
    required this.onDislike,
    this.isLiked = false,
    this.isDisliked = false,
    this.isReply = false,
    this.replyToName,
  });

  static const double _avatarSize = 32;

  /// Where the text of a top-level comment starts.
  static const double textIndent = _avatarSize + McSpacing.sm;

  final CommentDto comment;
  final VoidCallback? onAuthorTap;
  final VoidCallback onReply;
  final VoidCallback? onEdit;
  final VoidCallback? onDelete;
  final VoidCallback? onReport;
  final VoidCallback onLike;
  final VoidCallback onDislike;
  final bool isLiked;
  final bool isDisliked;
  final bool isReply;
  final String? replyToName;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final meta = McTextStyles.footnote(context);

    return GestureDetector(
      behavior: HitTestBehavior.translucent,
      onTap: onReply,
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          AppAvatar(
            url: comment.author?.avatar,
            name: comment.author?.name,
            size: isReply ? 24 : _avatarSize,
          ),
          SizedBox(width: isReply ? McSpacing.xs : McSpacing.sm),
          Expanded(
            child: McSeparatorAnchor(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Expanded(
                        child: Text(
                          comment.author?.name ?? l10n.anonymousUser,
                          style: McTextStyles.subhead(context)
                              .copyWith(fontWeight: FontWeight.w600),
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                      const SizedBox(width: McSpacing.xs),
                      _CommentActionIcon(
                        icon: isLiked
                            ? CupertinoIcons.heart_fill
                            : CupertinoIcons.heart,
                        label: '${comment.likes ?? 0}',
                        onTap: onLike,
                        active: isLiked,
                        activeColor: context.mc.pink,
                      ),
                    ],
                  ),
                  Wrap(
                    spacing: McSpacing.xs,
                    children: [
                      Text(
                        formatEditedRelativeDateTime(
                          comment.createdAt,
                          comment.updatedAt,
                          l10n: l10n,
                        ),
                        style: meta,
                      ),
                      Text(
                        'IP属地: ${comment.ipLocation?.isNotEmpty == true ? comment.ipLocation! : '未知'}',
                        style: meta,
                      ),
                    ],
                  ),
                  const SizedBox(height: McSpacing.xxs),
                  Text.rich(
                    TextSpan(
                      children: [
                        if (replyToName != null && replyToName!.isNotEmpty)
                          TextSpan(
                            text: '@$replyToName ',
                            style: TextStyle(
                              fontWeight: FontWeight.w600,
                              color: context.mc.primary,
                            ),
                          ),
                        TextSpan(text: comment.content ?? ''),
                      ],
                    ),
                    style: McTextStyles.subhead(context),
                  ),
                  CommentImageGrid(images: comment.images ?? const []),
                  const SizedBox(height: McSpacing.xs),
                  Row(
                    children: [
                      Expanded(
                        child: Wrap(
                          spacing: McSpacing.md,
                          runSpacing: McSpacing.xxs,
                          children: [
                            if (onEdit != null)
                              _TextAction(
                                label: l10n.editPostAction,
                                onTap: onEdit!,
                              ),
                            if (onDelete != null)
                              _TextAction(
                                label: l10n.deletePostAction,
                                onTap: onDelete!,
                                destructive: true,
                              ),
                            if (onReport != null)
                              _TextAction(
                                label: '举报',
                                onTap: onReport!,
                                destructive: true,
                              ),
                          ],
                        ),
                      ),
                      _CommentActionIcon(
                        icon: isDisliked
                            ? CupertinoIcons.hand_thumbsdown_fill
                            : CupertinoIcons.hand_thumbsdown,
                        onTap: onDislike,
                        active: isDisliked,
                      ),
                    ],
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class CommentImageGrid extends StatelessWidget {
  const CommentImageGrid({super.key, required this.images});

  final List<String> images;

  @override
  Widget build(BuildContext context) {
    if (images.isEmpty) return const SizedBox.shrink();

    final previewSize = images.length == 1 ? 132.0 : 82.0;
    return Padding(
      padding: const EdgeInsets.only(top: McSpacing.xs),
      child: Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          for (
            var i = 0;
            i < images.length && i < postDetailMaxCommentImages;
            i++
          )
            GestureDetector(
              onTap: () {
                Navigator.of(context).push(
                  CupertinoPageRoute<void>(
                    builder: (_) =>
                        ImageViewerScreen(images: images, initialIndex: i),
                  ),
                );
              },
              child: Hero(
                tag: 'image_${images[i]}',
                child: ClipRRect(
                  borderRadius: BorderRadius.circular(McRadii.md),
                  child: ColoredBox(
                    color: context.mc.secondary,
                    child: AppNetworkImage(
                      url: images[i],
                      width: previewSize,
                      height: previewSize,
                      fit: BoxFit.cover,
                    ),
                  ),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class _CommentActionIcon extends StatelessWidget {
  const _CommentActionIcon({
    required this.icon,
    this.label,
    required this.onTap,
    this.active = false,
    this.activeColor,
  });

  final IconData icon;
  final String? label;
  final VoidCallback onTap;
  final bool active;
  final Color? activeColor;

  @override
  Widget build(BuildContext context) {
    final color = active
        ? (activeColor ?? context.mc.primary)
        : context.mc.secondaryLabel;

    return CupertinoButton(
      padding: EdgeInsets.zero,
      minimumSize: Size.zero,
      onPressed: onTap,
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 16, color: color),
          if (label != null) ...[
            const SizedBox(width: 4),
            Text(
              label!,
              style: McTextStyles.label(context).copyWith(color: color),
            ),
          ],
        ],
      ),
    );
  }
}

class _TextAction extends StatelessWidget {
  const _TextAction({
    required this.label,
    required this.onTap,
    this.destructive = false,
  });

  final String label;
  final VoidCallback onTap;
  final bool destructive;

  @override
  Widget build(BuildContext context) {
    return McButton.ghost(
      padding: EdgeInsets.zero,
      onPressed: onTap,
      child: Text(
        label,
        style: McTextStyles.footnote(context).copyWith(
          fontWeight: FontWeight.w600,
          color: destructive ? context.mc.destructive : null,
        ),
      ),
    );
  }
}
