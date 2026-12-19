import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../models/post.dart';
import '../l10n/app_localizations.dart';
import 'post_card.dart';

class HotPostList extends StatelessWidget {
  const HotPostList({super.key, required this.posts});
  final List<PostDto> posts;

  @override
  Widget build(BuildContext context) => Column(
    children: [
      for (final (index, post) in posts.indexed)
        Column(
          key: ValueKey(post.id),
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(64, 12, 16, 0),
              child: Text(
                '${index + 1} · ${AppLocalizations.of(context).hotWatch(post.heat ?? 0)}',
                style: context.mc.textLabel.copyWith(color: context.mc.hot),
              ),
            ),
            PostCard(post: post),
          ],
        ),
    ],
  );
}
