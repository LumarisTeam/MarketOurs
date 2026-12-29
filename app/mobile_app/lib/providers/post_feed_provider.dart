import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/post.dart';
import '../services/post_service.dart';

/// Set to the tab index whenever a main-shell tab is selected so tab screens
/// can refresh their own server-backed data while remaining in the indexed
/// navigation stack.
final navigationRefreshTargetProvider =
    NotifierProvider<NavigationRefreshNotifier, NavigationRefreshEvent?>(
      NavigationRefreshNotifier.new,
    );

class NavigationRefreshEvent {
  const NavigationRefreshEvent({required this.index, required this.sequence});

  final int index;
  final int sequence;
}

class NavigationRefreshNotifier extends Notifier<NavigationRefreshEvent?> {
  var _sequence = 0;

  @override
  NavigationRefreshEvent? build() => null;

  void setTarget(int index) {
    state = NavigationRefreshEvent(index: index, sequence: ++_sequence);
  }
}

final postServiceProvider = Provider<PostService>((ref) => PostService());

/// Active post tags used to build the tag tabs on the home page.
///
/// Tags change rarely, so the result is kept alive for the app session and can
/// be refreshed with `ref.invalidate(postTagsProvider)` on failure.
final postTagsProvider = FutureProvider<List<PostTagDto>>((ref) async {
  final response = await ref.watch(postServiceProvider).getPostTags();
  final tags =
      (response.data ?? const <PostTagDto>[])
          .where((tag) => tag.isActive != false)
          .toList()
        ..sort((a, b) {
          final aName = a.name?.trim() ?? '';
          final bName = b.name?.trim() ?? '';
          return aName.compareTo(bName);
        });
  return tags;
});

final homeFeedProvider = AsyncNotifierProvider<HomeFeedNotifier, HomeFeedState>(
  HomeFeedNotifier.new,
);
final tagFeedProvider =
    AsyncNotifierProvider.family<TagFeedNotifier, HomeFeedState, String>(
      TagFeedNotifier.new,
    );
final hotFeedProvider = AsyncNotifierProvider<HotFeedNotifier, HotFeedState>(
  HotFeedNotifier.new,
);

class HomeFeedState {
  const HomeFeedState({
    required this.posts,
    required this.pageIndex,
    required this.hasNextPage,
    required this.isLoadingMore,
    required this.isRefreshing,
    required this.keyword,
  });

  final List<PostDto> posts;
  final int pageIndex;
  final bool hasNextPage;
  final bool isLoadingMore;
  final bool isRefreshing;
  final String keyword;

  HomeFeedState copyWith({
    List<PostDto>? posts,
    int? pageIndex,
    bool? hasNextPage,
    bool? isLoadingMore,
    bool? isRefreshing,
    String? keyword,
  }) {
    return HomeFeedState(
      posts: posts ?? this.posts,
      pageIndex: pageIndex ?? this.pageIndex,
      hasNextPage: hasNextPage ?? this.hasNextPage,
      isLoadingMore: isLoadingMore ?? this.isLoadingMore,
      isRefreshing: isRefreshing ?? this.isRefreshing,
      keyword: keyword ?? this.keyword,
    );
  }
}

class HotFeedState {
  const HotFeedState({required this.posts, required this.isRefreshing});

  final List<PostDto> posts;
  final bool isRefreshing;

  HotFeedState copyWith({List<PostDto>? posts, bool? isRefreshing}) {
    return HotFeedState(
      posts: posts ?? this.posts,
      isRefreshing: isRefreshing ?? this.isRefreshing,
    );
  }
}

class HomeFeedNotifier extends AsyncNotifier<HomeFeedState> {
  static const int _pageSize = 20;

  @override
  Future<HomeFeedState> build() => _fetchPage(pageIndex: 1);

  Future<void> refresh() async {
    final currentState = state.asData?.value;
    if (currentState == null) {
      state = const AsyncLoading();
    } else {
      state = AsyncData(currentState.copyWith(isRefreshing: true));
    }

    state = await AsyncValue.guard(
      () => _fetchPage(pageIndex: 1, keyword: currentState?.keyword ?? ''),
    );
  }

  Future<void> search(String keyword) async {
    final trimmedKeyword = keyword.trim();
    final currentState = state.asData?.value;
    if (currentState == null) {
      state = const AsyncLoading();
    } else {
      state = AsyncData(
        currentState.copyWith(isRefreshing: true, keyword: trimmedKeyword),
      );
    }
    state = await AsyncValue.guard(
      () => _fetchPage(pageIndex: 1, keyword: trimmedKeyword),
    );
  }

  Future<void> clearSearch() => search('');
  Future<void> setSearchKeyword(String keyword) => search(keyword);

  void prependPost(PostDto post) {
    final currentState = state.asData?.value;
    if (currentState == null || currentState.keyword.isNotEmpty) return;
    if (currentState.posts.any((p) => p.id == post.id)) return;
    state = AsyncData(
      currentState.copyWith(posts: [post, ...currentState.posts]),
    );
  }

