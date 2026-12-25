import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton, Theme;

import 'package:mobile_app/l10n/app_localizations.dart';

import '../../components/editable_image_wrap.dart';
import '../../components/report_sheet.dart';
import '../../models/report.dart';
import '../../components/post_editor_form.dart';
import '../../components/post_tag_selector.dart';
import '../../models/comment.dart';
import '../../models/post.dart';
import '../../models/user.dart';
import '../../providers/auth_provider.dart';
import '../../providers/post_feed_provider.dart';
import '../../router/app_router.dart';
import '../../services/comment_service.dart';
import '../../services/file_service.dart';
import '../../services/follow_service.dart';
import '../../services/image_compression_service.dart';
import '../../services/share_service.dart';
import '../../services/user_service.dart';
import '../../services/error_messages.dart';
import '../../ui/app_responsive.dart';
import '../../ui/app_slivers.dart';
import '../../utils/dto_validation.dart';
import 'post_detail_drafts.dart';
import 'widgets/post_detail_action_bar.dart';
import 'widgets/post_detail_comment_composer.dart';
import 'widgets/post_detail_comment_widgets.dart';
import 'widgets/post_detail_error_view.dart';
import 'widgets/post_detail_hero.dart';

class PostDetailScreen extends ConsumerStatefulWidget {
  const PostDetailScreen({super.key, required this.postId});

  final String postId;

  @override
  ConsumerState<PostDetailScreen> createState() => _PostDetailScreenState();
}

class _PostDetailScreenState extends ConsumerState<PostDetailScreen> {
  final _commentService = CommentService();
  final _commentController = TextEditingController();
  final _imagePicker = ImagePicker();
  final _fileService = FileService();
  final _shareService = const ShareService();
  final _followService = FollowService();
  final _userService = UserService();
  PostDto? _post;
  List<CommentDto> _comments = const [];
  bool _isLoading = true;
  bool _isCommentsLoading = false;
  bool _isWorking = false;
  final List<EditableImageEntry> _commentImageEntries = [];
  int _commentImageIdCounter = 0;
  double? _commentUploadProgress;
  String? _errorMessage;
  String _commentSort = 'recent';
  CommentDto? _replyTarget;
  bool _postLiked = false;
  bool _postDisliked = false;
  int _commentsRequestId = 0;
  final Set<String> _likedComments = {};
  final Set<String> _dislikedComments = {};

  bool _isFollowingAuthor = false;
  bool _followLoading = false;

  @override
  void initState() {
    super.initState();
    _loadData();
  }

  @override
  void dispose() {
    _commentController.dispose();
    super.dispose();
  }

  Future<void> _loadData() async {
    setState(() {
      _isLoading = true;
      _isCommentsLoading = true;
      _errorMessage = null;
    });

    final commentsRequestId = ++_commentsRequestId;
    final postService = ref.read(postServiceProvider);
    final postFuture = postService.getPost(widget.postId);
    final commentsFuture = postService.getPostComments(
      widget.postId,
      _commentSort,
    );

    try {
      final response = await postFuture;
      if (!mounted) return;
      final post = response.data;
      if (post == null) {
        throw Exception(AppLocalizations.of(context).postNotFound);
      }

      setState(() {
        _post = post;
        _postLiked = post.isLiked ?? false;
        _postDisliked = post.isDisliked ?? false;
        _isLoading = false;
      });

      _loadAuthorFollowState(post.userId);
    } catch (error) {
      if (!mounted) return;
      setState(() {
        _errorMessage = extractErrorFromException(error);
        _isLoading = false;
      });
    }

    await _consumeCommentsFuture(commentsFuture, commentsRequestId);
  }

  Future<void> _loadCommentsInternal() async {
    final requestId = ++_commentsRequestId;
    final commentsFuture = ref
        .read(postServiceProvider)
        .getPostComments(widget.postId, _commentSort);
    await _consumeCommentsFuture(commentsFuture, requestId);
  }

  Future<void> _consumeCommentsFuture(
    Future<dynamic> commentsFuture,
    int requestId,
  ) async {
    try {
      final res = await commentsFuture;
      final comments = res.data;

      if (!mounted || requestId != _commentsRequestId) return;
      setState(() {
        _comments = comments ?? const [];
        _syncCommentReactionState(_comments);
        _isCommentsLoading = false;
      });
    } catch (error) {
      if (!mounted || requestId != _commentsRequestId) return;
      setState(() => _isCommentsLoading = false);
    }
  }

  Future<void> _loadAuthorFollowState(String? authorId) async {
    if (authorId == null || authorId.isEmpty) return;
    final user = ref.read(authControllerProvider).asData?.value.user;
    if (user == null || user.id == authorId) return;

    try {
      final response = await _userService.getPublicProfile(authorId);
      final status = response.data?.relationshipStatus;
      if (mounted && status != null) {
        setState(() => _isFollowingAuthor = status.isFollowing);
      }
    } catch (_) {}
  }

  Future<void> _toggleFollowAuthor() async {
    final authorId = _post?.userId;
    if (authorId == null || authorId.isEmpty || _followLoading) return;

    final user = ref.read(authControllerProvider).asData?.value.user;
    if (user == null) {
      context.go(AppRoutePaths.login);
      return;
    }

    setState(() => _followLoading = true);
    try {
      final result = await _followService.toggleFollow(authorId);
      if (mounted && result.data != null) {
        setState(() => _isFollowingAuthor = result.data!.isFollowing);
      }
    } catch (_) {}
    if (mounted) setState(() => _followLoading = false);
  }

