import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../components/app_avatar.dart';
import '../../components/app_skeletons.dart';
import '../../components/auto_sized_page_view.dart';
import '../../models/user.dart';
import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../services/follow_service.dart';
import '../../services/error_messages.dart';
import '../../l10n/app_localizations.dart';

class FollowingScreen extends ConsumerStatefulWidget {
  const FollowingScreen({super.key, this.initialTab = 'following'});

  final String initialTab;

  @override
  ConsumerState<FollowingScreen> createState() => _FollowingScreenState();
}

class _FollowingScreenState extends ConsumerState<FollowingScreen> {
  final _followService = FollowService();
  late String _activeTab;
  late final PageController _tabPageController;
  List<UserSimpleDto> _followingList = [];
  List<UserSimpleDto> _blockedList = [];
  bool _isLoading = true;
  String? _actionLoadingId;

  @override
  void initState() {
    super.initState();
    _activeTab = widget.initialTab;
    _tabPageController = PageController(
      initialPage: widget.initialTab == 'blocked' ? 1 : 0,
    );
    _loadData();
  }

  @override
  void dispose() {
    _tabPageController.dispose();
    super.dispose();
  }

  Future<void> _loadData() async {
    final user = ref.read(authControllerProvider).asData?.value.user;
    if (user == null) {
      if (mounted) setState(() => _isLoading = false);
      return;
    }

    setState(() => _isLoading = true);
    try {
      final results = await Future.wait([
        _followService
            .getFollowing(user.id, pageIndex: 1, pageSize: 50)
            .then((res) => _parseUsers(res.data)),
        _followService
            .getBlocked(pageIndex: 1, pageSize: 50)
            .then((res) => _parseUsers(res.data)),
      ]);
      if (mounted) {
        setState(() {
          _followingList = results[0];
          _blockedList = results[1];
        });
      }
    } catch (error) {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: extractErrorFromException(error),
        );
      }
    }
    if (mounted) setState(() => _isLoading = false);
  }

  List<UserSimpleDto> _parseUsers(dynamic data) {
    if (data is! Map<String, dynamic>) {
      return const [];
    }

    return (data['items'] as List?)
            ?.map((e) => UserSimpleDto.fromJson(e as Map<String, dynamic>))
            .toList() ??
        const [];
  }

  Future<void> _handleUnfollow(String userId) async {
    setState(() => _actionLoadingId = userId);
    try {
      await _followService.toggleFollow(userId);
      if (mounted) {
        setState(() {
          _followingList.removeWhere((u) => u.id == userId);
        });
      }
    } catch (error) {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: extractErrorFromException(error),
        );
      }
    }
    if (mounted) setState(() => _actionLoadingId = null);
  }

  Future<void> _handleUnblock(String userId) async {
    setState(() => _actionLoadingId = userId);
    try {
      await _followService.unblockUser(userId);
      if (mounted) {
        setState(() {
          _blockedList.removeWhere((u) => u.id == userId);
        });
      }
    } catch (error) {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: extractErrorFromException(error),
        );
      }
    }
    if (mounted) setState(() => _actionLoadingId = null);
  }

  void _handleTabChanged(String? v) {
    if (v != null && v != _activeTab) {
      setState(() => _activeTab = v);
      _tabPageController.animateToPage(
        v == 'following' ? 0 : 1,
        duration: const Duration(milliseconds: 250),
        curve: Curves.easeOutCubic,
      );
    }
  }

  Widget _buildListPage(List<UserSimpleDto> list, bool isBlocked) {
    return AppSkeletonGate(
      isLoading: _isLoading,
      skeletonBuilder: (context) => Semantics(
        label: AppLocalizations.of(context).postLoading,
        child: const SectionListSkeleton(
          itemCount: 5,
          hasLeading: true,
          leadingSize: 44,
          leadingIsCircle: true,
          hasTrailing: true,
          trailingWidth: 64,
          trailingHeight: 28,
          trailingRadius: 14,
          lines: 1,
        ),
      ),
      childBuilder: (context) => list.isEmpty
          ? McEmpty.placeholder(
              icon: isBlocked
                  ? CupertinoIcons.hand_raised
                  : CupertinoIcons.person_2,
              title: isBlocked
                  ? AppLocalizations.of(context).profileBlockListEmptyDesc
                  : AppLocalizations.of(context).profileNoFollows,
              description: isBlocked
                  ? AppLocalizations.of(context).profileBlockListEmptyDesc
                  : AppLocalizations.of(context).profileFollowingEmptyDesc,
              card: false,
            )
          : McSection(
              children: [
                for (final user in list)
                  _UserTile(
                    user: user,
                    isBlocked: isBlocked,
                    isLoading: _actionLoadingId == user.id,
                    onAction: () => isBlocked
                        ? _handleUnblock(user.id!)
                        : _handleUnfollow(user.id!),
                    onTap: () =>
                        context.push(buildPublicProfileLocation(user.id!)),
                  ),
              ],
            ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return McPageScaffold(
      title: AppLocalizations.of(context).profileSocial,
      navigationBarStyle: McNavigationBarStyle.compact,
      onRefresh: _loadData,
      slivers: [
        SliverToBoxAdapter(
          child: McResponsiveCenter(
            padding: McResponsive.sliverPagePadding(context),
            child: Column(
              children: [
                McSegmentedControl<String>(
                  groupValue: _activeTab,
                  children: {
                    'following': Text(
                      AppLocalizations.of(context).profileFollowing,
                    ),
                    'blocked': Text(AppLocalizations.of(context).profileBlock),
                  },
                  onValueChanged: _handleTabChanged,
                ),
                const SizedBox(height: McSpacing.sm),
                AutoSizedPageView(
                  controller: _tabPageController,
                  onPageChanged: (index) => setState(
                    () => _activeTab = index == 0 ? 'following' : 'blocked',
                  ),
                  children: [
                    _buildListPage(_followingList, false),
                    _buildListPage(_blockedList, true),
                  ],
                ),
              ],
            ),
          ),
        ),
      ],
    );
  }
}

class _UserTile extends StatelessWidget {
  const _UserTile({
    required this.user,
    required this.isBlocked,
    required this.isLoading,
    required this.onAction,
    required this.onTap,
  });

  final UserSimpleDto user;
  final bool isBlocked;
  final bool isLoading;
  final VoidCallback onAction;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final action = McButton.secondary(
      size: McButtonSize.small,
      loading: isLoading,
      onPressed: onAction,
      child: isBlocked
          ? Text(
              AppLocalizations.of(context).profileUnblockLabel,
              style: TextStyle(color: context.mc.destructive),
            )
          : Text(AppLocalizations.of(context).profileUnfollowLabel),
    );
    // Beside the name, a large label would leave no room for it on a phone.
    final stacked = MediaQuery.textScalerOf(context).scale(14) > 20;

    return McListTile(
      onTap: onTap,
      leading: AppAvatar(url: user.avatar, name: user.name, size: 44),
      title: Text(
        user.name?.isNotEmpty == true
            ? user.name!
            : AppLocalizations.of(context).profileNoNickname,
        maxLines: 1,
        overflow: TextOverflow.ellipsis,
      ),
      subtitle: stacked ? action : null,
      trailing: stacked ? null : action,
    );
  }
}
