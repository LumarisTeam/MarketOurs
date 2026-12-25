import 'dart:math' as math;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../l10n/app_localizations.dart';
import '../models/post.dart';
import 'post_card.dart';

/// Full-width lazy list of ranked hot posts, centered on wide screens.
class HotPostList extends StatelessWidget {
  const HotPostList({super.key, required this.posts, this.maxWidth = 720});

  final List<PostDto> posts;
  final double maxWidth;

  @override
  Widget build(BuildContext context) => SliverLayoutBuilder(
    builder: (context, constraints) {
      final side = math.max(0.0, (constraints.crossAxisExtent - maxWidth) / 2);
      return SliverPadding(
        padding: EdgeInsets.symmetric(horizontal: side),
        sliver: SliverList.builder(
          itemCount: posts.length,
          itemBuilder: (context, index) {
            final post = posts[index];
            return PostCard(
              key: ValueKey(post.id),
              post: post,
              subtitle: Text(
                '${index + 1} · ${AppLocalizations.of(context).hotWatch(post.heat ?? 0)}',
                style: McTextStyles.footnote(
                  context,
                ).copyWith(color: context.mc.hot),
              ),
            );
          },
        ),
      );
    },
  );
}
