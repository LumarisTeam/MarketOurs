import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../../../l10n/app_localizations.dart';
import '../../../components/app_avatar.dart';
import '../../../components/post_tag_pill.dart';
import '../../../components/post_image_grid.dart';
import '../../../models/post.dart';
import '../../../router/app_router.dart';
import '../../../utils/date_formatters.dart';

/// Section row with the post itself. It pads itself, so that the image strip can
/// scroll to the edges of the card.
class PostDetailHero extends StatelessWidget {
  const PostDetailHero({
    super.key,
    required this.post,
    this.onAuthorTap,
    this.isFollowingAuthor = false,
    this.isMe = false,
    this.onFollowToggle,
  });

  final PostDto post;
  final VoidCallback? onAuthorTap;
  final bool isFollowingAuthor;
  final bool isMe;
  final VoidCallback? onFollowToggle;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final meta = McTextStyles.footnote(context);

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (post.author != null) ...[
                  Row(
                    children: [
                      Expanded(
                        child: GestureDetector(
                          onTap: () {
                            if (post.userId != null &&
                                post.userId!.isNotEmpty) {
                              context.push(
                                buildPublicProfileLocation(post.userId!),
                              );
                            }
                          },
                          child: Row(
                            children: [
                              AppAvatar(
                                url: post.author?.avatar,
                                name: post.author?.name,
                                size: 40,
                              ),
                              const SizedBox(width: McSpacing.sm),
                              Expanded(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      post.author?.name ?? l10n.anonymousUser,
                                      style: McTextStyles.navTitle(context),
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                    ),
                                    Wrap(
                                      spacing: McSpacing.xs,
                                      children: [
                                        Text(
                                          formatEditedRelativeDateTime(
                                            post.createdAt,
                                            post.updatedAt,
                                            l10n: l10n,
                                            //editedLabel: AppLocalizations.of(context).editedLabel,
                                            /*
                                  editedLabel 默认值是硬编码 'Edited'：
                                  post_card.dart 和 post_detail_comment_widgets.dart 虽然传了 l10n 但没传 editedLabel，
                                  帖子被编辑后中文环境会显示"5天前 (Edited)"。
                                  建议这三处统一加上 editedLabel: l10n.editedLabel。
                                  防复发的根治改法：把 date_formatters.dart 里
                                  formatRelativeDateTime / formatEditedRelativeDateTime 的 AppLocalizations? l10n 改成必填参数
                                  （去掉 ? 和英文兜底），这样以后谁漏传直接编译报错，而不是悄悄显示英文。
                                   */
                                          ),
                                          style: meta,
                                        ),
                                        Text(
                                          'IP属地: ${post.ipLocation?.isNotEmpty == true ? post.ipLocation! : '未知'}',
                                          style: meta,
                                        ),
                                      ],
                                    ),
                                  ],
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                      const SizedBox(width: McSpacing.xs),
                      McButton.secondary(
                        onPressed: isMe ? onAuthorTap : onFollowToggle,
                        size: McButtonSize.small,
                        child: Text(
                          isMe
                              ? l10n.myProfile
                              : isFollowingAuthor
                              ? l10n.profileUnfollow
                              : l10n.profileFollow,
                          style: TextStyle(
                            color: isFollowingAuthor && !isMe
                                ? context.mc.secondaryLabel
                                : null,
                          ),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: McSpacing.md),
                ],
                Text(
                  post.title?.trim().isNotEmpty == true
                      ? post.title!.trim()
                      : l10n.postUnnamed,
                  style: McTextStyles.navTitle(context).copyWith(
                    fontSize: 20,
                    fontWeight: FontWeight.w700,
                    height: 1.35,
                  ),
                ),
                if (post.tag != null) ...[
                  const SizedBox(height: McSpacing.sm),
                  PostTagPill(tag: post.tag, emptyText: l10n.postCreateNoTag),
                ],
                if (post.content?.trim().isNotEmpty == true) ...[
                  const SizedBox(height: McSpacing.sm),
                  Text(post.content!.trim(), style: McTextStyles.body(context)),
                ],
              ],
            ),
          ),
          if (post.images?.isNotEmpty == true) ...[
            const SizedBox(height: McSpacing.md),
            PostImageGrid(
              images: post.images!,
              padding: const EdgeInsets.symmetric(horizontal: 16),
              heroTagPrefix: 'detail_${post.id}_',
            ),
          ],
        ],
      ),
    );
  }
}