  Future<void> loadMore() async {
    final currentState = state.asData?.value;
    if (currentState == null ||
        currentState.isLoadingMore ||
        !currentState.hasNextPage) {
      return;
    }

    state = AsyncData(currentState.copyWith(isLoadingMore: true));

    try {
      final nextState = await _fetchPage(
        pageIndex: currentState.pageIndex + 1,
        previousPosts: currentState.posts,
        keyword: currentState.keyword,
      );
      state = AsyncData(nextState);
    } catch (_) {
      // Keep existing data on error so the user can retry loading more.
      state = AsyncData(currentState.copyWith(isLoadingMore: false));
    }
  }

  Future<HomeFeedState> _fetchPage({
    required int pageIndex,
    List<PostDto> previousPosts = const [],
    String keyword = '',
  }) async {
    final service = ref.read(postServiceProvider);
    final response = keyword.isEmpty
        ? await service.getPosts(pageIndex: pageIndex, pageSize: _pageSize)
        : await service.searchPosts(
            pageIndex: pageIndex,
            pageSize: _pageSize,
            keyword: keyword,
          );
    final page = response.data;

    if (page == null) {
      throw Exception(response.message ?? 'No post data available');
    }

    return HomeFeedState(
      posts: [...previousPosts, ...page.items],
      pageIndex: page.pageIndex,
      hasNextPage: page.hasNextPage,
      isLoadingMore: false,
      isRefreshing: false,
      keyword: keyword,
    );
  }
}

class TagFeedNotifier extends AsyncNotifier<HomeFeedState> {
  TagFeedNotifier(this.tagId);

  static const int _pageSize = 20;
  final String tagId;

  @override
  Future<HomeFeedState> build() => _fetchPage(pageIndex: 1);

  Future<void> refresh() async {
    final currentState = state.asData?.value;
    if (currentState == null) {
      state = const AsyncLoading();
    } else {
      state = AsyncData(currentState.copyWith(isRefreshing: true));
    }

    state = await AsyncValue.guard(
      () => _fetchPage(pageIndex: 1, keyword: currentState?.keyword ?? ''),
    );
  }

  Future<void> search(String keyword) async {
    final trimmedKeyword = keyword.trim();
    final currentState = state.asData?.value;
    if (currentState == null) {
      state = const AsyncLoading();
    } else {
      state = AsyncData(
        currentState.copyWith(isRefreshing: true, keyword: trimmedKeyword),
      );
    }

    state = await AsyncValue.guard(
      () => _fetchPage(pageIndex: 1, keyword: trimmedKeyword),
    );
  }

  Future<void> clearSearch() => search('');
  Future<void> setSearchKeyword(String keyword) => search(keyword);

  void prependPost(PostDto post) {
    final currentState = state.asData?.value;
    if (currentState == null || currentState.keyword.isNotEmpty) return;
    if (currentState.posts.any((p) => p.id == post.id)) return;
    state = AsyncData(
      currentState.copyWith(posts: [post, ...currentState.posts]),
    );
  }

  Future<void> loadMore() async {
    final currentState = state.asData?.value;
    if (currentState == null ||
        currentState.isLoadingMore ||
        !currentState.hasNextPage) {
      return;
    }

    state = AsyncData(currentState.copyWith(isLoadingMore: true));

    try {
      final nextState = await _fetchPage(
        pageIndex: currentState.pageIndex + 1,
        previousPosts: currentState.posts,
        keyword: currentState.keyword,
      );
      state = AsyncData(nextState);
    } catch (_) {
      state = AsyncData(currentState.copyWith(isLoadingMore: false));
    }
  }

  Future<HomeFeedState> _fetchPage({
    required int pageIndex,
    List<PostDto> previousPosts = const [],
    String keyword = '',
  }) async {
    final service = ref.read(postServiceProvider);
    final response = keyword.isEmpty
        ? await service.getPosts(
            pageIndex: pageIndex,
            pageSize: _pageSize,
            tagId: tagId,
          )
        : await service.searchPosts(
            pageIndex: pageIndex,
            pageSize: _pageSize,
            keyword: keyword,
            tagId: tagId,
          );
    final page = response.data;

    if (page == null) {
      throw Exception(response.message ?? 'No post data available');
    }

    return HomeFeedState(
      posts: [...previousPosts, ...page.items],
      pageIndex: page.pageIndex,
      hasNextPage: page.hasNextPage,
      isLoadingMore: false,
      isRefreshing: false,
      keyword: keyword,
    );
  }
}

class HotFeedNotifier extends AsyncNotifier<HotFeedState> {
  static const int _count = 10;

  @override
  Future<HotFeedState> build() => _fetch();

  Future<void> refresh() async {
    final currentState = state.asData?.value;
    if (currentState != null) {
      state = AsyncData(currentState.copyWith(isRefreshing: true));
    } else {
      state = const AsyncLoading();
    }

    state = await AsyncValue.guard(_fetch);
  }

  Future<HotFeedState> _fetch() async {
    final service = ref.read(postServiceProvider);
    final response = await service.getHotPosts(count: _count);
    return HotFeedState(posts: response.data ?? const [], isRefreshing: false);
  }
}
