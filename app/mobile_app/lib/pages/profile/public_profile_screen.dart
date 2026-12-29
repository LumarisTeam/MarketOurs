import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/widget_previews.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/components/post_card.dart';

import '../../components/app_avatar.dart';
import '../../components/app_skeletons.dart';
import '../../components/auto_sized_page_view.dart';
import '../../models/post.dart';
import '../../models/user.dart';
import '../../models/teacher_comment.dart';
import '../../providers/auth_provider.dart';
import '../../providers/post_feed_provider.dart';
import '../../services/follow_service.dart';
import '../../services/user_service.dart';
import '../../services/teacher_comment_service.dart';
import '../../services/error_messages.dart';
import '../../components/report_sheet.dart';
import '../../components/teacher_comment_actions.dart';
import '../../models/report.dart';
import '../../utils/date_formatters.dart';

@Preview(name: 'Public Profile')
Widget previewPublicProfileScreen() {
  return const ProviderScope(
    child: PublicProfileScreen(userId: 'preview-user-id'),
  );
}

class PublicProfileScreen extends ConsumerStatefulWidget {
  const PublicProfileScreen({super.key, required this.userId});

  final String userId;

  @override
  ConsumerState<PublicProfileScreen> createState() =>
      _PublicProfileScreenState();
}

class _PublicProfileScreenState extends ConsumerState<PublicProfileScreen> {
  static const int _pageSize = 10;

  final _userService = UserService();
  final _followService = FollowService();
  final _teacherCommentService = TeacherCommentService();
  late final ScrollController _scrollController;
  late final PageController _tabPageController;
  int _contentTabIndex = 0;
  int _loadVersion = 0;
  PublicUserProfileDto? _profile;
  List<PostDto> _recentPosts = const [];
  List<TeacherCommentItem> _teacherComments = const [];
  bool _isLoading = true;
  String? _errorMessage;
  int _postsPageIndex = 1;
  bool _hasNextPage = false;
  bool _isLoadingMore = false;

  bool _isFollowing = false;
  bool _isBlocked = false;
  int _followerCount = 0;
  int _followingCount = 0;
  bool _followLoading = false;

  @override
  void initState() {
    super.initState();
    _scrollController = ScrollController()..addListener(_handleScroll);
    _tabPageController = PageController();
    _load();
  }

  @override
  void dispose() {
    _scrollController
      ..removeListener(_handleScroll)
      ..dispose();
    _tabPageController.dispose();
    super.dispose();
  }

  void _handleScroll() {
    if (!_scrollController.hasClients || _isLoadingMore || !_hasNextPage) {
      return;
    }

    final position = _scrollController.position;
    if (position.pixels >= position.maxScrollExtent - 240) {
      _loadMorePosts();
    }
  }

  @override
  void didUpdateWidget(covariant PublicProfileScreen oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.userId == widget.userId) {
      return;
    }

