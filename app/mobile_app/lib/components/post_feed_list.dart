import 'package:cupertino_ui/cupertino_ui.dart';

import '../models/post.dart';
import 'post_card.dart';

/// Continuous single-column feed on phones and wider screens.
class PostFeedList extends StatelessWidget {
  const PostFeedList({
    super.key,
    required this.posts,
    required this.isLoadingMore,
    this.keyPrefix = 'post-feed',
  });
  final List<PostDto> posts;
  final bool isLoadingMore;
  final String keyPrefix;

  @override
  Widget build(BuildContext context) => Column(
    key: ValueKey('$keyPrefix-columns-1'),
    children: [
      for (final post in posts) PostCard(key: ValueKey(post.id), post: post),
      if (isLoadingMore)
        const Padding(
          padding: EdgeInsets.symmetric(vertical: 24),
          child: Center(child: CupertinoActivityIndicator()),
        ),
    ],
  );
}
