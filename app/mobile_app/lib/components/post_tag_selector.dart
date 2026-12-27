import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

import '../models/post.dart';
import 'post_tag_pill.dart';

/// Returns the chosen tag, null for "no tag", or [selectedTag] when the sheet
/// is dismissed without a choice.
Future<PostTagDto?> showPostTagPicker(
  BuildContext context, {
  required List<PostTagDto> tags,
  required PostTagDto? selectedTag,
}) async {
  if (tags.isEmpty) return selectedTag;

  const noTag = '';
  final l10n = AppLocalizations.of(context);
  final id = await showMcActionSheet<String>(
    context: context,
    title: l10n.postSelectTag,
    message: l10n.postTagAdminPreset,
    options: [
      McActionSheetOption(value: noTag, label: l10n.postCreateNoTag),
      for (final tag in tags)
        McActionSheetOption(value: tag.id, label: tag.name ?? l10n.unnamedTag),
    ],
    selectedValue: selectedTag?.id ?? noTag,
    cancelText: l10n.cancel,
  );
  if (id == null) return selectedTag;
  return tags.where((tag) => tag.id == id).firstOrNull;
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