    if (_scrollController.hasClients) {
      _scrollController.jumpTo(0);
    }
    _load();
  }

  Future<void> _load() async {
    final requestVersion = ++_loadVersion;
    final requestUserId = widget.userId;

    setState(() {
      _isLoading = true;
      _errorMessage = null;
      _profile = null;
      _recentPosts = const [];
      _teacherComments = const [];
      _postsPageIndex = 1;
      _hasNextPage = false;
      _isLoadingMore = false;
    });

    try {
      final profileFuture = _userService.getPublicProfile(requestUserId);
      final postsFuture = ref
          .read(postServiceProvider)
          .getUserPosts(requestUserId, pageIndex: 1, pageSize: _pageSize);
      final commentsFuture = _teacherCommentService.getUserComments(
        requestUserId,
      );

      final profileResponse = await profileFuture;
      final postsResponse = await postsFuture;
      final commentsResponse = await commentsFuture;
      final profile = profileResponse.data;
      final postsPage = postsResponse.data;

      if (profile == null) {
        throw Exception('User not found');
      }

      if (!mounted ||
          requestVersion != _loadVersion ||
          requestUserId != widget.userId) {
        return;
      }

      setState(() {
        _profile = profile;
        _recentPosts = postsPage?.items ?? const <PostDto>[];
        _teacherComments =
            commentsResponse.data ?? const <TeacherCommentItem>[];
        _postsPageIndex = postsPage?.pageIndex ?? 1;
        _hasNextPage = postsPage?.hasNextPage ?? false;
        _followerCount = profile.followerCount;
        _followingCount = profile.followingCount;
        _isFollowing = profile.relationshipStatus?.isFollowing ?? false;
        _isBlocked = profile.relationshipStatus?.isBlocked ?? false;
      });
    } catch (error) {
      if (!mounted ||
          requestVersion != _loadVersion ||
          requestUserId != widget.userId) {
        return;
      }
      setState(() {
        _errorMessage = extractErrorFromException(error);
      });
    } finally {
      if (mounted &&
          requestVersion == _loadVersion &&
          requestUserId == widget.userId) {
        setState(() => _isLoading = false);
      }
    }
  }

  Future<void> _loadMorePosts() async {
    if (_isLoadingMore || !_hasNextPage) return;

    final requestVersion = _loadVersion;
    final requestUserId = widget.userId;

    setState(() => _isLoadingMore = true);
    try {
      final response = await ref
          .read(postServiceProvider)
          .getUserPosts(
            requestUserId,
            pageIndex: _postsPageIndex + 1,
            pageSize: _pageSize,
          );
      final page = response.data;
      if (!mounted ||
          page == null ||
          requestVersion != _loadVersion ||
          requestUserId != widget.userId) {
        return;
      }

      final existingIds = _recentPosts.map((post) => post.id).toSet();
      final nextItems = page.items
          .where((post) => !existingIds.contains(post.id))
          .toList();

      setState(() {
        _recentPosts = [..._recentPosts, ...nextItems];
        _postsPageIndex = page.pageIndex;
        _hasNextPage = page.hasNextPage;
      });
    } catch (_) {
      // Keep current posts and allow retry on next scroll.
    } finally {
      if (mounted &&
          requestVersion == _loadVersion &&
          requestUserId == widget.userId) {
        setState(() => _isLoadingMore = false);
      }
    }
  }

  Future<void> _handleToggleFollow() async {
    if (_followLoading) return;
    setState(() => _followLoading = true);
    try {
      final result = await _followService.toggleFollow(widget.userId);
      if (mounted && result.data != null) {
        setState(() {
          _isFollowing = result.data!.isFollowing;
          _followerCount = result.data!.followerCount;
        });
      }
    } catch (_) {}
    if (mounted) setState(() => _followLoading = false);
  }

  Future<void> _handleToggleBlock() async {
    if (_followLoading) return;
    setState(() => _followLoading = true);
    try {
      if (_isBlocked) {
        await _followService.unblockUser(widget.userId);
        if (mounted) setState(() => _isBlocked = false);
      } else {
        await _followService.blockUser(widget.userId);
        if (mounted) {
          setState(() {
            _isBlocked = true;
            _isFollowing = false;
          });
        }
      }
    } catch (_) {}
    if (mounted) setState(() => _followLoading = false);
  }

  Future<void> _reportUser() => showReportSheet(
    context,
    targetType: ReportTargetType.user,
    targetId: widget.userId,
  );

  Future<void> _reloadComments() async {
    try {
      final response = await _teacherCommentService.getUserComments(
        widget.userId,
      );
      if (mounted) {
        setState(() => _teacherComments = response.data ?? const []);
      }
    } catch (_) {}
  }

  Future<void> _editComment(TeacherCommentItem comment) =>
      showTeacherCommentEditDialog(
        context,
        _teacherCommentService,
        comment,
        onSaved: _reloadComments,
      );

  Future<void> _deleteComment(TeacherCommentItem comment) =>
      confirmDeleteTeacherComment(
        context,
        _teacherCommentService,
        comment,
        onDeleted: _reloadComments,
      );

  void _handleTabChanged(int? value) {
    if (value == null) return;
    setState(() => _contentTabIndex = value);
    _tabPageController.animateToPage(
      value,
      duration: const Duration(milliseconds: 250),
      curve: Curves.easeOutCubic,
    );
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider).asData?.value;
    final isMe = authState?.user?.id == widget.userId;

    final hasProfile = !_isLoading && _errorMessage == null && _profile != null;

    return McPageScaffold(
      title: AppLocalizations.of(context).profilePublicProfile,
      navigationBarStyle: McNavigationBarStyle.compact,
      scrollController: _scrollController,
      onRefresh: hasProfile ? _load : null,
      slivers: [
        AppSliverSkeletonGate(
          isLoading: _isLoading,
          skeletonSliverBuilder: (context) => PublicProfileSkeletonSliver(
            semanticLabel: AppLocalizations.of(context).postLoading,
          ),
          sliverBuilder: (context) {
            if (_errorMessage != null || _profile == null) {
              return McSliverCenter(
                child: McResponsiveCenter(
                  child: McEmpty.retry(
                    icon: CupertinoIcons.person_crop_circle_badge_exclam,
                    title: AppLocalizations.of(context).profileLoadFailed,
                    description:
                        _errorMessage ??
                        AppLocalizations.of(context).postUserNotFound,
                    onRetry: _load,
                    retryLabel: AppLocalizations.of(context).reload,
                    card: false,
                  ),
                ),
              );
            }

            return SliverToBoxAdapter(
              child: McResponsiveCenter(
                padding: McResponsive.sliverPagePadding(context),
                child: McTwoPane(
                  key: const ValueKey('public-profile-responsive-two-pane'),
                  secondaryFirstOnWide: true,
                  stackGap: McSpacing.xl,
                  secondary: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      _ProfileHero(profile: _profile!, isMe: isMe),
                      const SizedBox(height: McSpacing.sm),
                      _FollowStats(
                        followerCount: _followerCount,
                        followingCount: _followingCount,
                      ),
                      if (!isMe &&
                          ref
                                  .watch(authControllerProvider)
                                  .asData
                                  ?.value
                                  .user !=
                              null) ...[
                        const SizedBox(height: McSpacing.sm),
                        _FollowBlockButtons(
                          isFollowing: _isFollowing,
                          isBlocked: _isBlocked,
                          isLoading: _followLoading,
                          onToggleFollow: _handleToggleFollow,
                          onToggleBlock: _handleToggleBlock,
                          onReport: _reportUser,
                        ),
                      ],
                    ],
                  ),
                  primary: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      McSegmentedControl<int>(
                        groupValue: _contentTabIndex,
                        children: {
                          0: Text(
                            AppLocalizations.of(context).profileRecentPosts,
                          ),
                          1: Text(
                            AppLocalizations.of(context).teacherCommentsTitle,
                          ),
                        },
                        onValueChanged: _handleTabChanged,
                      ),
                      const SizedBox(height: McSpacing.sm),
                      AutoSizedPageView(
                        controller: _tabPageController,
                        onPageChanged: (index) =>
                            setState(() => _contentTabIndex = index),
                        children: [
                          _RecentPostsSection(
                            posts: _recentPosts,
                            isLoadingMore: _isLoadingMore,
                            hasNextPage: _hasNextPage,
                            isMe: isMe,
                          ),
                          _TeacherCommentsSection(
                            comments: _teacherComments,
                            isMe: isMe,
                            onEdit: _editComment,
                            onDelete: _deleteComment,
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
            );
          },
        ),
      ],
    );
  }
}

class _RecentPostsSection extends StatelessWidget {
  const _RecentPostsSection({
    required this.posts,
    required this.isLoadingMore,
    required this.hasNextPage,
    required this.isMe,
  });

  final List<PostDto> posts;
  final bool isLoadingMore;
  final bool hasNextPage;
  final bool isMe;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (isMe)
          Padding(
            padding: const EdgeInsets.fromLTRB(
              McSpacing.md,
              0,
              McSpacing.md,
              McSpacing.xs,
            ),
            child: Text(
              l10n.profileRecentPostsSubtitle,
              style: McTextStyles.footnote(context),
            ),
          ),
        if (posts.isEmpty)
          McEmpty.placeholder(
            icon: CupertinoIcons.doc_text,
            title: l10n.profileRecentPosts,
            description: l10n.profileNoPublicPosts,
            card: false,
          )
        else
          McSection(
            footer: hasNextPage || isLoadingMore
                ? null
                : Text(l10n.profileReachedEnd, textAlign: TextAlign.center),
            children: [for (final post in posts) SimplePostCard(post: post)],
          ),
        if (isLoadingMore)
          const AppDelayedReveal(
            child: Padding(
              padding: EdgeInsets.only(top: McSpacing.xs),
              child: McSection(children: [SimplePostCardSkeleton()]),
            ),
          ),
      ],
    );
  }
}

