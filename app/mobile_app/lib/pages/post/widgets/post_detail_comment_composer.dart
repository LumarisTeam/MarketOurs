import 'dart:math' as math;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/services.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../../../l10n/app_localizations.dart';
import '../../../components/editable_image_entry.dart';

import 'package:image_picker/image_picker.dart';

import '../../../utils/dto_validation.dart';

const List<String> _commentComposerEmojis = <String>[
  '😀',
  '😁',
  '😂',
  '🤣',
  '😊',
  '😍',
  '🥰',
  '😎',
  '🤔',
  '😭',
  '😡',
  '👍',
  '👏',
  '🙏',
  '🎉',
  '❤️',
  '🔥',
  '✨',
  '😁',
  '😃',
  '😄',
  '😆',
  '😉',
  '😋',
  '😜',
  '🤪',
  '🤗',
  '🤭',
  '🫢',
  '🤫',
  '🙃',
  '🥳',
  '🤩',
  '😇',
  '😴',
  '🥺',
  '😢',
  '😤',
  '😱',
  '😅',
  '👌',
  '✌️',
  '🤞',
  '🤝',
  '💪',
  '🫶',
  '👀',
  '💯',
  '💥',
  '⭐',
  '🌈',
  '🚀',
  '✅',
  '🎂',
  '☕',
];

class PostDetailCommentComposer extends StatefulWidget {
  const PostDetailCommentComposer({
    super.key,
    required this.controller,
    required this.localImages,
    required this.isWorking,
    required this.uploadProgress,
    required this.onPickImages,
    required this.onRemoveLocal,
    required this.onSubmit,
    // Reply mode
    this.replyTargetName,
    this.onCancelReply,
    // Reorderable mode
    this.reorderableEntries,
    this.onRemoveImageEntry,
  });

  final TextEditingController controller;
  final List<XFile> localImages;
  final bool isWorking;
  final double? uploadProgress;
  final VoidCallback? onPickImages;
  final ValueChanged<int> onRemoveLocal;
  final VoidCallback onSubmit;

  // Reply mode
  final String? replyTargetName;
  final VoidCallback? onCancelReply;

  // Reorderable mode
  final List<EditableImageEntry>? reorderableEntries;
  final ValueChanged<String>? onRemoveImageEntry;

  @override
  State<PostDetailCommentComposer> createState() =>
      _PostDetailCommentComposerState();
}

class _PostDetailCommentComposerState extends State<PostDetailCommentComposer> {
  late final FocusNode _focusNode;
  bool _showEmojiPanel = false;

  @override
  void initState() {
    super.initState();
    _focusNode = FocusNode();
    _focusNode.addListener(_handleFocusChanged);
  }

  @override
  void dispose() {
    _focusNode.removeListener(_handleFocusChanged);
    _focusNode.dispose();
    super.dispose();
  }

