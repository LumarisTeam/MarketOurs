import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:image_picker/image_picker.dart';
import 'package:luamris_ui/luamris_ui.dart';

import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:mobile_app/utils/dto_validation.dart';

import 'editable_image_entry.dart';
import '../models/post.dart';
import 'post_tag_selector.dart';

enum PostEditorLayout { page, sheet }

class PostEditorForm extends StatelessWidget {
  const PostEditorForm({
    super.key,
    required this.layout,
    required this.titleController,
    required this.contentController,
    required this.selectedTag,
    required this.existingImages,
    required this.localImages,
    required this.submitLabel,
    required this.onSubmit,
    this.headerText,
    this.titleValidator,
    this.contentValidator,
    this.onPickImages,
    this.onRemoveExistingImage,
    this.onRemoveLocalImage,
    this.uploadProgress,
    required this.tagEmptyText,
    this.isSubmitting = false,
    this.availableTags = const [],
    this.onTagSelected,
    // Reorderable mode
    this.reorderableEntries,
    this.onRemoveImageEntry,
  });

  final PostEditorLayout layout;
  final String? headerText;
  final TextEditingController titleController;
  final TextEditingController contentController;
  final FormFieldValidator<String>? titleValidator;
  final FormFieldValidator<String>? contentValidator;
  final PostTagDto? selectedTag;
  final List<String> existingImages;
  final List<XFile> localImages;
  final VoidCallback? onPickImages;
  final List<PostTagDto> availableTags;
  final ValueChanged<PostTagDto?>? onTagSelected;
  final ValueChanged<int>? onRemoveExistingImage;
  final ValueChanged<int>? onRemoveLocalImage;
  final VoidCallback? onSubmit;
  final String submitLabel;
  final double? uploadProgress;
  final String tagEmptyText;
  final bool isSubmitting;

  // Reorderable mode
  final List<EditableImageEntry>? reorderableEntries;
  final ValueChanged<String>? onRemoveImageEntry;

  @override
  Widget build(BuildContext context) => switch (layout) {
    PostEditorLayout.page => _buildPage(context),
    PostEditorLayout.sheet => _buildSheet(context),
  };