class _ProfileHero extends StatelessWidget {
  const _ProfileHero({required this.profile, required this.isMe});

  final PublicUserProfileDto profile;
  final bool isMe;

  @override
  Widget build(BuildContext context) {
    return McCard.elevated(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          AppAvatar(url: profile.avatar, name: profile.name, size: 72),
          const SizedBox(height: McSpacing.md),
          Text(
            profile.name?.trim().isNotEmpty == true
                ? profile.name!.trim()
                : AppLocalizations.of(context).profileNoNickname,
            style: McTextStyles.title(context),
          ),
          if (isMe) ...[
            const SizedBox(height: McSpacing.xs),
            McBadge.neutral(
              child: Text(AppLocalizations.of(context).profileThisIsYou),
            ),
          ],
          const SizedBox(height: McSpacing.xs),
          Text(
            profile.info?.trim().isNotEmpty == true
                ? profile.info!.trim()
                : AppLocalizations.of(context).profileOwnerLowkey,
            style: McTextStyles.subhead(context)
                .copyWith(color: context.mc.secondaryLabel),
          ),
          const SizedBox(height: McSpacing.sm),
          Text(
            '${AppLocalizations.of(context).profileJoinDate} '
            '${formatYmdDate(profile.createdAt).isEmpty ? AppLocalizations.of(context).profileUnknownDate : formatYmdDate(profile.createdAt)}',
            style: McTextStyles.footnote(context),
          ),
        ],
      ),
    );
  }
}

