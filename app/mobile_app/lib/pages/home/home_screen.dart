import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton;

import '../../components/app_skeletons.dart';
import '../../components/hot_post_list.dart';
import '../../components/pending_post_banner.dart';
import '../../components/post_feed_list.dart';
import '../../l10n/app_localizations.dart';
import '../../models/post.dart';
import '../../providers/auth_provider.dart';
import '../../providers/home_tab_provider.dart';
import '../../providers/post_feed_provider.dart';
import '../../router/app_router.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../services/error_messages.dart';
import 'widgets/home_tab_bar.dart';

/// Home page with Zhihu-style top tabs: 最新, 热榜 and one tab per active tag.
///
/// The three former pages (home feed, hot list and tag page) are rendered
/// inside a single scroll view; the selected tab lives in
/// [homeTabControllerProvider] so tag pills and notifications can jump here.
class HomeScreen extends ConsumerStatefulWidget {
  const HomeScreen({super.key});

  @override
  ConsumerState<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends ConsumerState<HomeScreen> {
  static const double _searchPinThreshold = 40;

  late final ScrollController _scrollController;
  final _searchController = TextEditingController();
  final ValueNotifier<bool> _showSearchInAppBar = ValueNotifier<bool>(false);
  final Map<String, double> _scrollOffsets = {};
  late String _activeTabKey;

  @override
  void initState() {
    super.initState();
    _scrollController = ScrollController()..addListener(_handleScroll);

    final selected = ref.read(homeTabControllerProvider).selected;
    _activeTabKey = selected.key;
    _setSearchText(_keywordFor(selected));
  }

  @override
  void dispose() {
    _showSearchInAppBar.dispose();
    _searchController.dispose();
    _scrollController
      ..removeListener(_handleScroll)
      ..dispose();
    super.dispose();
  }

  HomeTab get _selectedTab => ref.read(homeTabControllerProvider).selected;

  String _keywordFor(HomeTab tab) {
    return switch (tab.kind) {
      HomeTabKind.latest =>
        ref.read(homeFeedProvider).asData?.value.keyword ?? '',
      HomeTabKind.hot => '',
      HomeTabKind.tag => switch (tab.tagId) {
        final tagId? =>
          ref.read(tagFeedProvider(tagId)).asData?.value.keyword ?? '',
        null => '',
      },
    };
  }

  void _setSearchText(String text) {
    if (_searchController.text == text) return;
    _searchController.value = TextEditingValue(
      text: text,
      selection: TextSelection.collapsed(offset: text.length),
    );
  }

  void _handleSelectionChanged(HomeTab next) {
    if (_scrollController.hasClients) {
      _scrollOffsets[_activeTabKey] = _scrollController.offset;
    }
    _activeTabKey = next.key;
    _setSearchText(_keywordFor(next));
    if (next.isHot) {
      _showSearchInAppBar.value = false;
    }

    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || !_scrollController.hasClients) return;
      final savedOffset = _scrollOffsets[next.key] ?? 0;
      final target = savedOffset.clamp(
        0.0,
        _scrollController.position.maxScrollExtent,
      );
      if ((_scrollController.offset - target).abs() > 0.5) {
        _scrollController.jumpTo(target);
      }
      _showSearchInAppBar.value = !next.isHot && target > _searchPinThreshold;
    });
  }

  void _handleScroll() {
    if (!_scrollController.hasClients) return;

    final position = _scrollController.position;
    final tab = _selectedTab;
    final shouldShowInAppBar =
        !tab.isHot && position.pixels > _searchPinThreshold;
    if (_showSearchInAppBar.value != shouldShowInAppBar) {
      _showSearchInAppBar.value = shouldShowInAppBar;
    }

    if (position.pixels < position.maxScrollExtent - 480) return;

    switch (tab.kind) {
      case HomeTabKind.latest:
        unawaited(ref.read(homeFeedProvider.notifier).loadMore());
      case HomeTabKind.tag:
        final tagId = tab.tagId;
        if (tagId != null) {
          unawaited(ref.read(tagFeedProvider(tagId).notifier).loadMore());
        }
      case HomeTabKind.hot:
        break;
    }
  }

  Future<void> _refreshActiveTab() async {
    final tab = _selectedTab;
    switch (tab.kind) {
      case HomeTabKind.latest:
        await ref.read(homeFeedProvider.notifier).refresh();
      case HomeTabKind.hot:
        await ref.read(hotFeedProvider.notifier).refresh();
      case HomeTabKind.tag:
        final tagId = tab.tagId;
        if (tagId != null) {
          await ref.read(tagFeedProvider(tagId).notifier).refresh();
        }
    }
  }

  void _submitSearch(String value) {
    final keyword = value.trim();
    final tab = _selectedTab;
    switch (tab.kind) {
      case HomeTabKind.latest:
        unawaited(ref.read(homeFeedProvider.notifier).search(keyword));
      case HomeTabKind.tag:
        final tagId = tab.tagId;
        if (tagId != null) {
          unawaited(ref.read(tagFeedProvider(tagId).notifier).search(keyword));
        }
      case HomeTabKind.hot:
        break;
    }
  }

  void _handleSearchChanged(String value) {
    if (value.trim().isNotEmpty) return;

    final tab = _selectedTab;
    if (_keywordFor(tab).isEmpty) return;

    switch (tab.kind) {
      case HomeTabKind.latest:
        unawaited(ref.read(homeFeedProvider.notifier).clearSearch());
      case HomeTabKind.tag:
        final tagId = tab.tagId;
        if (tagId != null) {
          unawaited(ref.read(tagFeedProvider(tagId).notifier).clearSearch());
        }
      case HomeTabKind.hot:
        break;
    }
  }

  List<HomeTab> _buildTabs(List<PostTagDto> tags, HomeTabState selection) {
    final tagNamesById = <String, String?>{};
    for (final tag in tags) {
      tagNamesById[tag.id] = tag.name?.trim();
    }
    // Keep tabs opened from a post tag pill even when the tag list has not
    // loaded yet (or no longer contains that tag).
    for (final extra in selection.extraTags) {
      final tagId = extra.tagId;
      if (tagId == null) continue;
      tagNamesById.putIfAbsent(tagId, () => extra.tagName?.trim());
    }

    final tagTabs = [
      for (final entry in tagNamesById.entries)
        HomeTab.tag(tagId: entry.key, tagName: entry.value),
    ]..sort((a, b) => (a.tagName ?? '').compareTo(b.tagName ?? ''));

    final hotList =
        ref.watch(currentSchoolProvider).asData?.value.hotList ??
        SchoolScope.instance.slug == legacySchoolSlug;
    return [
      const HomeTab.latest(),
      if (hotList) const HomeTab.hot(),
      ...tagTabs,
    ];
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<HomeTabState>(homeTabControllerProvider, (previous, next) {
      if (previous?.selected.key != next.selected.key) {
        _handleSelectionChanged(next.selected);
      }
    });
    ref.listen<NavigationRefreshEvent?>(navigationRefreshTargetProvider, (
      previous,
      next,
    ) {
      if (next != null &&
          next.index == 0 &&
          next.sequence != previous?.sequence) {
        unawaited(_refreshActiveTab());
      }
    });

    final l10n = AppLocalizations.of(context);
    final selection = ref.watch(homeTabControllerProvider);
    final selected = selection.selected;
    final tagsAsync = ref.watch(postTagsProvider);
    final tabs = _buildTabs(
      tagsAsync.asData?.value ?? const <PostTagDto>[],
      selection,
    );
    final authState = ref.watch(authControllerProvider).asData?.value;
    final isAuthenticated = authState?.status == AuthStatus.authenticated;

    return McPageScaffold(
      navigationBarStyle: McNavigationBarStyle.compact,
      title: l10n.tabHome,
      titleWidget: ValueListenableBuilder<bool>(
        valueListenable: _showSearchInAppBar,
        builder: (context, showSearch, _) {
          final pinned = showSearch && !selected.isHot;
          return AnimatedSwitcher(
            duration: McMotion.reduceMotionOf(context)
                ? Duration.zero
                : const Duration(milliseconds: 200),
            switchInCurve: Curves.easeOutCubic,
            switchOutCurve: Curves.easeInCubic,
            child: pinned
                ? McSearchField(
                    key: const ValueKey('home-appbar-search-field'),
                    controller: _searchController,
                    placeholder: selected.isTag
                        ? l10n.tagSearchPlaceholder
                        : l10n.homeSearchPlaceholder,
                    onSubmitted: _submitSearch,
                    onChanged: _handleSearchChanged,
                  )
                : Text(
                    l10n.tabHome,
                    key: const ValueKey('home-appbar-title'),
                    style: McAppBar.titleStyle,
                  ),
          );
        },
      ),
      scrollController: _scrollController,
      onRefresh: _refreshActiveTab,
      trailing: IconButton(
        tooltip: l10n.postCreate,
        color: context.mc.primary,
        icon: const Icon(CupertinoIcons.plus),
        onPressed: () {
          if (isAuthenticated) {
            context.push(AppRoutePaths.createPost);
          } else {
            context.go(AppRoutePaths.login);
          }
        },
      ),
      bottom: HomeTabBarSlot(
        child: HomeTabBar(
          key: const ValueKey('home-tab-bar'),
          tabs: tabs,
          selectedKey: selected.key,
          isLoadingTags: tagsAsync.isLoading && !tagsAsync.hasValue,
          hasTagError: tagsAsync.hasError,
          onRetryTags: () => ref.invalidate(postTagsProvider),
          onSelected: (tab) =>
              ref.read(homeTabControllerProvider.notifier).select(tab),
        ),
      ),
      slivers: [
        if (!selected.isHot)
          SliverToBoxAdapter(
            child: McResponsiveCenter(
              padding: McResponsive.sliverPagePadding(
                context,
                top: McSpacing.sm,
                bottom: McSpacing.sm,
              ),
              child: McSearchField(
                key: const ValueKey('home-responsive-search-field'),
                controller: _searchController,
                placeholder: selected.isTag
                    ? l10n.tagSearchPlaceholder
                    : l10n.homeSearchPlaceholder,
                onSubmitted: _submitSearch,
                onChanged: _handleSearchChanged,
              ),
            ),
          ),
        if (!selected.isHot)
          PendingPostBannerSliver(
            tagId: selected.isTag ? selected.tagId : null,
          ),
        ..._buildFeedSlivers(context, selected),
      ],
    );
  }

  List<Widget> _buildFeedSlivers(BuildContext context, HomeTab selected) {
    switch (selected.kind) {
      case HomeTabKind.latest:
        final feedAsync = ref.watch(homeFeedProvider);
        final data = feedAsync.asData?.value;
        final isLoading =
            feedAsync.isLoading ||
            (data != null && data.posts.isEmpty && data.isRefreshing);
        return [
          AppSliverSkeletonGate(
            key: ValueKey('home-feed-gate-${selected.key}'),
            isLoading: isLoading,
            skeletonSliverBuilder: _loadingSliver,
            sliverBuilder: (context) => feedAsync.when(
              data: (state) => SliverMainAxisGroup(
                slivers: _buildPostListSlivers(
                  context,
                  state: state,
                  isTagTab: false,
                  emptyIcon: state.keyword.isEmpty
                      ? CupertinoIcons.news
                      : CupertinoIcons.search,
                  emptyTitle: state.keyword.isEmpty
                      ? AppLocalizations.of(context).homeEmpty
                      : AppLocalizations.of(context).homeNoSearchResults,
                  emptyDescription: state.keyword.isEmpty
                      ? AppLocalizations.of(context).waitFirstPoster
                      : AppLocalizations.of(context).tryDifferentKeyword,
                ),
              ),
              loading: () => const SliverToBoxAdapter(child: SizedBox.shrink()),
              error: (error, _) => _errorSliver(
                context,
                message: extractErrorFromException(error),
                onRetry: () => ref.read(homeFeedProvider.notifier).refresh(),
              ),
            ),
          ),
        ];

      case HomeTabKind.hot:
        final feedAsync = ref.watch(hotFeedProvider);
        return [
          AppSliverSkeletonGate(
            key: ValueKey('home-feed-gate-${selected.key}'),
            isLoading: feedAsync.isLoading,
            skeletonSliverBuilder: (context) =>
                _loadingSliver(context, showSubtitle: true),
            sliverBuilder: (context) => feedAsync.when(
              data: (state) => state.posts.isEmpty
                  ? _emptySliver(
                      icon: CupertinoIcons.flame,
                      title: AppLocalizations.of(context).hotListEmpty,
                      description: AppLocalizations.of(context).hotListEmptyDesc,
                    )
                  : SliverMainAxisGroup(
                      slivers: [
                        const SliverToBoxAdapter(
                          child: SizedBox(height: McSpacing.sm),
                        ),
                        HotPostList(posts: state.posts),
                      ],
                    ),
              loading: () => const SliverToBoxAdapter(child: SizedBox.shrink()),
              error: (error, _) => _errorSliver(
                context,
                message: extractErrorFromException(error),
                onRetry: () => ref.read(hotFeedProvider.notifier).refresh(),
              ),
            ),
          ),
        ];

      case HomeTabKind.tag:
        final tagId = selected.tagId;
        if (tagId == null) {
          return [
            _emptySliver(
              icon: CupertinoIcons.tag,
              title: AppLocalizations.of(context).postTagEmpty,
              description: AppLocalizations.of(context).tagNoPostsDesc,
            ),
          ];
        }
        final feedAsync = ref.watch(tagFeedProvider(tagId));
        final data = feedAsync.asData?.value;
        final isLoading =
            feedAsync.isLoading ||
            (data != null && data.posts.isEmpty && data.isRefreshing);
        return [
          AppSliverSkeletonGate(
            key: ValueKey('home-feed-gate-${selected.key}'),
            isLoading: isLoading,
            skeletonSliverBuilder: _loadingSliver,
            sliverBuilder: (context) => feedAsync.when(
              data: (state) => SliverMainAxisGroup(
                slivers: _buildPostListSlivers(
                  context,
                  state: state,
                  isTagTab: true,
                  emptyIcon: state.keyword.isEmpty
                      ? CupertinoIcons.tag
                      : CupertinoIcons.search,
                  emptyTitle: state.keyword.isEmpty
                      ? AppLocalizations.of(context).postTagEmpty
                      : AppLocalizations.of(context).homeNoSearchResults,
                  emptyDescription: state.keyword.isEmpty
                      ? AppLocalizations.of(context).tagNoPostsDesc
                      : AppLocalizations.of(context).tagNoSearchResultsDesc,
                ),
              ),
              loading: () => const SliverToBoxAdapter(child: SizedBox.shrink()),
              error: (error, _) => _errorSliver(
                context,
                message: extractErrorFromException(error),
                onRetry: () =>
                    ref.read(tagFeedProvider(tagId).notifier).refresh(),
              ),
            ),
          ),
        ];
    }
  }

  List<Widget> _buildPostListSlivers(
    BuildContext context, {
    required HomeFeedState state,
    required bool isTagTab,
    required IconData emptyIcon,
    required String emptyTitle,
    required String emptyDescription,
  }) {
    final l10n = AppLocalizations.of(context);

    if (state.posts.isEmpty) {
      return [
        _emptySliver(
          icon: emptyIcon,
          title: emptyTitle,
          description: emptyDescription,
        ),
      ];
    }

    return [
      if (state.isRefreshing)
        SliverToBoxAdapter(
          child: _SearchLoadingIndicator(
            label: state.keyword.isEmpty
                ? (isTagTab ? l10n.tagRefreshingPosts : l10n.refreshingPosts)
                : (isTagTab ? l10n.tagSearching : l10n.searching),
          ),
        ),
      PostFeedList(
        posts: state.posts,
        keyPrefix: isTagTab ? 'tag-feed' : 'home-feed',
      ),
      if (state.isLoadingMore)
        AppSliverDelayedReveal(
          sliverBuilder: (_) => const PostFeedSkeletonSliver(itemCount: 2),
        ),
    ];
  }

  Widget _loadingSliver(BuildContext context, {bool showSubtitle = false}) {
    return PostFeedSkeletonSliver(
      showSubtitle: showSubtitle,
      semanticLabel: AppLocalizations.of(context).postLoading,
    );
  }

  Widget _emptySliver({
    required IconData icon,
    required String title,
    required String description,
  }) {
    return McSliverCenter(
      child: Padding(
        padding: const EdgeInsets.all(McSpacing.md),
        child: McEmpty.placeholder(
          icon: icon,
          title: title,
          description: description,
          card: false,
        ),
      ),
    );
  }

  Widget _errorSliver(
    BuildContext context, {
    required String message,
    required Future<void> Function() onRetry,
  }) {
    return McSliverCenter(
      child: Padding(
        padding: const EdgeInsets.all(McSpacing.md),
        child: McEmpty.retry(
          title: AppLocalizations.of(context).loadingFailed,
          description: message,
          retryLabel: AppLocalizations.of(context).retry,
          onRetry: onRetry,
          card: false,
        ),
      ),
    );
  }
}

class _SearchLoadingIndicator extends StatelessWidget {
  const _SearchLoadingIndicator({required this.label});

  final String label;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(
        left: McSpacing.md,
        right: McSpacing.md,
        bottom: McSpacing.sm,
      ),
      child: Center(child: McLoading(compact: true, title: label)),
    );
  }
}
