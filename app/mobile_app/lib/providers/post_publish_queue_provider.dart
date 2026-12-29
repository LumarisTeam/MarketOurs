import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../models/post.dart';
import '../services/error_messages.dart';
import '../services/file_service.dart';
import '../services/image_compression_service.dart';
import 'post_feed_provider.dart';

enum PendingPostStatus { compressing, uploading, publishing, failed }

class PendingPostTask {
  const PendingPostTask({
    required this.id,
    required this.title,
    required this.content,
    required this.userId,
    required this.localImages,
    required this.status,
    required this.progress,
    this.tagId,
    this.tagName,
    this.uploadedUrls,
    this.uploadKey,
    this.error,
  });

  final String id;
  final String title;
  final String content;
  final String userId;
  final String? tagId;
  final String? tagName;
  final List<XFile> localImages;
  final List<String>? uploadedUrls;
  final String? uploadKey;
  final PendingPostStatus status;
  final double progress;
  final String? error;

  PendingPostTask copyWith({
    List<String>? uploadedUrls,
    String? uploadKey,
    PendingPostStatus? status,
    double? progress,
    String? error,
    bool clearError = false,
  }) {
    return PendingPostTask(
      id: id,
      title: title,
      content: content,
      userId: userId,
      tagId: tagId,
      tagName: tagName,
      localImages: localImages,
      uploadedUrls: uploadedUrls ?? this.uploadedUrls,
      uploadKey: uploadKey ?? this.uploadKey,
      status: status ?? this.status,
      progress: progress ?? this.progress,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

final postPublishQueueProvider =
    NotifierProvider<PostPublishQueueNotifier, List<PendingPostTask>>(
      PostPublishQueueNotifier.new,
    );

class PostPublishQueueNotifier extends Notifier<List<PendingPostTask>> {
  final _fileService = FileService();
  var _counter = 0;

  @override
  List<PendingPostTask> build() => const [];

  String enqueue({
    required String title,
    required String content,
    required String userId,
    required List<XFile> localImages,
    String? tagId,
    String? tagName,
  }) {
    final id = 'pending-${DateTime.now().microsecondsSinceEpoch}-${_counter++}';
    final task = PendingPostTask(
      id: id,
      title: title,
      content: content,
      userId: userId,
      tagId: tagId,
      tagName: tagName,
      localImages: List.unmodifiable(localImages),
      status: localImages.isNotEmpty
          ? PendingPostStatus.compressing
          : PendingPostStatus.publishing,
      progress: 0,
    );
    state = [task, ...state];
    unawaited(_runTask(id));
    return id;
  }

  void retry(String id) {
    final task = _find(id);
    if (task == null || task.status != PendingPostStatus.failed) return;
    unawaited(_runTask(id));
  }

  void dismiss(String id) {
    state = state.where((t) => t.id != id).toList(growable: false);
  }

  PendingPostTask? _find(String id) {
    for (final task in state) {
      if (task.id == id) return task;
    }
    return null;
  }

  void _update(String id, PendingPostTask Function(PendingPostTask) updater) {
    state = [
      for (final task in state) task.id == id ? updater(task) : task,
    ];
  }

  Future<void> _runTask(String id) async {
    final initial = _find(id);
    if (initial == null) return;

    final compressed = <CompressedImage>[];
    try {
      var uploadedUrls = initial.uploadedUrls;
      var uploadKey = initial.uploadKey;

      if (initial.localImages.isNotEmpty && uploadedUrls == null) {
        _update(
          id,
          (t) => t.copyWith(
            status: PendingPostStatus.compressing,
            progress: 0,
            clearError: true,
          ),
        );

        final results = await Future.wait([
          _fileService.getUploadKey().then(
            (r) => (r.data?['key'] as String?) ?? '',
          ),
          ImageCompressionService.compressAll(
            initial.localImages,
            quality: ImageCompressionService.postImageQuality,
            maxWidth: ImageCompressionService.postMaxWidth,
            maxHeight: ImageCompressionService.postMaxHeight,
          ),
        ]);

        if (_find(id) == null) return;
        uploadKey = results[0] as String?;
        if (uploadKey?.isEmpty == true) uploadKey = null;
        compressed.addAll(results[1] as List<CompressedImage>);

        _update(
          id,
          (t) => t.copyWith(
            status: PendingPostStatus.uploading,
            progress: 0.05,
            uploadKey: uploadKey,
          ),
        );

        final uploadResult = await _fileService.uploadImagesSmart(
          compressed.map(ImageCompressionService.toXFile).toList(),
          key: uploadKey,
          onProgress: (fraction) {
            if (_find(id) != null) {
              _update(
                id,
                (t) => t.copyWith(progress: fraction.clamp(0.05, 1.0)),
              );
            }
          },
        );

        if (_find(id) == null) return;
        uploadedUrls = uploadResult.urls;
        uploadKey = uploadResult.uploadKey;
        _update(
          id,
          (t) => t.copyWith(
            uploadedUrls: uploadedUrls,
            uploadKey: uploadKey,
            progress: 1.0,
          ),
        );
      }

      final beforePublish = _find(id);
      if (beforePublish == null) return;
      _update(
        id,
        (t) => t.copyWith(
          status: PendingPostStatus.publishing,
          progress: 1.0,
          clearError: true,
        ),
      );

      final response = await ref
          .read(postServiceProvider)
          .createPost(
            PostCreateDto(
              title: beforePublish.title,
              content: beforePublish.content,
              images: uploadedUrls ?? const [],
              userId: beforePublish.userId,
              uploadKey: uploadKey,
              tagId: beforePublish.tagId,
            ),
          );

      final post = response.data;
      if (post == null) {
        throw Exception(response.message ?? '发布失败');
      }

      dismiss(id);
      ref.read(homeFeedProvider.notifier).prependPost(post);
      final tagId = post.tagId;
      if (tagId != null && tagId.isNotEmpty) {
        ref.read(tagFeedProvider(tagId).notifier).prependPost(post);
      }
    } catch (error) {
      if (_find(id) == null) return;
      _update(
        id,
        (t) => t.copyWith(
          status: PendingPostStatus.failed,
          error: extractErrorFromException(error),
        ),
      );
    } finally {
      await ImageCompressionService.cleanup(compressed);
    }
  }
}