class _FollowStats extends StatelessWidget {
  const _FollowStats({
    required this.followerCount,
    required this.followingCount,
  });

  final int followerCount;
  final int followingCount;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Row(
      children: [
        Expanded(
          child: _StatCard(label: l10n.profileFollowers, count: followerCount),
        ),
        const SizedBox(width: McSpacing.sm),
        Expanded(
          child: _StatCard(label: l10n.profileFollowing, count: followingCount),
        ),
      ],
    );
  }
}

class _StatCard extends StatelessWidget {
  const _StatCard({required this.label, required this.count});

  final String label;
  final int count;

  @override
  Widget build(BuildContext context) {
    return McCard.elevated(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label, style: McTextStyles.footnote(context)),
          Text('$count', style: McTextStyles.sectionTitle(context)),
        ],
      ),
    );
  }
}

class _FollowBlockButtons extends StatelessWidget {
  const _FollowBlockButtons({
    required this.isFollowing,
    required this.isBlocked,
    required this.isLoading,
    required this.onToggleFollow,
    required this.onToggleBlock,
    required this.onReport,
  });

  final bool isFollowing;
  final bool isBlocked;
  final bool isLoading;
  final VoidCallback onToggleFollow;
  final VoidCallback onToggleBlock;
  final VoidCallback onReport;

  @override
  Widget build(BuildContext context) {
    const padding = EdgeInsets.symmetric(vertical: 12, horizontal: 8);
    final onFollowPressed = isLoading || isBlocked ? null : onToggleFollow;
    final blockColor = isBlocked && !isLoading ? context.mc.destructive : null;

    return Row(
      children: [
        Expanded(
          child: isFollowing
              ? McButton.secondary(
                  expand: true,
                  padding: padding,
                  onPressed: onFollowPressed,
                  icon: const Icon(CupertinoIcons.person_badge_minus),
                  child: _OneLineLabel(
                    AppLocalizations.of(context).profileUnfollow,
                  ),
                )
              : McButton.primary(
                  expand: true,
                  padding: padding,
                  onPressed: onFollowPressed,
                  icon: const Icon(CupertinoIcons.person_badge_plus),
                  child: _OneLineLabel(
                    AppLocalizations.of(context).profileFollowing,
                  ),
                ),
        ),
        const SizedBox(width: McSpacing.sm),
        Expanded(
          child: McButton.secondary(
            expand: true,
            padding: padding,
            onPressed: isLoading ? null : onToggleBlock,
            icon: Icon(
              isBlocked
                  ? CupertinoIcons.hand_raised_slash
                  : CupertinoIcons.hand_raised,
              color: blockColor,
            ),
            child: _OneLineLabel(
              isBlocked
                  ? AppLocalizations.of(context).profileUnblock
                  : AppLocalizations.of(context).profileBlock,
              color: blockColor,
            ),
          ),
        ),
        const SizedBox(width: McSpacing.xs),
        CupertinoButton(
          padding: const EdgeInsets.symmetric(vertical: 12, horizontal: 12),
          onPressed: isLoading ? null : onReport,
          child: Icon(
            CupertinoIcons.exclamationmark_triangle,
            color: context.mc.destructive,
          ),
        ),
      ],
    );
  }
}