  Future<void> _loadComments() async {
    setState(() => _isCommentsLoading = true);
    await _loadCommentsInternal();
  }

  Future<void> _runAction(
    Future<void> Function() action, {
    String? successMessage,
    bool reloadAll = true,
    bool reloadComments = false,
  }) async {
    setState(() => _isWorking = true);
    try {
      await action();
      if (reloadAll) await _loadData();
      if (!reloadAll && reloadComments) await _loadComments();
      if (successMessage != null && mounted) {
        await McFeedback.showSuccess(context, message: successMessage);
      }
    } catch (error) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    } finally {
      if (mounted) setState(() => _isWorking = false);
    }
  }

  Future<void> _submitComment() async {
    final user = ref.read(authControllerProvider).asData?.value.user;
    if (user == null) {
      context.go(AppRoutePaths.login);
      return;
    }

    final content = _commentController.text.trim();
    if (content.isEmpty && _commentImageEntries.isEmpty) return;
    if (content.length > DtoLimits.commentContentMax) {
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context)
            .postCommentTooLong(DtoLimits.commentContentMax),
      );
      return;
    }

    setState(() => _isWorking = true);
    try {
      final replyTarget = _replyTarget;
      final uploadedImages = await _uploadCommentImages(
        _commentImageEntries.map((e) => e.localFile!).toList(),
        onProgress: (fraction) {
          if (mounted) setState(() => _commentUploadProgress = fraction);
        },
      );
      final response = replyTarget == null
          ? await _commentService.createComment(
              CommentCreateDto(
                content: content,
                images: uploadedImages,
                userId: user.id,
                postId: widget.postId,
              ),
            )
          : await _commentService.replyToComment(
              replyTarget.id,
              CommentCreateDto(
                content: content,
                images: uploadedImages,
                userId: user.id,
                postId: widget.postId,
                parentCommentId: replyTarget.id,
              ),
            );
      final newComment = response.data == null
          ? null
          : _withAuthorFallback(response.data!, user);
      if (newComment != null) {
        if (replyTarget == null) {
          _insertCommentLocally(newComment);
        } else {
          _insertReplyLocally(replyTarget.id, newComment);
        }
        _commentController.clear();
        setState(() {
          _commentImageEntries.clear();
          _commentUploadProgress = null;
          _replyTarget = null;
        });
        if (mounted) {
          await McFeedback.showSuccess(
            context,
            message: AppLocalizations.of(context).postCommentSent,
          );
        }
      }
    } catch (error) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isWorking = false;
          _commentUploadProgress = null;
        });
      }
    }
  }

  Future<void> _shareCurrentPost() async {
    final post = _post;
    if (post == null) return;

    try {
      final box = context.findRenderObject() as RenderBox?;
      final origin = box != null && box.hasSize
          ? box.localToGlobal(Offset.zero) & box.size
          : null;
      await _shareService.sharePost(post, sharePositionOrigin: origin);
      if (!mounted) return;
    } catch (error) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).shareFailed,
      );
    }
  }

  void _startReply(CommentDto comment) {
    final user = ref.read(authControllerProvider).asData?.value.user;
    if (user == null) {
      context.go(AppRoutePaths.login);
      return;
    }

    setState(() => _replyTarget = comment);
  }

  Future<void> _editComment(CommentDto comment) async {
    final draft = await _openCommentComposer(
      title: AppLocalizations.of(context).editCommentTitle,
      initialValue: comment.content ?? '',
      hintText: AppLocalizations.of(context).editCommentHint,
      initialImages: comment.images ?? const [],
    );
    if (draft == null ||
        (draft.content.trim().isEmpty &&
            draft.existingImages.isEmpty &&
            draft.newImages.isEmpty)) {
      return;
    }
    if (draft.content.trim().length > DtoLimits.commentContentMax) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context)
            .postCommentTooLong(DtoLimits.commentContentMax),
      );
      return;
    }

    setState(() => _isWorking = true);
    try {
      final uploadedImages = await _uploadCommentImages(draft.newImages);
      final nextImages = [...draft.existingImages, ...uploadedImages];
      await _commentService.updateComment(
        comment.id,
        CommentUpdateDto(content: draft.content.trim(), images: nextImages),
      );
      _updateCommentLocally(comment.id, draft.content.trim(), nextImages);
      if (mounted) {
        await McFeedback.showSuccess(
          context,
          message: AppLocalizations.of(context).commentUpdated,
        );
      }
    } catch (error) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    } finally {
      if (mounted) setState(() => _isWorking = false);
    }
  }

  Future<void> _pickCommentImages() async {
    final remaining = postDetailMaxCommentImages - _commentImageEntries.length;
    if (remaining <= 0) return;

    final picked = await _imagePicker.pickMultiImage();
    if (picked.isEmpty) return;

    setState(() {
      for (final file in picked.take(remaining)) {
        _commentImageEntries.add(
          EditableImageEntry(
            id: ValueKey('cmt-${_commentImageIdCounter++}'),
            displayUrl: file.path,
            localFile: file,
          ),
        );
      }
    });
  }

  void _removeCommentImageEntry(String id) {
    setState(
      () => _commentImageEntries.removeWhere((e) => e.id.toString() == id),
    );
  }

  void _reorderCommentImages(int oldIndex, int newIndex) {
    setState(() {
      // Swap: the dragged item takes the drop target's position.
      final entry = _commentImageEntries[oldIndex];
      _commentImageEntries[oldIndex] = _commentImageEntries[newIndex];
      _commentImageEntries[newIndex] = entry;
    });
  }

  Future<List<String>> _uploadCommentImages(
    List<XFile> images, {
    void Function(double fraction)? onProgress,
  }) async {
    if (images.isEmpty) return <String>[];

    final compressed = <CompressedImage>[];
    try {
      final results = await Future.wait([
        _fileService.getUploadKey().then(
          (r) => (r.data?['key'] as String?) ?? '',
        ),
        ImageCompressionService.compressAll(
          images,
          quality: ImageCompressionService.postImageQuality,
          maxWidth: ImageCompressionService.postMaxWidth,
          maxHeight: ImageCompressionService.postMaxHeight,
        ),
      ]);

      var uploadKey = results[0] as String?;
      if (uploadKey?.isEmpty == true) uploadKey = null;
      compressed.addAll(results[1] as List<CompressedImage>);

      return (await _fileService.uploadStream(
            compressed.map(ImageCompressionService.toXFile).toList(),
            key: uploadKey,
            onProgress: onProgress,
          )).data ??
          <String>[];
    } finally {
      ImageCompressionService.cleanup(compressed);
    }
  }

  Future<({List<String> images, String? uploadKey})> _uploadPostImages(
    List<XFile> images, {
    void Function(double fraction)? onProgress,
  }) async {
    if (images.isEmpty) return (images: <String>[], uploadKey: null);

    final compressed = <CompressedImage>[];
    try {
      final results = await Future.wait([
        _fileService.getUploadKey().then(
          (r) => (r.data?['key'] as String?) ?? '',
        ),
        ImageCompressionService.compressAll(
          images,
          quality: ImageCompressionService.postImageQuality,
          maxWidth: ImageCompressionService.postMaxWidth,
          maxHeight: ImageCompressionService.postMaxHeight,
        ),
      ]);

      var uploadKey = results[0] as String?;
      if (uploadKey?.isEmpty == true) uploadKey = null;
      compressed.addAll(results[1] as List<CompressedImage>);

      final uploadedImages =
          (await _fileService.uploadStream(
            compressed.map(ImageCompressionService.toXFile).toList(),
            key: uploadKey,
            onProgress: onProgress,
          )).data ??
          <String>[];

      return (images: uploadedImages, uploadKey: uploadKey);
    } finally {
      ImageCompressionService.cleanup(compressed);
    }
  }

  Future<void> _deleteComment(CommentDto comment) async {
    final confirmed = await _confirm(
      AppLocalizations.of(context).commentDeleteConfirm,
    );
    if (confirmed != true) return;

    setState(() => _isWorking = true);
    try {
      await _commentService.deleteComment(comment.id);
      _removeCommentLocally(comment.id);
      if (mounted) {
        await McFeedback.showSuccess(
          context,
          message: AppLocalizations.of(context).commentDeleted,
        );
      }
    } catch (error) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    } finally {
      if (mounted) setState(() => _isWorking = false);
    }
  }

  void _insertCommentLocally(CommentDto comment) {
    setState(() {
      _comments = [comment, ..._comments];
      _syncCommentReactionState(_comments);
    });
  }

  void _insertReplyLocally(String parentCommentId, CommentDto reply) {
    setState(() {
      _comments = _comments
          .map((c) => _insertReplyInTree(c, parentCommentId, reply))
          .toList();
    });
  }

  CommentDto _insertReplyInTree(
    CommentDto comment,
    String parentId,
    CommentDto reply,
  ) {
    if (comment.id == parentId) {
      return _copyComment(
        comment,
        repliedComments: [...(comment.repliedComments ?? const []), reply],
      );
    }
    if (comment.repliedComments == null || comment.repliedComments!.isEmpty) {
      return comment;
    }
    return _copyComment(
      comment,
      repliedComments: comment.repliedComments!
          .map((r) => _insertReplyInTree(r, parentId, reply))
          .toList(),
    );
  }

  void _updateCommentLocally(
    String commentId,
    String newContent,
    List<String> images,
  ) {
    setState(() {
      _comments = _comments
          .map((c) => _updateCommentInTree(c, commentId, newContent, images))
          .toList();
    });
  }

  CommentDto _updateCommentInTree(
    CommentDto comment,
    String commentId,
    String newContent,
    List<String> images,
  ) {
    if (comment.id == commentId) {
      return _copyComment(comment, content: newContent, images: images);
    }
    if (comment.repliedComments == null || comment.repliedComments!.isEmpty) {
      return comment;
    }
    return _copyComment(
      comment,
      repliedComments: comment.repliedComments!
          .map((r) => _updateCommentInTree(r, commentId, newContent, images))
          .toList(),
    );
  }

  void _removeCommentLocally(String commentId) {
    setState(() {
      _comments = _comments
          .where((c) => c.id != commentId)
          .map((c) => _removeCommentInTree(c, commentId))
          .toList();
      _likedComments.remove(commentId);
      _dislikedComments.remove(commentId);
    });
  }

  CommentDto _removeCommentInTree(CommentDto comment, String commentId) {
    if (comment.repliedComments == null || comment.repliedComments!.isEmpty) {
      return comment;
    }
    return _copyComment(
      comment,
      repliedComments: comment.repliedComments!
          .where((r) => r.id != commentId)
          .map((r) => _removeCommentInTree(r, commentId))
          .toList(),
    );
  }

  CommentDto _copyComment(
    CommentDto c, {
    String? content,
    List<String>? images,
    List<CommentDto>? repliedComments,
  }) {
    return CommentDto(
      id: c.id,
      content: content ?? c.content,
      images: images ?? c.images,
      likes: c.likes,
      dislikes: c.dislikes,
      isLiked: c.isLiked,
      isDisliked: c.isDisliked,
      createdAt: c.createdAt,
      updatedAt: c.updatedAt,
      userId: c.userId,
      author: c.author,
      postId: c.postId,
      parentCommentId: c.parentCommentId,
      repliedComments: repliedComments ?? c.repliedComments,
      isReview: c.isReview,
    );
  }

  CommentDto _withAuthorFallback(CommentDto comment, UserDto currentUser) {
    final author = comment.author;
    final hasAuthorInfo =
        author?.id?.trim().isNotEmpty == true ||
        author?.name?.trim().isNotEmpty == true ||
        author?.avatar?.trim().isNotEmpty == true;

    if (hasAuthorInfo) {
      return comment;
    }

    return CommentDto(
      id: comment.id,
      content: comment.content,
      images: comment.images,
      likes: comment.likes,
      dislikes: comment.dislikes,
      isLiked: comment.isLiked,
      isDisliked: comment.isDisliked,
      createdAt: comment.createdAt,
      updatedAt: comment.updatedAt,
      userId: comment.userId,
      author: UserSimpleDto(
        id: currentUser.id,
        name: currentUser.name,
        avatar: currentUser.avatar,
      ),
      postId: comment.postId,
      parentCommentId: comment.parentCommentId,
      repliedComments: comment.repliedComments,
      isReview: comment.isReview,
    );
  }

  Future<void> _editPost() async {
    final post = _post;
    if (post == null) return;

    List<PostTagDto> tags = const [];
    try {
      final response = await ref.read(postServiceProvider).getPostTags();
      tags = response.data ?? const <PostTagDto>[];
    } catch (_) {
      tags = const <PostTagDto>[];
    }

    final draft = await _openPostEditor(
      title: post.title ?? '',
      content: post.content ?? '',
      initialImages: post.images ?? const [],
      initialTag: post.tag,
      availableTags: tags,
    );
    if (draft == null) return;
    final validationError = _validatePostDraft(
      draft.title,
      draft.content,
      hasImages: draft.reorderedEntries?.isNotEmpty == true,
    );
    if (validationError != null) {
      if (!mounted) return;
      await McFeedback.showError(context, message: validationError);
      return;
    }

    setState(() => _isWorking = true);
    try {
      final entries = draft.reorderedEntries!;
      final newFiles = entries
          .where((e) => !e.isExisting)
          .map((e) => e.localFile!)
          .toList();
      final existingUrls = entries
          .where((e) => e.isExisting)
          .map((e) => e.remoteUrl!)
          .toList();
      final uploadResult = await _uploadPostImages(newFiles);
      final nextImages = [...existingUrls, ...uploadResult.images];
      final result = await ref
          .read(postServiceProvider)
          .updatePost(
            post.id,
            PostUpdateDto(
              title: draft.title,
              content: draft.content,
              images: nextImages,
              uploadKey: uploadResult.uploadKey,
              tagId: draft.tag?.id,
            ),
          );
      if (mounted && result.data != null) {
        setState(() => _post = result.data);
        await McFeedback.showSuccess(
          context,
          message: AppLocalizations.of(context).postUpdated,
        );
      }
    } catch (error) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    } finally {
      if (mounted) setState(() => _isWorking = false);
    }
  }

  Future<void> _deletePost() async {
    final post = _post;
    if (post == null) return;

    final l10n = AppLocalizations.of(context);
    final confirmed = await _confirm(l10n.postDeleteConfirm);
    if (confirmed != true || !mounted) return;

    await _runAction(
      () async {
        await ref.read(postServiceProvider).deletePost(post.id);
        if (mounted) context.pop();
      },
      successMessage: l10n.postDeleted,
      reloadAll: false,
    );
  }

  Future<bool?> _confirm(String message) {
    return McFeedback.confirm(
      context,
      message: message,
      destructive: true,
      barrierDismissible: true,
    );
  }

  Future<CommentDraft?> _openCommentComposer({
    required String title,
    required String initialValue,
    required String hintText,
    List<String> initialImages = const [],
  }) async {
    final controller = TextEditingController(text: initialValue);
    final existingImages = List<String>.from(
      initialImages.take(postDetailMaxCommentImages),
    );
    final selectedImages = <XFile>[];
    final result = await showMcBottomSheet<CommentDraft>(
      context: context,
      builder: (context) {
        return StatefulBuilder(
          builder: (context, setSheetState) {
            Future<void> pickImages() async {
              final remaining =
                  postDetailMaxCommentImages -
                  existingImages.length -
                  selectedImages.length;
              if (remaining <= 0) return;

              final picked = await _imagePicker.pickMultiImage();
              if (picked.isEmpty) return;

              setSheetState(() {
                selectedImages.addAll(picked.take(remaining));
              });
            }

            final imageCount = existingImages.length + selectedImages.length;
            final canPick = imageCount < postDetailMaxCommentImages;

            // The keyboard inset stays outside of the scroll view, so that the
            // caret is scrolled to above the keyboard and not behind it.
            return Padding(
              padding: EdgeInsets.only(
                bottom: MediaQuery.viewInsetsOf(context).bottom,
              ),
              child: SingleChildScrollView(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text(
                      title,
                      textAlign: TextAlign.center,
                      style: McTextStyles.navTitle(context),
                    ),
                    const SizedBox(height: McSpacing.md),
                    McFormSection(
                      children: [
                        McField.text(
                          controller: controller,
                          maxLines: 5,
                          placeholder: hintText,
                          maxLength: DtoLimits.commentContentMax,
                          validator: (v) => optionalMaxValidator(
                            v,
                            max: DtoLimits.commentContentMax,
                            maxMessage: AppLocalizations.of(
                              context,
                            ).postCommentTooLong(DtoLimits.commentContentMax),
                          ),
                        ),
                        if (imageCount > 0)
                          Padding(
                            padding: const EdgeInsets.all(16),
                            child: EditableImageWrap(
                              existingImages: existingImages,
                              localImages: selectedImages,
                              onRemoveExisting: (index) {
                                setSheetState(
                                  () => existingImages.removeAt(index),
                                );
                              },
                              onRemoveLocal: (index) {
                                setSheetState(
                                  () => selectedImages.removeAt(index),
                                );
                              },
                              tileSize: 72,
                            ),
                          ),
                        McListTile(
                          enabled: canPick,
                          leading: Icon(
                            CupertinoIcons.photo,
                            color: canPick
                                ? context.mc.primary
                                : context.mc.tertiaryLabel,
                          ),
                          title: Text(
                            AppLocalizations.of(context).postCreateAddImages,
                          ),
                          trailing: Text(
                            '$imageCount / $postDetailMaxCommentImages',
                          ),
                          onTap: canPick ? pickImages : null,
                        ),
                      ],
                    ),
                    const SizedBox(height: McSpacing.md),
                    McButton.primary(
                      expand: true,
                      onPressed: () => Navigator.of(context).pop(
                        CommentDraft(
                          content: controller.text,
                          existingImages: List<String>.from(existingImages),
                          newImages: List<XFile>.from(selectedImages),
                        ),
                      ),
                      child: Text(AppLocalizations.of(context).save),
                    ),
                  ],
                ),
              ),
            );
          },
        );
      },
    );
    controller.dispose();
    return result;
  }

  Future<PostDraft?> _openPostEditor({
    required String title,
    required String content,
    List<String> initialImages = const [],
    PostTagDto? initialTag,
    List<PostTagDto> availableTags = const [],
  }) async {
    final titleController = TextEditingController(text: title);
    final contentController = TextEditingController(text: content);
    final imageEntries = <EditableImageEntry>[
      for (final url in initialImages)
        EditableImageEntry(
          id: ValueKey(url),
          displayUrl: url,
          isExisting: true,
          remoteUrl: url,
        ),
    ];
    int imageIdCounter = imageEntries.length;
    PostTagDto? selectedTag = initialTag;

    final result = await showMcBottomSheet<PostDraft>(
      context: context,
      builder: (context) {
        return StatefulBuilder(
          builder: (context, setSheetState) {
            Future<void> pickImages() async {
              final picked = await _imagePicker.pickMultiImage();
              if (picked.isEmpty) return;

              setSheetState(() {
                for (final file in picked) {
                  imageEntries.add(
                    EditableImageEntry(
                      id: ValueKey('new-$imageIdCounter'),
                      displayUrl: file.path,
                      localFile: file,
                    ),
                  );
                  imageIdCounter++;
                }
              });
            }

            Future<void> selectTag() async {
              final nextTag = await showPostTagPicker(
                context,
                tags: availableTags,
                selectedTag: selectedTag,
              );
              if (!context.mounted) return;
              setSheetState(() {
                selectedTag = nextTag;
              });
            }

            return Padding(
              padding: EdgeInsets.only(
                bottom: MediaQuery.viewInsetsOf(context).bottom,
              ),
              child: PostEditorForm(
                layout: PostEditorLayout.sheet,
                headerText: AppLocalizations.of(context).postEditTitle,
                titleController: titleController,
                contentController: contentController,
                selectedTag: selectedTag,
                existingImages: const [],
                localImages: const [],
                onPickTag: availableTags.isEmpty ? null : selectTag,
                onPickImages: pickImages,
                reorderableEntries: imageEntries,
                onReorderImages: (oldIndex, newIndex) {
                  setSheetState(() {
                    // Swap: the dragged item takes the drop target's position.
                    final entry = imageEntries[oldIndex];
                    imageEntries[oldIndex] = imageEntries[newIndex];
                    imageEntries[newIndex] = entry;
                  });
                },
                onRemoveImageEntry: (id) {
                  setSheetState(() {
                    imageEntries.removeWhere((e) => e.id.toString() == id);
                  });
                },
                onSubmit: () {
                  Navigator.of(context).pop(
                    PostDraft(
                      title: titleController.text.trim(),
                      content: contentController.text.trim(),
                      reorderedEntries: List<EditableImageEntry>.from(
                        imageEntries,
                      ),
                      tag: selectedTag,
                    ),
                  );
                },
                submitLabel: AppLocalizations.of(context)
                    .notificationSaveSettings,
                tagEmptyText: availableTags.isEmpty
                    ? AppLocalizations.of(context).postCreateNoTag
                    : AppLocalizations.of(context).postCreateNoTag,
              ),
            );
          },
        );
      },
    );

    titleController.dispose();
    contentController.dispose();
    return result;
  }

  String? _validatePostDraft(
    String title,
    String content, {
    required bool hasImages,
  }) {
    final titleError = requiredMaxValidator(
      title,
      emptyMessage: AppLocalizations.of(context).postCreateTitleEmpty,
      max: DtoLimits.postTitleMax,
      maxMessage: AppLocalizations.of(context)
          .postCreateTitleTooLong(DtoLimits.postTitleMax),
    );
    if (titleError != null) return titleError;

    final contentError = optionalMaxValidator(
      content,
      max: DtoLimits.postContentMax,
      maxMessage: AppLocalizations.of(context)
          .postCreateContentTooLong(DtoLimits.postContentMax),
    );
    if (contentError != null) return contentError;
    if (content.trim().isEmpty && !hasImages) {
      return AppLocalizations.of(context).postCreateContentEmpty;
    }
    return null;
  }

  Widget _buildActionBar(
    BuildContext context,
    PostDto post,
    bool isAuthenticated,
  ) {
    return PostDetailActionBar(
      likes: post.likes ?? 0,
      dislikes: post.dislikes ?? 0,
      watch: post.watch ?? 0,
      isWorking: _isWorking,
      isLiked: _postLiked,
      isDisliked: _postDisliked,
      onShare: _shareCurrentPost,
      onLike: () {
        if (!isAuthenticated) {
          context.go(AppRoutePaths.login);
          return;
        }
        _runAction(() async {
          final res = await ref.read(postServiceProvider).likePost(post.id);
          final data = res.data;
          if (data != null) {
            setState(() {
              _postLiked = data.isLiked;
              _postDisliked = false;
              _replacePostCounts(data.likeCount, data.dislikeCount);
            });
          }
        }, reloadAll: false);
      },
      onDislike: () {
        if (!isAuthenticated) {
          context.go(AppRoutePaths.login);
          return;
        }
        _runAction(() async {
          final res = await ref.read(postServiceProvider).dislikePost(post.id);
          final data = res.data;
          if (data != null) {
            setState(() {
              _postDisliked = data.isDisliked;
              _postLiked = false;
              _replacePostCounts(data.likeCount, data.dislikeCount);
            });
          }
        }, reloadAll: false);
      },
    );
  }

  void _replacePostCounts(int likes, int dislikes) {
    final current = _post;
    if (current == null) return;
    _post = PostDto(
      id: current.id,
      title: current.title,
      content: current.content,
      images: current.images,
      createdAt: current.createdAt,
      updatedAt: current.updatedAt,
      userId: current.userId,
      author: current.author,
      likes: likes,
      dislikes: dislikes,
      isLiked: _postLiked,
      isDisliked: _postDisliked,
      watch: current.watch,
      commentsCount: current.commentsCount,
      isReview: current.isReview,
    );
  }

  int _countAllComments(List<CommentDto> comments) {
    var total = 0;
    for (final comment in comments) {
      total += 1;
      final replies = comment.repliedComments;
      if (replies != null && replies.isNotEmpty) {
        total += _countAllComments(replies);
      }
    }
    return total;
  }

  void _syncCommentReactionState(List<CommentDto> comments) {
    _likedComments.clear();
    _dislikedComments.clear();

    void visit(CommentDto comment) {
      if (comment.isLiked ?? false) {
        _likedComments.add(comment.id);
      }
      if (comment.isDisliked ?? false) {
        _dislikedComments.add(comment.id);
      }
      for (final reply in comment.repliedComments ?? const <CommentDto>[]) {
        visit(reply);
      }
    }

    for (final comment in comments) {
      visit(comment);
    }
  }

  void _applyCommentReaction(
    String commentId, {
    required bool isLiked,
    required bool isDisliked,
    required int likeCount,
    required int dislikeCount,
  }) {
    if (isLiked) {
      _likedComments.add(commentId);
    } else {
      _likedComments.remove(commentId);
    }

    if (isDisliked) {
      _dislikedComments.add(commentId);
    } else {
      _dislikedComments.remove(commentId);
    }

    _comments = _comments
        .map(
          (comment) => _replaceCommentCounts(
            comment,
            commentId,
            likeCount,
            dislikeCount,
          ),
        )
        .toList();
  }

  CommentDto _replaceCommentCounts(
    CommentDto comment,
    String commentId,
    int likeCount,
    int dislikeCount,
  ) {
    final replies = comment.repliedComments
        ?.map(
          (reply) =>
              _replaceCommentCounts(reply, commentId, likeCount, dislikeCount),
        )
        .toList();

    return CommentDto(
      id: comment.id,
      content: comment.content,
      images: comment.images,
      likes: comment.id == commentId ? likeCount : comment.likes,
      dislikes: comment.id == commentId ? dislikeCount : comment.dislikes,
      isLiked: comment.id == commentId
          ? _likedComments.contains(commentId)
          : comment.isLiked,
      isDisliked: comment.id == commentId
          ? _dislikedComments.contains(commentId)
          : comment.isDisliked,
      createdAt: comment.createdAt,
      updatedAt: comment.updatedAt,
      userId: comment.userId,
      author: comment.author,
      postId: comment.postId,
      parentCommentId: comment.parentCommentId,
      repliedComments: replies,
      isReview: comment.isReview,
    );
  }

  @override
  Widget build(BuildContext context) {
    final user = ref.watch(authControllerProvider).asData?.value.user;
    final post = _post;
    final isOwner = post != null && user != null && post.userId == user.id;
    final isAdmin = user?.role?.toLowerCase() == 'admin';
    final canDelete = post != null && (isOwner || isAdmin);

    final trailing = user == null || post == null
        ? null
        : IconButton(
            onPressed: () {
              showCupertinoModalPopup<void>(
                context: context,
                builder: (_) => McActionSheet(
                  actions: [
                    if (!isOwner)
                      McActionSheetAction(
                        isDestructiveAction: true,
                        onPressed: () {
                          Navigator.of(context).pop();
                          showReportSheet(
                            context,
                            targetType: ReportTargetType.post,
                            targetId: post.id,
                          );
                        },
                        child: const Text('举报帖子'),
                      ),
                    if (isOwner)
                      McActionSheetAction(
                        onPressed: () {
                          Navigator.of(context).pop();
                          _editPost();
                        },
                        child: Text(
                          AppLocalizations.of(context).postEditTitle,
                        ),
                      ),
                    if (canDelete)
                      McActionSheetAction(
                        isDestructiveAction: true,
                        onPressed: () {
                          Navigator.of(context).pop();
                          _deletePost();
                        },
                        child: Text(
                          AppLocalizations.of(context).postDeleteTitle,
                        ),
                      ),
                  ],
                  cancelButton: McActionSheetAction(
                    onPressed: () => Navigator.of(context).pop(),
                    child: Text(AppLocalizations.of(context).cancel),
                  ),
                ),
              );
            },
            icon: const Icon(CupertinoIcons.ellipsis, size: 22),
          );

    Widget wrapWhiteScaffold(Widget scaffold) => Theme(
      data: Theme.of(
        context,
      ).copyWith(scaffoldBackgroundColor: context.mc.background),
      child: scaffold,
    );

    if (_isLoading) {
      return wrapWhiteScaffold(
        McPageScaffold(
          backgroundColor: context.mc.background,
          title: AppLocalizations.of(context).postDetail,
          navigationBarStyle: McNavigationBarStyle.compact,
          trailing: trailing,
          slivers: const [
            AppCenteredSliver(child: CupertinoActivityIndicator(radius: 14)),
          ],
        ),
      );
    }

    if (_errorMessage != null || post == null) {
      return wrapWhiteScaffold(
        McPageScaffold(
          backgroundColor: context.mc.background,
          title: AppLocalizations.of(context).postDetail,
          navigationBarStyle: McNavigationBarStyle.compact,
          trailing: trailing,
          slivers: [
            AppCenteredSliver(
              child: PostDetailErrorView(
                message:
                    _errorMessage ??
                    AppLocalizations.of(context).detailLoadFailed,
                onRetry: _loadData,
              ),
            ),
          ],
        ),
      );
    }

    final hairline = Container(
      height: 0.5,
      color: context.mc.border.withValues(alpha: 0.45),
    );

    return wrapWhiteScaffold(
      McPageScaffold(
        backgroundColor: context.mc.background,
        title: AppLocalizations.of(context).postDetail,
        navigationBarStyle: McNavigationBarStyle.compact,
        trailing: trailing,
        onRefresh: _loadData,
        bottomBar: _buildCommentComposer(context),
        slivers: [
          SliverToBoxAdapter(
            child: GestureDetector(
              behavior: HitTestBehavior.translucent,
              onTap: () => FocusScope.of(context).unfocus(),
              child: AppResponsiveCenter(
                maxWidth: 720,
                padding: EdgeInsets.zero,
                child: Builder(
                  builder: (context) {
                    final isWide = AppResponsive.isWideTwoPane(context);
                    final actionBar = _buildActionBar(
                      context,
                      post,
                      user != null,
                    );
                    final content = Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        PostDetailHero(
                          post: post,
                          isFollowingAuthor: _isFollowingAuthor,
                          isMe: isOwner,
                          onFollowToggle: _toggleFollowAuthor,
                          onAuthorTap: post.userId == null
                              ? null
                              : () => context.push(
                                  buildPublicProfileLocation(post.userId!),
                                ),
                        ),
                        if (!isWide) actionBar,
                        const SizedBox(height: McSpacing.xs),
                        hairline,
                        Padding(
                          padding: const EdgeInsets.fromLTRB(16, 14, 16, 12),
                          child: Row(
                            children: [
                              Expanded(
                                child: Row(
                                  children: [
                                    Flexible(
                                      child: Text(
                                        AppLocalizations.of(
                                          context,
                                        ).postCommentCount(
                                          _isCommentsLoading &&
                                                  _comments.isEmpty
                                              ? (post.commentsCount ?? 0)
                                              : _countAllComments(_comments),
                                        ),
                                        style: McTextStyles.navTitle(context),
                                      ),
                                    ),
                                    if (_isCommentsLoading &&
                                        _comments.isNotEmpty) ...[
                                      const SizedBox(width: McSpacing.xs),
                                      const CupertinoActivityIndicator(
                                        radius: 8,
                                      ),
                                    ],
                                  ],
                                ),
                              ),
                              McSegmentedControl<String>(
                                groupValue: _commentSort,
                                children: {
                                  'recent': Text(
                                    AppLocalizations.of(
                                      context,
                                    ).postCommentSortNewest,
                                  ),
                                  'hot': Text(
                                    AppLocalizations.of(
                                      context,
                                    ).postCommentSortHot,
                                  ),
                                },
                                onValueChanged: (v) {
                                  if (v != null && v != _commentSort) {
                                    setState(() => _commentSort = v);
                                    _loadComments();
                                  }
                                },
                              ),
                            ],
                          ),
                        ),
                        hairline,
                        if (_comments.isEmpty && _isCommentsLoading)
                          const Padding(
                            padding: EdgeInsets.all(McSpacing.xl),
                            child: Center(
                              child: CupertinoActivityIndicator(radius: 10),
                            ),
                          )
                        else if (_comments.isEmpty)
                          Padding(
                            padding: const EdgeInsets.all(McSpacing.md),
                            child: McEmpty.placeholder(
                              icon: CupertinoIcons.chat_bubble,
                              title: AppLocalizations.of(context).postNoComments,
                              description: AppLocalizations.of(
                                context,
                              ).postEmptyCommentCTA,
                            ),
                          )
                        else
                          for (var i = 0; i < _comments.length; i++) ...[
                            if (i > 0) hairline,
                            PostDetailCommentThread(
                              comment: _comments[i],
                              currentUserId: user?.id,
                              onAuthorTapForUser: (id) =>
                                  context.push(buildPublicProfileLocation(id)),
                              onReply: () => _startReply(_comments[i]),
                              onEdit: user?.id == _comments[i].userId
                                  ? () => _editComment(_comments[i])
                                  : null,
                              onDelete: user?.id == _comments[i].userId
                                  ? () => _deleteComment(_comments[i])
                                  : null,
                              onReport: user != null
                                  ? (comment) => showReportSheet(
                                      context,
                                      targetType: ReportTargetType.comment,
                                      targetId: comment.id,
                                    )
                                  : null,
                              likedComments: _likedComments,
                              dislikedComments: _dislikedComments,
                              onLike: () {
                                if (user == null) {
                                  context.go(AppRoutePaths.login);
                                  return;
                                }
                                final c = _comments[i];
                                _runAction(() async {
                                  final res = await _commentService.likeComment(
                                    c.id,
                                  );
                                  final data = res.data;
                                  if (data != null) {
                                    setState(() {
                                      _applyCommentReaction(
                                        c.id,
                                        isLiked: data.isLiked,
                                        isDisliked: data.isDisliked,
                                        likeCount: data.likeCount,
                                        dislikeCount: data.dislikeCount,
                                      );
                                    });
                                  }
                                }, reloadAll: false);
                              },
                              onDislike: () {
                                if (user == null) {
                                  context.go(AppRoutePaths.login);
                                  return;
                                }
                                final c = _comments[i];
                                _runAction(() async {
                                  final res = await _commentService
                                      .dislikeComment(c.id);
                                  final data = res.data;
                                  if (data != null) {
                                    setState(() {
                                      _applyCommentReaction(
                                        c.id,
                                        isLiked: data.isLiked,
                                        isDisliked: data.isDisliked,
                                        likeCount: data.likeCount,
                                        dislikeCount: data.dislikeCount,
                                      );
                                    });
                                  }
                                }, reloadAll: false);
                              },
                              onReplyChild: _startReply,
                              onEditChild: _editComment,
                              onDeleteChild: _deleteComment,
                              onLikeChild: (child) {
                                if (user == null) {
                                  context.go(AppRoutePaths.login);
                                  return;
                                }
                                _runAction(() async {
                                  final res = await _commentService.likeComment(
                                    child.id,
                                  );
                                  final data = res.data;
                                  if (data != null) {
                                    setState(() {
                                      _applyCommentReaction(
                                        child.id,
                                        isLiked: data.isLiked,
                                        isDisliked: data.isDisliked,
                                        likeCount: data.likeCount,
                                        dislikeCount: data.dislikeCount,
                                      );
                                    });
                                  }
                                }, reloadAll: false);
                              },
                              onDislikeChild: (child) {
                                if (user == null) {
                                  context.go(AppRoutePaths.login);
                                  return;
                                }
                                _runAction(() async {
                                  final res = await _commentService
                                      .dislikeComment(child.id);
                                  final data = res.data;
                                  if (data != null) {
                                    setState(() {
                                      _applyCommentReaction(
                                        child.id,
                                        isLiked: data.isLiked,
                                        isDisliked: data.isDisliked,
                                        likeCount: data.likeCount,
                                        dislikeCount: data.dislikeCount,
                                      );
                                    });
                                  }
                                }, reloadAll: false);
                              },
                            ),
                          ],
                      ],
                    );

                    if (!isWide) {
                      return content;
                    }

                    return AppTwoPane(
                      key: const ValueKey('post-detail-responsive-two-pane'),
                      primary: content,
                      secondary: actionBar,
                    );
                  },
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildCommentComposer(BuildContext context) {
    final replyName = _replyTarget?.author?.name?.trim();
    return PostDetailCommentComposer(
      controller: _commentController,
      localImages: const [],
      isWorking: _isWorking,
      uploadProgress: _commentUploadProgress,
      replyTargetName: _replyTarget == null ? null : (replyName ?? ''),
      onCancelReply: _replyTarget == null
          ? null
          : () => setState(() => _replyTarget = null),
      onPickImages:
          _isWorking ||
              _commentImageEntries.length >= postDetailMaxCommentImages
          ? null
          : _pickCommentImages,
      onRemoveLocal: (_) {},
      // unused in reorderable mode
      onSubmit: _submitComment,
      reorderableEntries: _commentImageEntries,
      onReorderImages: _isWorking ? null : _reorderCommentImages,
      onRemoveImageEntry: _isWorking ? null : _removeCommentImageEntry,
    );
  }
}