  @override
  void didUpdateWidget(covariant PostDetailCommentComposer oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.replyTargetName != null &&
        oldWidget.replyTargetName != widget.replyTargetName) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _focusNode.requestFocus();
      });
    }
  }

  void _handleFocusChanged() {
    if (!mounted) {
      return;
    }
    setState(() {
      if (_focusNode.hasFocus) {
        _showEmojiPanel = false;
      }
    });
  }

  void _handleSubmit() {
    final hasText = widget.controller.text.trim().isNotEmpty;
    final hasImages =
        widget.reorderableEntries?.isNotEmpty ?? widget.localImages.isNotEmpty;
    if (widget.isWorking || (!hasText && !hasImages)) {
      return;
    }
    widget.onSubmit();
  }

  void _toggleEmojiPanel() {
    if (_showEmojiPanel) {
      _focusNode.requestFocus();
      return;
    }
    _focusNode.unfocus();
    setState(() => _showEmojiPanel = true);
  }

  void _insertEmoji(String emoji) {
    final value = widget.controller.value;
    final selection = value.selection;
    final start = selection.isValid ? selection.start : value.text.length;
    final end = selection.isValid ? selection.end : value.text.length;
    final newText = value.text.replaceRange(start, end, emoji);
    final nextOffset = start + emoji.length;

    widget.controller.value = value.copyWith(
      text: newText,
      selection: TextSelection.collapsed(offset: nextOffset),
      composing: TextRange.empty,
    );
  }

  void _deleteBackward() {
    final value = widget.controller.value;
    final selection = value.selection;
    if (!selection.isValid) {
      return;
    }

    if (!selection.isCollapsed) {
      final newText = value.text.replaceRange(
        selection.start,
        selection.end,
        '',
      );
      widget.controller.value = value.copyWith(
        text: newText,
        selection: TextSelection.collapsed(offset: selection.start),
        composing: TextRange.empty,
      );
      return;
    }

    if (selection.start <= 0) {
      return;
    }

    final previousCharacter = value.text.characters.getRange(
      0,
      value.text.characters.length,
    );
    final characters = value.text.characters.toList();
    var utf16Offset = 0;
    for (var index = 0; index < characters.length; index++) {
      final char = characters[index];
      final nextOffset = utf16Offset + char.length;
      if (nextOffset == selection.start) {
        final newText = value.text.replaceRange(utf16Offset, nextOffset, '');
        widget.controller.value = value.copyWith(
          text: newText,
          selection: TextSelection.collapsed(offset: utf16Offset),
          composing: TextRange.empty,
        );
        return;
      }
      utf16Offset = nextOffset;
    }
    previousCharacter;
  }

  @override
  Widget build(BuildContext context) {
    final useReorderable = widget.reorderableEntries != null;
    final hasImages = useReorderable
        ? widget.reorderableEntries!.isNotEmpty
        : widget.localImages.isNotEmpty;

    final isLiquid = McGlassTheme.isLiquid(context);
    final controlFill = isLiquid
        ? McGlass.controlFillOf(context)
        : context.mc.secondary;
    final media = MediaQuery.of(context);

    return McGlass(
      radius: McRadii.xl,
      color: context.mc.background.withValues(alpha: 0.88),
      side: BorderSide(
        color: context.mc.border.withValues(alpha: 0.35),
        width: 0.5,
      ),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
        child: Align(
          heightFactor: 1,
          child: ConstrainedBox(
            constraints: BoxConstraints(
              maxWidth: McResponsive.readableMaxWidth(context, fallback: 820),
              // On small phones all emojis do not fit below the app bar.
              maxHeight: _showEmojiPanel
                  ? math.max(
                      0,
                      media.size.height -
                          media.padding.vertical -
                          media.viewInsets.bottom -
                          48,
                    )
                  : double.infinity,
            ),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (widget.replyTargetName != null) ...[
                  Row(
                    children: [
                      Icon(
                        CupertinoIcons.reply,
                        size: 14,
                        color: context.mc.primary,
                      ),
                      const SizedBox(width: 6),
                      Expanded(
                        child: Text(
                          widget.replyTargetName!.isEmpty
                              ? AppLocalizations.of(context).replyComment
                              : '@${widget.replyTargetName}',
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: McTextStyles.footnote(context).copyWith(
                            fontWeight: FontWeight.w600,
                            color: context.mc.primary,
                          ),
                        ),
                      ),
                      CupertinoButton(
                        padding: EdgeInsets.zero,
                        minimumSize: const Size(28, 28),
                        onPressed: widget.isWorking
                            ? null
                            : widget.onCancelReply,
                        child: Icon(
                          CupertinoIcons.xmark_circle_fill,
                          size: 18,
                          color: context.mc.secondaryLabel,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: McSpacing.xs),
                ],
                if (hasImages) ...[
                  Builder(
                    builder: (context) {
                      final l10n = AppLocalizations.of(context);
                      final entries = widget.reorderableEntries;
                      final providers = entries != null
                          ? [
                              for (final entry in entries)
                                editableImageProvider(entry),
                            ]
                          : [
                              for (final file in widget.localImages)
                                localImageProvider(file),
                            ];
                      return McImagePickerGrid(
                        images: providers,
                        maxCount: providers.length,
                        enabled: entries == null
                            ? true
                            : widget.onRemoveImageEntry != null,
                        onAdd: widget.onPickImages ?? () {},
                        onRemove: (index) {
                          if (entries != null) {
                            widget.onRemoveImageEntry?.call(
                              entries[index].id.toString(),
                            );
                          } else {
                            widget.onRemoveLocal(index);
                          }
                        },
                        tileSize: 72,
                        addLabel: l10n.postCreateAddImages,
                        addSemanticLabel: l10n.postCreateAddImages,
                        removeSemanticLabel: l10n.delete,
                      );
                    },
                  ),
                  const SizedBox(height: McSpacing.sm),
                ],
                if (widget.uploadProgress != null) ...[
                  ClipRRect(
                    borderRadius: BorderRadius.circular(McRadii.sm),
                    child: Container(
                      height: 5,
                      color: controlFill,
                      alignment: Alignment.centerLeft,
                      child: FractionallySizedBox(
                        widthFactor: widget.uploadProgress!.clamp(0.0, 1.0),
                        child: Container(height: 5, color: context.mc.primary),
                      ),
                    ),
                  ),
                  const SizedBox(height: McSpacing.sm),
                ],
                Row(
                  crossAxisAlignment: CrossAxisAlignment.center,
                  children: [
                    Container(
                      width: 40,
                      height: 40,
                      decoration: BoxDecoration(
                        color: controlFill,
                        borderRadius: BorderRadius.circular(McRadii.pill),
                      ),
                      child: CupertinoButton(
                        padding: EdgeInsets.zero,
                        onPressed: widget.onPickImages,
                        child: Icon(
                          CupertinoIcons.add,
                          size: 20,
                          color: context.mc.foreground.withValues(
                            alpha: widget.onPickImages == null ? 0.35 : 0.85,
                          ),
                        ),
                      ),
                    ),
                    const SizedBox(width: McSpacing.xs),
                    Expanded(
                      child: AnimatedContainer(
                        duration: const Duration(milliseconds: 180),
                        curve: Curves.easeOut,
                        constraints: const BoxConstraints(minHeight: 44),
                        decoration: BoxDecoration(
                          color: controlFill,
                          borderRadius: BorderRadius.circular(
                            isLiquid ? 22 : McRadii.control,
                          ),
                          border: Border.all(
                            color:
                                (_focusNode.hasFocus
                                        ? context.mc.primary
                                        : context.mc.border)
                                    .withValues(
                                      alpha: _focusNode.hasFocus ? 0.35 : 0.45,
                                    ),
                          ),
                        ),
                        padding: const EdgeInsets.symmetric(horizontal: 14),
                        child: Row(
                          children: [
                            Expanded(
                              child: CupertinoTextField(
                                controller: widget.controller,
                                focusNode: _focusNode,
                                onTapOutside: (_) => _focusNode.unfocus(),
                                placeholder: widget.replyTargetName == null
                                    ? AppLocalizations.of(context)
                                          .postWriteComment
                                    : AppLocalizations.of(context).replyHint,
                                placeholderStyle: McTextStyles.subhead(context)
                                    .copyWith(color: context.mc.secondaryLabel),
                                decoration: null,
                                style: McTextStyles.subhead(context),
                                keyboardType: TextInputType.multiline,
                                minLines: 1,
                                maxLines: 5,
                                textInputAction: TextInputAction.newline,
                                cursorColor: context.mc.primary,
                                padding: const EdgeInsets.symmetric(
                                  vertical: 11,
                                ),
                                inputFormatters: [
                                  LengthLimitingTextInputFormatter(
                                    DtoLimits.commentContentMax,
                                  ),
                                ],
                              ),
                            ),
                            const SizedBox(width: 8),
                            CupertinoButton(
                              padding: EdgeInsets.zero,
                              minimumSize: const Size(28, 28),
                              onPressed: _toggleEmojiPanel,
                              child: Icon(
                                _showEmojiPanel
                                    ? CupertinoIcons.keyboard
                                    : CupertinoIcons.smiley,
                                size: 20,
                                color: _showEmojiPanel
                                    ? context.mc.primary
                                    : context.mc.secondaryLabel,
                              ),
                            ),
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    CupertinoButton(
                      padding: EdgeInsets.zero,
                      minimumSize: const Size(40, 40),
                      borderRadius: BorderRadius.circular(8),
                      onPressed: widget.isWorking ? null : _handleSubmit,
                      child: Icon(
                        CupertinoIcons.paperplane_fill,
                        size: 20,
                        color: context.mc.primary.withValues(
                          alpha: widget.isWorking ? 0.35 : 1,
                        ),
                      ),
                    ),
                  ],
                ),
                if (_showEmojiPanel) ...[
                  const SizedBox(height: McSpacing.sm),
                  Flexible(
                    child: Container(
                      width: double.infinity,
                      padding: const EdgeInsets.fromLTRB(12, 12, 12, 10),
                      decoration: BoxDecoration(
                        color: controlFill,
                        borderRadius: BorderRadius.circular(McRadii.lg),
                      ),
                      child: Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Flexible(
                            child: SingleChildScrollView(
                              child: Wrap(
                                spacing: 6,
                                runSpacing: 6,
                                children: _commentComposerEmojis
                                    .map(
                                      (emoji) => CupertinoButton(
                                        padding: EdgeInsets.zero,
                                        minimumSize: const Size(40, 40),
                                        onPressed: () => _insertEmoji(emoji),
                                        child: Text(
                                          emoji,
                                          style: const TextStyle(fontSize: 24),
                                        ),
                                      ),
                                    )
                                    .toList(),
                              ),
                            ),
                          ),
                          const SizedBox(height: 6),
                          Row(
                            children: [
                              CupertinoButton(
                                padding: EdgeInsets.zero,
                                onPressed: _deleteBackward,
                                child: Icon(
                                  CupertinoIcons.delete_left,
                                  size: 20,
                                  color: context.mc.secondaryLabel,
                                ),
                              ),
                              const Spacer(),
                              McButton.primary(
                                size: McButtonSize.medium,
                                onPressed: widget.isWorking
                                    ? null
                                    : _handleSubmit,
                                child: Text(
                                  AppLocalizations.of(context)
                                      .postCreatePublish,
                                ),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ),
                  ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }
}