/// Shrinks a long translation instead of breaking it inside a word.
class _OneLineLabel extends StatelessWidget {
  const _OneLineLabel(this.text, {this.color});

  final String text;
  final Color? color;

  @override
  Widget build(BuildContext context) {
    return FittedBox(
      fit: BoxFit.scaleDown,
      child: Text(text, maxLines: 1, style: TextStyle(color: color)),
    );
  }
}

class _TeacherCommentsSection extends StatelessWidget {
  const _TeacherCommentsSection({
    required this.comments,
    required this.isMe,
    required this.onEdit,
    required this.onDelete,
  });

  final List<TeacherCommentItem> comments;
  final bool isMe;
  final ValueChanged<TeacherCommentItem> onEdit;
  final ValueChanged<TeacherCommentItem> onDelete;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    if (comments.isEmpty) {
      return McEmpty.placeholder(
        icon: CupertinoIcons.book,
        title: l10n.teacherCommentsTitle,
        description: isMe
            ? l10n.teacherCommentsMineEmpty
            : l10n.teacherCommentsEmptyList,
        card: false,
      );
    }
    return McSection(
      children: [
        for (final comment in comments)
          _TeacherCommentRow(
            comment: comment,
            isMine: isMe,
            onEdit: () => onEdit(comment),
            onDelete: () => onDelete(comment),
          ),
      ],
    );
  }
}

class _TeacherCommentRow extends StatelessWidget {
  const _TeacherCommentRow({
    required this.comment,
    required this.isMine,
    required this.onEdit,
    required this.onDelete,
  });

  final TeacherCommentItem comment;
  final bool isMine;
  final VoidCallback onEdit;
  final VoidCallback onDelete;

  Future<void> _openActions(BuildContext context) async {
    final l10n = AppLocalizations.of(context);
    final action = await showMcActionSheet<String>(
      context: context,
      cancelText: l10n.cancel,
      options: [
        McActionSheetOption(
          value: 'edit',
          label: l10n.teacherCommentsEdit,
          icon: CupertinoIcons.pencil,
        ),
        McActionSheetOption(
          value: 'delete',
          label: l10n.teacherCommentsDelete,
          icon: CupertinoIcons.trash,
          isDestructive: true,
        ),
      ],
    );
    if (!context.mounted || action == null) return;
    switch (action) {
      case 'edit':
        onEdit();
      case 'delete':
        onDelete();
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final commentText = comment.comment?.trim().isNotEmpty == true
        ? comment.comment!.trim()
        : l10n.teacherCommentsNoComment;

    return Padding(
      padding: const EdgeInsets.all(McSpacing.md),
      child: McSeparatorAnchor(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    '${comment.teacherName} - ${comment.courseName}',
                    style: McTextStyles.navTitle(context),
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
                if (!comment.isReview) ...[
                  const SizedBox(width: McSpacing.xs),
                  McBadge.neutral(
                    child: Text(l10n.teacherCommentsStatusPending),
                  ),
                ],
                if (isMine) ...[
                  const SizedBox(width: McSpacing.xxs),
                  CupertinoButton(
                    padding: EdgeInsets.zero,
                    minimumSize: Size.zero,
                    onPressed: () => _openActions(context),
                    child: Icon(
                      CupertinoIcons.ellipsis,
                      size: 20,
                      color: context.mc.secondaryLabel,
                    ),
                  ),
                ],
              ],
            ),
            const SizedBox(height: McSpacing.xs),
            Text(commentText, style: McTextStyles.subhead(context)),
            const SizedBox(height: McSpacing.sm),
            Row(
              children: [
                TeacherCommentStarRating(value: comment.star),
                const SizedBox(width: McSpacing.sm),
                Flexible(
                  child: Text(
                    formatRelativeDateTime(comment.createdOn, l10n),
                    style: McTextStyles.footnote(context),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