  Widget _buildSheet(BuildContext context) {
    return SingleChildScrollView(
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (headerText != null) ...[
            Text(
              headerText!,
              textAlign: TextAlign.center,
              style: McTextStyles.navTitle(context),
            ),
            const SizedBox(height: McSpacing.md),
          ],
          ..._buildSections(context),
          const SizedBox(height: McSpacing.md),
          ..._buildSubmit(context),
        ],
      ),
    );
  }

  Widget _buildPage(BuildContext context) {
    // The page extends behind the app bar and down to the screen edge.
    final safe = MediaQuery.paddingOf(context);

    return Align(
      alignment: Alignment.topCenter,
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: 720),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            // The viewport starts below the bar, so that scrolling to the caret
            // never leaves it behind the bar. Content still paints up there.
            SizedBox(height: safe.top),
            Expanded(
              child: ClipRect(
                clipper: _ExtendedTopClipper(safe.top),
                child: SingleChildScrollView(
                  clipBehavior: Clip.none,
                  keyboardDismissBehavior:
                      ScrollViewKeyboardDismissBehavior.onDrag,
                  padding: const EdgeInsets.fromLTRB(16, 16, 16, 24),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: _buildSections(context),
                  ),
                ),
              ),
            ),
            Padding(
              padding: EdgeInsets.fromLTRB(16, 12, 16, safe.bottom + 16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                mainAxisSize: MainAxisSize.min,
                children: _buildSubmit(
                  context,
                  icon: const Icon(CupertinoIcons.paperplane_fill),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }

  List<Widget> _buildSections(BuildContext context) => [
    _buildFields(context),
    const SizedBox(height: McSpacing.xl),
    _buildImages(context),
    const SizedBox(height: McSpacing.xl),
    PostTagSection(
      tag: selectedTag,
      tags: availableTags,
      emptyText: tagEmptyText,
      onSelected: onTagSelected,
    ),
  ];

  List<Widget> _buildSubmit(BuildContext context, {Widget? icon}) => [
    if (uploadProgress != null) ...[
      _buildUploadProgress(context),
      const SizedBox(height: McSpacing.sm),
    ],
    McButton.primary(
      expand: true,
      loading: isSubmitting,
      icon: icon,
      onPressed: onSubmit,
      child: Text(submitLabel),
    ),
  ];

  Widget _buildFields(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final isPage = layout == PostEditorLayout.page;

    return McFormSection(
      children: [
        McField.text(
          controller: titleController,
          enabled: !isSubmitting,
          placeholder: l10n.postCreateTitle,
          minLines: 1,
          maxLines: 3,
          maxLength: DtoLimits.postTitleMax,
          textInputAction: TextInputAction.next,
          clearButtonMode: isSubmitting
              ? OverlayVisibilityMode.never
              : OverlayVisibilityMode.editing,
          validator: titleValidator,
        ),
        McField.text(
          controller: contentController,
          enabled: !isSubmitting,
          placeholder: l10n.postCreateContent,
          minLines: isPage ? 8 : 4,
          // On the page the field grows with its text, which cannot have more
          // lines than characters.
          maxLines: isPage ? DtoLimits.postContentMax : 6,
          maxLength: DtoLimits.postContentMax,
          keyboardType: TextInputType.multiline,
          validator: contentValidator,
        ),
      ],
    );
  }

  Widget _buildImages(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final entries = reorderableEntries;
    final providers = entries != null
        ? [for (final entry in entries) editableImageProvider(entry)]
        : <ImageProvider>[
            for (final url in existingImages) urlImageProvider(url),
            for (final file in localImages) localImageProvider(file),
          ];
    final canEditImages = onPickImages != null;

    return McSection(
      header: Text(l10n.postCreateImages),
      children: [
        Padding(
          padding: const EdgeInsets.all(16),
          child: McImagePickerGrid(
            images: providers,
            maxCount: DtoLimits.postImagesMax,
            enabled: canEditImages,
            onAdd: onPickImages ?? () {},
            onRemove: (index) {
              if (entries != null) {
                onRemoveImageEntry?.call(entries[index].id.toString());
                return;
              }
              if (index < existingImages.length) {
                onRemoveExistingImage?.call(index);
              } else {
                onRemoveLocalImage?.call(index - existingImages.length);
              }
            },
            addLabel: l10n.postCreateAddImages,
            addSemanticLabel: l10n.postCreateAddImages,
            removeSemanticLabel: l10n.delete,
          ),
        ),
      ],
    );
  }

  Widget _buildUploadProgress(BuildContext context) {
    final fraction = uploadProgress ?? 0;
    final percent = (fraction * 100).round();
    return McCard.elevated(
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  AppLocalizations.of(context).postUploading,
                  style: McTextStyles.footnote(context),
                ),
              ),
              Text('$percent%', style: McTextStyles.footnote(context)),
            ],
          ),
          const SizedBox(height: McSpacing.xs),
          ClipRRect(
            borderRadius: BorderRadius.circular(McRadii.sm),
            child: Container(
              height: 6,
              color: context.mc.secondary,
              alignment: Alignment.centerLeft,
              child: FractionallySizedBox(
                widthFactor: fraction,
                child: Container(height: 6, color: context.mc.primary),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Clips like the default, but [extent] further up.
class _ExtendedTopClipper extends CustomClipper<Rect> {
  const _ExtendedTopClipper(this.extent);

  final double extent;

  @override
  Rect getClip(Size size) => Rect.fromLTRB(0, -extent, size.width, size.height);

  @override
  bool shouldReclip(_ExtendedTopClipper oldClipper) =>
      extent != oldClipper.extent;
}
