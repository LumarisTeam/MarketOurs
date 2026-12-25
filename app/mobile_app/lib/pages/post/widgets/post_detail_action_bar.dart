import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../../../l10n/app_localizations.dart';

/// Section row with the reactions of a post.
class PostDetailActionBar extends StatelessWidget {
  const PostDetailActionBar({
    super.key,
    required this.likes,
    required this.dislikes,
    required this.watch,
    required this.isWorking,
    required this.isLiked,
    required this.isDisliked,
    required this.onShare,
    required this.onLike,
    required this.onDislike,
  });

  final int likes;
  final int dislikes;
  final int watch;
  final bool isWorking;
  final bool isLiked;
  final bool isDisliked;
  final VoidCallback onShare;
  final VoidCallback onLike;
  final VoidCallback onDislike;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
      // The view count moves to a second line when large text needs the room.
      child: Wrap(
        alignment: WrapAlignment.spaceBetween,
        crossAxisAlignment: WrapCrossAlignment.center,
        spacing: McSpacing.sm,
        children: [
          Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              _ActionChip(
                icon: isLiked
                    ? CupertinoIcons.heart_fill
                    : CupertinoIcons.heart,
                label: '$likes',
                onTap: isWorking ? null : onLike,
                color: context.mc.pink,
                active: isLiked,
              ),
              const SizedBox(width: McSpacing.xs),
              _ActionChip(
                icon: isDisliked
                    ? CupertinoIcons.hand_thumbsdown_fill
                    : CupertinoIcons.hand_thumbsdown,
                label: '$dislikes',
                onTap: isWorking ? null : onDislike,
                color: context.mc.secondaryLabel,
                active: isDisliked,
              ),
            ],
          ),
          Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Flexible(
                child: Text(
                  AppLocalizations.of(context).postWatchCount(watch),
                  style: McTextStyles.footnote(context),
                ),
              ),
              const SizedBox(width: McSpacing.sm),
              CupertinoButton(
                padding: EdgeInsets.zero,
                minimumSize: Size.zero,
                onPressed: onShare,
                child: Icon(
                  CupertinoIcons.share,
                  size: 18,
                  color: context.mc.secondaryLabel,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _ActionChip extends StatelessWidget {
  const _ActionChip({
    required this.icon,
    required this.label,
    this.onTap,
    required this.color,
    this.active = false,
  });

  final IconData icon;
  final String label;
  final VoidCallback? onTap;
  final Color color;
  final bool active;

  @override
  Widget build(BuildContext context) {
    return CupertinoButton(
      padding: EdgeInsets.zero,
      onPressed: onTap,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
        decoration: BoxDecoration(
          color: active ? color.withValues(alpha: 0.1) : context.mc.secondary,
          borderRadius: BorderRadius.circular(McRadii.pill),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              icon,
              size: 18,
              color: active ? color : context.mc.secondaryLabel,
            ),
            const SizedBox(width: McSpacing.xs),
            Text(
              label,
              style: McTextStyles.muted(context).copyWith(
                fontWeight: FontWeight.w600,
                color: active ? color : context.mc.foreground,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
