import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../models/post.dart';
import '../providers/home_tab_provider.dart';
import '../router/app_router.dart';

class PostTagPill extends ConsumerWidget {
  const PostTagPill({
    super.key,
    required this.tag,
    this.emptyText = 'Tag',
    this.clickable = true,
  });

  final PostTagDto? tag;
  final String emptyText;
  final bool clickable;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final hasTag = tag != null;
    final label = tag?.name?.trim().isNotEmpty == true
        ? tag!.name!.trim()
        : emptyText;
    final child = McBadge(
      backgroundColor: hasTag ? context.mc.primarySoft : context.mc.secondary,
      foregroundColor: hasTag ? context.mc.primary : context.mc.secondaryLabel,
      child: Text(label),
    );

    if (!clickable || tag == null) {
      return child;
    }

    return GestureDetector(
      behavior: HitTestBehavior.opaque,
      onTap: () {
        ref
            .read(homeTabControllerProvider.notifier)
            .selectTag(tag!.id, name: tag!.name);
        context.go(AppRoutePaths.home);
      },
      child: child,
    );
  }
}
