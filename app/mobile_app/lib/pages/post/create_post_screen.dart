import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton;
import 'package:mobile_app/l10n/app_localizations.dart';

import '../../components/editable_image_entry.dart';
import '../../components/post_editor_form.dart';
import '../../models/post.dart';
import '../../providers/auth_provider.dart';
import '../../providers/post_feed_provider.dart';
import '../../providers/post_publish_queue_provider.dart';
import '../../school/school_drafts.dart';
import '../../router/app_router.dart';
import '../../utils/dto_validation.dart';

class CreatePostScreen extends ConsumerStatefulWidget {
  const CreatePostScreen({super.key});

  @override
  ConsumerState<CreatePostScreen> createState() => _CreatePostScreenState();
}

class _CreatePostScreenState extends ConsumerState<CreatePostScreen> {
  final _formKey = GlobalKey<FormState>();
  final _titleController = TextEditingController();
  final _contentController = TextEditingController();
  final _imagePicker = ImagePicker();
  final List<EditableImageEntry> _imageEntries = [];
  int _imageIdCounter = 0;
  List<PostTagDto> _tags = const [];
  PostTagDto? _selectedTag;

  @override
  void initState() {
    super.initState();
    _loadTags();
    unawaited(_restoreDraft());
  }

  /// 文字草稿按学校与成员保存，发布或登出后删除。
  Future<void> _restoreDraft() async {
    final user = ref.read(authControllerProvider).asData?.value.user;
    if (user == null) return;
    final drafts = SchoolDrafts(user.id);
    await drafts.attach('post-title', _titleController);
    await drafts.attach('post-content', _contentController);
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    // Reload tags when locale changes (tags are localized server-side)
    _loadTags();
  }

  @override
  void dispose() {
    _titleController.dispose();
    _contentController.dispose();
    super.dispose();
  }

  Future<void> _pickImages() async {
    final remaining = DtoLimits.postImagesMax - _imageEntries.length;
    if (remaining <= 0) return;
    final picked = await _imagePicker.pickMultiImage();
    if (picked.isEmpty) return;

    setState(() {
      for (final file in picked.take(remaining)) {
        _imageEntries.add(
          EditableImageEntry(
            id: ValueKey('new-${_imageIdCounter++}'),
            displayUrl: file.path,
            localFile: file,
          ),
        );
      }
    });
  }

  void _removeImageEntry(String id) {
    setState(() => _imageEntries.removeWhere((e) => e.id.toString() == id));
  }

  Future<void> _loadTags() async {
    try {
      final response = await ref.read(postServiceProvider).getPostTags();
      if (!mounted) return;
      setState(() => _tags = response.data ?? const <PostTagDto>[]);
    } catch (_) {
      if (!mounted) return;
      setState(() => _tags = const <PostTagDto>[]);
    }
  }

  void _dismissKeyboard() {
    FocusManager.instance.primaryFocus?.unfocus();
    unawaited(SystemChannels.textInput.invokeMethod<void>('TextInput.hide'));
  }

  void _submit() {
    final authState = ref.read(authControllerProvider).asData?.value;
    final user = authState?.user;
    if (user == null) {
      _dismissKeyboard();
      context.go(AppRoutePaths.login);
      return;
    }

    if (!_formKey.currentState!.validate()) return;

    // 交由全局后台发布队列处理（压缩、S3 直传、创建帖子），立即返回主页并展示「正在发帖」卡片
    ref.read(postPublishQueueProvider.notifier).enqueue(
          title: _titleController.text.trim(),
          content: _contentController.text.trim(),
          userId: user.id,
          localImages: _imageEntries
              .map((e) => e.localFile!)
              .toList(growable: false),
          tagId: _selectedTag?.id,
          tagName: _selectedTag?.name,
        );

    _dismissKeyboard();
    _titleController.clear();
    _contentController.clear();
    context.pop();
  }

  @override
  Widget build(BuildContext context) {
    return McPageScaffold.builder(
      title: AppLocalizations.of(context).postCreate,
      leading: McGlassActionGroup(
        children: [
          IconButton(
            onPressed: () {
              _dismissKeyboard();
              context.pop();
            },
            tooltip: AppLocalizations.of(context).close,
            icon: const Icon(CupertinoIcons.xmark),
          ),
        ],
      ),
      bodyBuilder: (context, safePadding) => Padding(
        padding: safePadding.copyWith(top: 0, bottom: 0),
        child: Form(
          key: _formKey,
          child: PostEditorForm(
            layout: PostEditorLayout.page,
            isSubmitting: false,
            titleController: _titleController,
            contentController: _contentController,
            selectedTag: _selectedTag,
            existingImages: const [],
            localImages: const [],
            tagEmptyText: AppLocalizations.of(context).postCreateNoTag,
            availableTags: _tags,
            onTagSelected: (tag) => setState(() => _selectedTag = tag),
            onPickImages: _pickImages,
            reorderableEntries: _imageEntries,
            onRemoveImageEntry: _removeImageEntry,
            onSubmit: _submit,
            submitLabel: AppLocalizations.of(context).postCreatePublish,
            uploadProgress: null,
            titleValidator: (v) => requiredMaxValidator(
              v,
              emptyMessage: AppLocalizations.of(context).postCreateTitleEmpty,
              max: DtoLimits.postTitleMax,
              maxMessage: AppLocalizations.of(context)
                  .postCreateTitleTooLong(DtoLimits.postTitleMax),
            ),
            contentValidator: (v) {
              final text = v?.trim() ?? '';
              if (text.length > DtoLimits.postContentMax) {
                return AppLocalizations.of(context)
                    .postCreateContentTooLong(DtoLimits.postContentMax);
              }
              if (text.isEmpty && _imageEntries.isEmpty) {
                return AppLocalizations.of(context).postCreateContentEmpty;
              }
              return null;
            },
          ),
        ),
      ),
    );
  }
}
