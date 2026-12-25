import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

import '../models/post.dart';
import 'post_tag_pill.dart';

Future<PostTagDto?> showPostTagPicker(
  BuildContext context, {
  required List<PostTagDto> tags,
  required PostTagDto? selectedTag,
}) async {
  if (tags.isEmpty) return selectedTag;

  return showCupertinoModalPopup<PostTagDto?>(
    context: context,
    builder: (ctx) => McActionSheet(
      title: Text(AppLocalizations.of(context).postSelectTag),
      message: Text(AppLocalizations.of(context).postTagAdminPreset),
      actions: [
        McActionSheetAction(
          onPressed: () => Navigator.of(ctx).pop(null),
          child: Text(AppLocalizations.of(context).postCreateNoTag),
        ),
        for (final tag in tags)
          McActionSheetAction(
            onPressed: () => Navigator.of(ctx).pop(tag),
            child: Text(tag.name ?? AppLocalizations.of(context).unnamedTag),
          ),
      ],
      cancelButton: McActionSheetAction(
        onPressed: () => Navigator.of(ctx).pop(selectedTag),
        child: Text(AppLocalizations.of(context).cancel),
      ),
    ),
  );
}

/// Section with a single row that shows the tag of a post and opens the picker.
class PostTagSection extends StatelessWidget {
  const PostTagSection({
    super.key,
    required this.tag,
    required this.emptyText,
    required this.onPressed,
  });

  final PostTagDto? tag;
  final String emptyText;

  /// Null disables the row.
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final enabled = onPressed != null;
    final name = tag?.name?.trim() ?? '';

    return McSection(
      children: [
        McListTile(
          enabled: enabled,
          leading: Icon(
            CupertinoIcons.tag,
            color: enabled ? context.mc.primary : context.mc.tertiaryLabel,
          ),
          title: Text(AppLocalizations.of(context).postCreateTag),
          trailing: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Flexible(
                child: Text(
                  name.isEmpty ? emptyText : name,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                ),
              ),
              const SizedBox(width: 6),
              Icon(
                CupertinoIcons.chevron_right,
                size: 18,
                color: context.mc.tertiaryLabel,
              ),
            ],
          ),
          onTap: onPressed,
        ),
      ],
    );
  }
}

class PostTagInlineSelector extends StatelessWidget {
  const PostTagInlineSelector({
    super.key,
    required this.tag,
    required this.onPressed,
    this.emptyText = '',
    this.enabled = true,
    this.label = 'Tag',
    this.actionLabel = 'Change',
  });

  final PostTagDto? tag;
  final VoidCallback? onPressed;
  final String emptyText;
  final bool enabled;
  final String label;
  final String actionLabel;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Text(label, style: context.mc.textLabel),
        const SizedBox(width: 10),
        GestureDetector(
          behavior: HitTestBehavior.opaque,
          onTap: enabled ? onPressed : null,
          child: PostTagPill(tag: tag, emptyText: emptyText, clickable: false),
        ),
        const Spacer(),
        if (enabled)
          McButton.ghost(onPressed: onPressed, child: Text(actionLabel)),
      ],
    );
  }
}
