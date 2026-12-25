import 'dart:math' as math;

import 'package:cupertino_ui/cupertino_ui.dart';

import '../models/post.dart';
import 'post_card.dart';

/// Full-width lazy single-column feed on phones, centered on wide screens.
class PostFeedList extends StatelessWidget {
  const PostFeedList({
    super.key,
    required this.posts,
    this.keyPrefix = 'post-feed',
    this.maxWidth = 720,
  });

  final List<PostDto> posts;
  final String keyPrefix;
  final double maxWidth;

  @override
  Widget build(BuildContext context) => SliverLayoutBuilder(
    key: ValueKey('$keyPrefix-columns-1'),
    builder: (context, constraints) {
      final side = math.max(0.0, (constraints.crossAxisExtent - maxWidth) / 2);
      return SliverPadding(
        padding: EdgeInsets.symmetric(horizontal: side),
        sliver: SliverList.builder(
          itemCount: posts.length,
          itemBuilder: (context, index) {
            final post = posts[index];
            return PostCard(key: ValueKey(post.id), post: post);
          },
        ),
      );
    },
  );
}
