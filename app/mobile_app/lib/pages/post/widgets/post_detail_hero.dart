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
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (post.author != null)
          Padding(
            padding: const EdgeInsets.only(bottom: 16),
            child: Row(
              children: [
                Expanded(
                  child: GestureDetector(
                    onTap: () {
                      if (post.userId != null && post.userId!.isNotEmpty) {
                        context.push(buildPublicProfileLocation(post.userId!));
                      }
                    },
                    child: Row(
                      children: [
                        AppAvatar(
                          url: post.author?.avatar,
                          name: post.author?.name,
                          size: 40,
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Flexible(
                                    child: Text(
                                      post.author?.name ??
                                          AppLocalizations.of(context)
                                              .anonymousUser,
                                      style: const TextStyle(
                                        fontSize: 16,
                                        fontWeight: FontWeight.w700,
                                      ),
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                    ),
                                  ),
                                  const SizedBox(width: 8),
                                  Text(
                                    'IP属地: ${post.ipLocation?.isNotEmpty == true ? post.ipLocation! : '未知'}',
                                    style: TextStyle(
                                      fontSize: 12,
                                      color: context.mc.secondaryLabel,
                                    ),
                                  ),
                                ],
                              ),
                              Text(
                                formatEditedRelativeDateTime(
                                  post.createdAt,
                                  post.updatedAt,
                                  l10n: AppLocalizations.of(context),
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
                                style: TextStyle(
                                  fontSize: 12,
                                  color: context.mc.secondaryLabel,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
                McButton.secondary(
                  onPressed: isMe ? onAuthorTap : onFollowToggle,
                  padding: const EdgeInsets.symmetric(
                    horizontal: 16,
                    vertical: 6,
                  ),
                  child: Text(
                    isMe
                        ? AppLocalizations.of(context).myProfile
                        : isFollowingAuthor
                        ? AppLocalizations.of(context).profileUnfollow
                        : AppLocalizations.of(context).profileFollow,
                    style: TextStyle(
                      fontSize: 13,
                      color: isFollowingAuthor && !isMe
                          ? context.mc.secondaryLabel
                          : null,
                    ),
                  ),
                ),
              ],
            ),
          ),
        Text(
          post.title?.trim().isNotEmpty == true
              ? post.title!.trim()
              : AppLocalizations.of(context).postUnnamed,
          style: TextStyle(
            fontSize: 22,
            height: 1.3,
            fontWeight: FontWeight.w700,
            color: context.mc.foreground,
          ),
        ),
        if (post.tag != null) ...[
          const SizedBox(height: 12),
          PostTagPill(
            tag: post.tag,
            emptyText: AppLocalizations.of(context).postCreateNoTag,
          ),
        ],
        const SizedBox(height: 16),
        if (post.content?.trim().isNotEmpty == true)
          Text(
            post.content!.trim(),
            style: TextStyle(
              fontSize: 17,
              height: 1.6,
              color: context.mc.foreground.withValues(alpha: 0.9),
            ),
          ),
        if (post.images?.isNotEmpty == true) ...[
          const SizedBox(height: 20),
          PostImageGrid(
            images: post.images!,
            heroTagPrefix: 'detail_${post.id}_',
          ),
        ],
      ],
    );
  }
}
