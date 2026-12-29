import 'dart:io';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show LinearProgressIndicator;

import '../providers/post_publish_queue_provider.dart';

class PendingPostBannerSliver extends ConsumerWidget {
  const PendingPostBannerSliver({super.key, this.tagId});

  final String? tagId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final allTasks = ref.watch(postPublishQueueProvider);
    final tasks = tagId == null
        ? allTasks
        : allTasks.where((t) => t.tagId == tagId).toList(growable: false);

    if (tasks.isEmpty) {
      return const SliverToBoxAdapter(child: SizedBox.shrink());
    }

    return SliverToBoxAdapter(
      child: McResponsiveCenter(
        padding: McResponsive.sliverPagePadding(
          context,
          top: McSpacing.xs,
          bottom: McSpacing.sm,
        ),
        child: Column(
          children: [
            for (var i = 0; i < tasks.length; i++) ...[
              if (i > 0) const SizedBox(height: McSpacing.sm),
              _PendingPostCard(task: tasks[i]),
            ],
          ],
        ),
      ),
    );
  }
}

class _PendingPostCard extends ConsumerWidget {
  const _PendingPostCard({required this.task});

  final PendingPostTask task;

  String _statusLabel() {
    return switch (task.status) {
      PendingPostStatus.compressing => '正在处理图片…',
      PendingPostStatus.uploading =>
        '正在上传图片 ${(task.progress * 100).round()}%',
      PendingPostStatus.publishing => '正在发帖…',
      PendingPostStatus.failed => '发布失败',
    };
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final mc = context.mc;
    final isFailed = task.status == PendingPostStatus.failed;
    final thumbs = task.localImages.take(3).toList(growable: false);
    final extraCount = task.localImages.length - thumbs.length;
    final barValue = switch (task.status) {
      PendingPostStatus.compressing => 0.08,
      PendingPostStatus.publishing => 0.98,
      PendingPostStatus.uploading => task.progress.clamp(0.08, 1.0),
      PendingPostStatus.failed => 0.0,
    };

    return Container(
      padding: const EdgeInsets.all(McSpacing.md),
      decoration: BoxDecoration(
        color: isFailed ? mc.destructive.withValues(alpha: 0.06) : mc.card,
        borderRadius: BorderRadius.circular(18),
        border: Border.all(
          color: isFailed
              ? mc.destructive.withValues(alpha: 0.35)
              : mc.primary.withValues(alpha: 0.25),
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              if (isFailed)
                Icon(
                  CupertinoIcons.exclamationmark_circle_fill,
                  size: 16,
                  color: mc.destructive,
                )
              else
                const CupertinoActivityIndicator(radius: 8),
              const SizedBox(width: McSpacing.xs),
              Expanded(
                child: Text(
                  _statusLabel(),
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                    color: isFailed ? mc.destructive : mc.primary,
                  ),
                ),
              ),
              if (isFailed) ...[
                CupertinoButton(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 4,
                  ),
                  minimumSize: Size.zero,
                  onPressed: () => ref
                      .read(postPublishQueueProvider.notifier)
                      .retry(task.id),
                  child: Text(
                    '重试',
                    style: TextStyle(
                      fontSize: 13,
                      fontWeight: FontWeight.w600,
                      color: mc.primary,
                    ),
                  ),
                ),
                CupertinoButton(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 6,
                    vertical: 4,
                  ),
                  minimumSize: Size.zero,
                  onPressed: () => ref
                      .read(postPublishQueueProvider.notifier)
                      .dismiss(task.id),
                  child: Icon(
                    CupertinoIcons.xmark,
                    size: 15,
                    color: mc.secondaryLabel,
                  ),
                ),
              ],
            ],
          ),
          const SizedBox(height: McSpacing.xs),
          Text(
            task.title,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: mc.textBody.copyWith(
              fontSize: 15,
              fontWeight: FontWeight.w600,
            ),
          ),
          if (isFailed && task.error != null) ...[
            const SizedBox(height: 4),
            Text(
              task.error!,
              maxLines: 2,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(fontSize: 12, color: mc.destructive),
            ),
          ],
          if (thumbs.isNotEmpty) ...[
            const SizedBox(height: McSpacing.xs),
            Row(
              children: [
                for (var i = 0; i < thumbs.length; i++) ...[
                  if (i > 0) const SizedBox(width: 6),
                  ClipRRect(
                    borderRadius: BorderRadius.circular(8),
                    child: SizedBox(
                      width: 44,
                      height: 44,
                      child: Stack(
                        fit: StackFit.expand,
                        children: [
                          Image.file(
                            File(thumbs[i].path),
                            fit: BoxFit.cover,
                            cacheWidth: 120,
                          ),
                          if (i == thumbs.length - 1 && extraCount > 0)
                            Container(
                              color: const Color(0x88000000),
                              alignment: Alignment.center,
                              child: Text(
                                '+$extraCount',
                                style: const TextStyle(
                                  color: Color(0xFFFFFFFF),
                                  fontSize: 12,
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                            ),
                        ],
                      ),
                    ),
                  ),
                ],
              ],
            ),
          ],
          if (!isFailed) ...[
            const SizedBox(height: McSpacing.sm),
            ClipRRect(
              borderRadius: BorderRadius.circular(4),
              child: LinearProgressIndicator(
                value: barValue,
                minHeight: 4,
                backgroundColor: mc.primary.withValues(alpha: 0.14),
                valueColor: AlwaysStoppedAnimation<Color>(mc.primary),
              ),
            ),
          ],
        ],
      ),
    );
  }
}
