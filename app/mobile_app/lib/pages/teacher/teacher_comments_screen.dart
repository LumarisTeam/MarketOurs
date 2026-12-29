import 'dart:async';
import 'dart:math' as math;

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton;
import 'package:mobile_app/l10n/app_localizations.dart';

import '../../components/app_avatar.dart';
import '../../components/app_skeletons.dart';
import '../../components/thread_feed_item.dart';
import '../../components/teacher_comment_actions.dart';
import '../../models/teacher_comment.dart';
import '../../providers/auth_provider.dart';
import '../../providers/post_feed_provider.dart';
import '../../router/app_router.dart';
import '../../services/error_messages.dart';
import '../../services/teacher_comment_service.dart';
import '../../utils/date_formatters.dart';

class TeacherCommentsScreen extends ConsumerStatefulWidget {
  const TeacherCommentsScreen({super.key, this.courseName});

  final String? courseName;

  @override
  ConsumerState<TeacherCommentsScreen> createState() =>
      _TeacherCommentsScreenState();
}

class _TeacherCommentsScreenState extends ConsumerState<TeacherCommentsScreen> {
  static const _commentMaxLength = 2000;
  static const _pageSize = 20;

  /// Lines the title and the controls up with AppSliverSection, whose maximum
  /// width does not include the page margins.
  static const _pageMaxWidth = 720 + 2 * McSpacing.xl;

  late final TeacherCommentService _service;
  String? get _courseName => widget.courseName?.trim();
  bool get _isDetail => widget.courseName != null;
  List<CourseCommentSummary> _courses = const [];
  CourseCommentSummary? _summary;
  String? _loadError;
  int _requestId = 0;
  bool _failedAppend = false;
  late final ScrollController _scrollController;
  final _searchController = TextEditingController();
  final _teacherController = TextEditingController();
  final _courseController = TextEditingController();
  final _commentController = TextEditingController();

  List<TeacherCommentItem> _comments = const [];
  String _activeKeyword = '';
  int _page = 1;
  int _star = 5;
  bool _hasMore = false;
  bool _isLoading = false;
  bool _isLoadingMore = false;

  @override
  void dispose() {
    _requestId++;
    _scrollController
      ..removeListener(_handleScroll)
      ..dispose();
    _searchController.dispose();
    _teacherController.dispose();
    _courseController.dispose();
    _commentController.dispose();
    super.dispose();
  }

  @override
  void initState() {
    super.initState();
    _service = ref.read(teacherCommentServiceProvider);
    _courseController.text = _courseName ?? '';
    _scrollController = ScrollController()..addListener(_handleScroll);
    _loadComments('');
  }

  void _handleScroll() {
    if (!_scrollController.hasClients) {
      return;
    }

    final position = _scrollController.position;
    if (position.pixels >= position.maxScrollExtent - 480) {
      _loadMore();
    }
  }

  Future<void> _loadMore() async {
    if (!_hasMore || _isLoading || _isLoadingMore || _loadError != null) {
      return;
    }
    await _loadComments(_activeKeyword, append: true);
  }

  Future<void> _loadComments(String keyword, {bool append = false}) async {
    if (append && (_isLoading || _isLoadingMore)) return;
    final requestId = ++_requestId;
    final nextKeyword = keyword.trim();
    final nextPage = append ? _page + 1 : 1;
    setState(() {
      if (!append && _activeKeyword != nextKeyword) {
        _courses = const [];
        _page = 1;
        _hasMore = false;
      }
      _activeKeyword = nextKeyword;
      _loadError = null;
      _isLoading = !append;
      _isLoadingMore = append;
    });
    try {
      if (_isDetail) {
        if (_courseName == null || _courseName!.isEmpty) {
          throw StateError(
            AppLocalizations.of(context).teacherCommentsCourseRequired,
          );
        }
        final reviewsFuture = _service.getCourseComments(
          _courseName!,
          page: nextPage,
          pageSize: _pageSize,
        );
        final summaryFuture = append
            ? Future<CourseCommentSummary?>.value(null)
            : _service
                  .getCourseSummary(_courseName!)
                  .then((response) => response.data);
        final (reviewsResponse, summary) = await (
          reviewsFuture,
          summaryFuture,
        ).wait;
        if (!mounted || requestId != _requestId) return;
        final data = reviewsResponse.data;
        setState(() {
          _comments = append
              ? [..._comments, ...?data?.items]
              : data?.items ?? [];
          if (!append) _summary = summary;
          _hasMore = data?.hasNextPage ?? false;
          _page = nextPage;
        });
      } else {
        final response = await _service.getCourses(
          keyword: nextKeyword,
          page: nextPage,
          pageSize: _pageSize,
        );
        if (!mounted || requestId != _requestId) return;
        final data = response.data;
        setState(() {
          _courses = append
              ? [..._courses, ...?data?.items]
              : data?.items ?? [];
          _hasMore = data?.hasNextPage ?? false;
          _page = nextPage;
        });
      }
    } catch (error) {
      if (!mounted || requestId != _requestId) return;
      setState(() {
        _loadError = extractErrorFromException(error);
        _failedAppend = append;
      });
    } finally {
      if (mounted && requestId == _requestId) {
        setState(() {
          _isLoading = false;
          _isLoadingMore = false;
        });
      }
    }
  }

  Future<void> _openCourse(CourseCommentSummary course) async {
    await context.push(
      Uri(
        path: AppRoutePaths.courseComments,
        queryParameters: {'courseName': course.courseName},
      ).toString(),
    );
    if (mounted) await _loadComments(_activeKeyword);
  }

  Future<bool> _submit() async {
    final l10n = AppLocalizations.of(context);
    final authState = ref.read(authControllerProvider).asData?.value;
    final user = authState?.user;
    if (user == null) {
      context.go(AppRoutePaths.login);
      return false;
    }

    final teacherName =
        (_teacherController.text.trim().isNotEmpty
                ? _teacherController.text
                : '')
            .trim();
    final courseName = _courseController.text.trim();
    final comment = _commentController.text.trim();

    if (teacherName.isEmpty) {
      await McFeedback.showError(
        context,
        message: l10n.teacherCommentsTeacherRequired,
      );
      return false;
    }
    if (courseName.isEmpty) {
      await McFeedback.showError(
        context,
        message: l10n.teacherCommentsCourseRequired,
      );
      return false;
    }
    if (comment.length > _commentMaxLength) {
      await McFeedback.showError(
        context,
        message: l10n.teacherCommentsCommentTooLong(_commentMaxLength),
      );
      return false;
    }

    try {
      await _service.createTeacherComment(
        CreateTeacherCommentRequest(
          teacherName: teacherName,
          courseName: courseName,
          comment: comment.isEmpty ? null : comment,
          star: _star,
        ),
      );
      if (!mounted) return false;
      _teacherController.clear();
      _courseController.text = _courseName ?? '';
      _commentController.clear();
      setState(() => _star = 5);
      await McFeedback.showSuccess(
        context,
        message: l10n.teacherCommentsSubmitted,
      );
      await _loadComments(_activeKeyword);
      return true;
    } catch (error) {
      if (!mounted) return false;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    }
    return false;
  }

  Future<void> _editComment(TeacherCommentItem comment) =>
      showTeacherCommentEditDialog(
        context,
        _service,
        comment,
        onSaved: () => _loadComments(_activeKeyword),
      );

  Future<void> _deleteComment(TeacherCommentItem comment) =>
      confirmDeleteTeacherComment(
        context,
        _service,
        comment,
        onDeleted: () => _loadComments(_activeKeyword),
      );

  Future<void> _openSubmitDialog() async {
    await showMcBottomSheet<void>(
      context: context,
      contentPadding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
      scrollable: true,
      builder: (dialogContext) {
        var localStar = _star;
        var localSubmitting = false;
        return StatefulBuilder(
          builder: (context, setDialogState) {
            return _SubmitDialogContent(
              teacherController: _teacherController,
              courseController: _courseController,
              commentController: _commentController,
              star: localStar,
              isAuthenticated:
                  ref.read(authControllerProvider).asData?.value.user != null,
              isSubmitting: localSubmitting,
              onStarChanged: (value) {
                setDialogState(() => localStar = value);
                setState(() => _star = value);
              },
              onSubmit: () async {
                setDialogState(() => localSubmitting = true);
                final success = await _submit();
                if (!dialogContext.mounted) return;
                if (success) {
                  Navigator.of(dialogContext).pop();
                } else {
                  setDialogState(() => localSubmitting = false);
                }
              },
            );
          },
        );
      },
    );
  }

  Widget _buildBox(Widget child, {double top = 0, double bottom = 0}) =>
      SliverToBoxAdapter(
        child: McResponsiveCenter(
          maxWidth: _pageMaxWidth,
          padding: McResponsive.sliverPagePadding(
            context,
            top: top,
            bottom: bottom,
          ),
          child: SizedBox(width: double.infinity, child: child),
        ),
      );

  Widget _buildCentered(Widget child) => McSliverCenter(
    child: McResponsiveCenter(
      maxWidth: _pageMaxWidth,
      padding: McResponsive.sliverPagePadding(
        context,
        top: 0,
        bottom: McSpacing.xl,
      ),
      child: child,
    ),
  );

  @override
  Widget build(BuildContext context) {
    ref.listen<NavigationRefreshEvent?>(navigationRefreshTargetProvider, (
      _,
      event,
    ) {
      if (event?.index == 1 && mounted) {
        unawaited(_loadComments(_activeKeyword));
      }
    });
    final l10n = AppLocalizations.of(context);
    final currentUserId = ref
        .watch(authControllerProvider)
        .asData
        ?.value
        .user
        ?.id;
    final isEmpty = _isDetail ? _comments.isEmpty : _courses.isEmpty;
    final loadError = _loadError;
    return McPageScaffold(
      title: _isDetail ? _courseName ?? '' : l10n.teacherCommentsTitle,
      navigationBarStyle: _isDetail
          ? McNavigationBarStyle.compact
          : McNavigationBarStyle.large,
      maxContentWidth: _pageMaxWidth,
      scrollController: _scrollController,
      onRefresh: () => _loadComments(_activeKeyword),
      onBackPressed: _isDetail
          ? () => context.canPop()
                ? context.pop()
                : context.go(AppRoutePaths.teacherComments)
          : null,
      trailing: IconButton(
        color: context.mc.primary,
        icon: const Icon(CupertinoIcons.plus),
        tooltip: l10n.teacherCommentsCreateTitle,
        onPressed: _openSubmitDialog,
      ),
      slivers: [
        if (!_isDetail)
          _buildBox(
            top: McSpacing.md,
            bottom: McSpacing.sm,
            McSearchField(
              key: const ValueKey('teacher-comments-search-field'),
              controller: _searchController,
              placeholder: l10n.teacherCommentsSearchPlaceholder,
              onSubmitted: (value) => _loadComments(value),
              onChanged: (value) {
                if (value.trim().isEmpty && _activeKeyword.isNotEmpty) {
                  _loadComments('');
                }
              },
            ),
          ),
        AppSliverSkeletonGate(
          key: ValueKey(
            'teacher-comments-gate-${_isDetail ? _courseName : 'courses'}',
          ),
          isLoading: _isLoading,
          skeletonSliverBuilder: (_) => _isDetail
              ? CourseDetailSkeletonSlivers(semanticLabel: l10n.postLoading)
              : CourseListSkeletonSliver(semanticLabel: l10n.postLoading),
          sliverBuilder: (_) => SliverMainAxisGroup(
            slivers: [
              if (_isDetail && _summary != null && _summary!.totalCount > 0)
                _buildBox(
                  top: McSpacing.md,
                  bottom: McSpacing.xl,
                  CourseRatingSummary(summary: _summary!),
                ),
              if (isEmpty)
                _buildCentered(
                  loadError != null
                      ? McEmpty.retry(
                          title: l10n.loadingFailed,
                          description: loadError,
                          retryLabel: l10n.retry,
                          onRetry: () => _loadComments(
                            _activeKeyword,
                            append: _failedAppend,
                          ),
                          card: false,
                        )
                      : McEmpty.placeholder(
                          icon: CupertinoIcons.book,
                          title: _isDetail
                              ? l10n.teacherCommentsNoApprovedComments
                              : l10n.courseCommentsEmpty,
                          description: _isDetail
                              ? l10n.courseCommentsAllTeachers
                              : l10n.teacherCommentsSearchFirst,
                          card: false,
                        ),
                )
              else if (_isDetail) ...[
                _buildBox(
                  McSectionHeader(title: Text(l10n.teacherCommentsTotalCount)),
                ),
                SliverLayoutBuilder(
                  key: const ValueKey('teacher-comment-feed-columns-1'),
                  builder: (context, constraints) {
                    final side = math.max(
                      0.0,
                      (constraints.crossAxisExtent - 720) / 2,
                    );
                    return SliverPadding(
                      padding: EdgeInsets.fromLTRB(side, 0, side, McSpacing.xl),
                      sliver: SliverList.builder(
                        itemCount: _comments.length,
                        itemBuilder: (context, index) {
                          final comment = _comments[index];
                          return _CommentCard(
                            key: ValueKey(comment.key),
                            comment: comment,
                            isMine:
                                currentUserId != null &&
                                comment.userId == currentUserId,
                            onEdit: () => _editComment(comment),
                            onDelete: () => _deleteComment(comment),
                          );
                        },
                      ),
                    );
                  },
                ),
              ] else ...[
                SliverLayoutBuilder(
                  builder: (context, constraints) {
                    final side = math.max(
                      0.0,
                      (constraints.crossAxisExtent - 720) / 2,
                    );
                    return SliverPadding(
                      padding: EdgeInsets.fromLTRB(side, 0, side, McSpacing.xs),
                      sliver: SliverList.builder(
                        itemCount: _courses.length,
                        itemBuilder: (context, index) {
                          final course = _courses[index];
                          return CourseSummaryCard(
                            key: ValueKey(course.courseName),
                            course: course,
                            onTap: () => _openCourse(course),
                          );
                        },
                      ),
                    );
                  },
                ),
                _buildBox(
                  top: McSpacing.xs,
                  bottom: McSpacing.xl,
                  Text(
                    l10n.courseCommentsAllTeachers,
                    style: McTextStyles.footnote(context),
                  ),
                ),
              ],
              if (_isLoadingMore)
                AppSliverDelayedReveal(
                  sliverBuilder: (_) => _isDetail
                      ? SliverLayoutBuilder(
                          builder: (context, constraints) {
                            final side = math.max(
                              0.0,
                              (constraints.crossAxisExtent - 720) / 2,
                            );
                            return SliverPadding(
                              padding: EdgeInsets.fromLTRB(
                                side,
                                0,
                                side,
                                McSpacing.xl,
                              ),
                              sliver: const SliverToBoxAdapter(
                                child: TeacherCommentSkeleton(),
                              ),
                            );
                          },
                        )
                      : const CourseListSkeletonSliver(itemCount: 2),
                ),
              if (loadError != null && !isEmpty)
                _buildBox(
                  bottom: McSpacing.xl,
                  Column(
                    children: [
                      Text(
                        loadError,
                        textAlign: TextAlign.center,
                        style: McTextStyles.footnote(context),
                      ),
                      McButton.ghost(
                        onPressed: () => _loadComments(
                          _activeKeyword,
                          append: _failedAppend,
                        ),
                        child: Text(l10n.retry),
                      ),
                    ],
                  ),
                ),
              if (_hasMore && !_isLoadingMore && loadError == null)
                _buildBox(
                  bottom: McSpacing.xl,
                  Center(
                    child: McButton.ghost(
                      onPressed: _loadMore,
                      child: Text(l10n.postLoadMore),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ],
    );
  }
}

class CourseSummaryCard extends StatelessWidget {
  const CourseSummaryCard({
    super.key,
    required this.course,
    required this.onTap,
  });
  final CourseCommentSummary course;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final browse = McContextMenuAction(
      label: l10n.teacherCommentsBrowse,
      icon: CupertinoIcons.text_bubble,
      onPressed: onTap,
    );
    return ThreadFeedItem(
      leading: Container(
        width: 36,
        height: 36,
        decoration: BoxDecoration(
          color: context.mc.secondary,
          shape: BoxShape.circle,
        ),
        child: Icon(CupertinoIcons.book, size: 20, color: context.mc.primary),
      ),
      heading: Text(course.courseName, style: McTextStyles.navTitle(context)),
      onTap: onTap,
      actions: [
        browse,
        McContextMenuAction(
          label: CupertinoLocalizations.of(context).copyButtonLabel,
          icon: CupertinoIcons.doc_on_doc,
          onPressed: () =>
              Clipboard.setData(ClipboardData(text: course.courseName)),
        ),
      ],
      swipeActions: [
        McSwipeActionItem(
          label: browse.label,
          icon: browse.icon,
          onPressed: onTap,
        ),
      ],
      child: Text(
        '${course.averageStar.toStringAsFixed(1)} / 5 · ${l10n.courseCommentsCount(course.totalCount)}',
        style: context.mc.textMuted,
      ),
    );
  }
}

class CourseRatingSummary extends StatelessWidget {
  const CourseRatingSummary({super.key, required this.summary});
  final CourseCommentSummary summary;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final style = McTextStyles.footnote(context);
    final sideWidth = MediaQuery.textScalerOf(context).scale(36);
    return McSection(
      header: Text(l10n.courseCommentsDistribution),
      footer: Text(l10n.courseCommentsAllTeachers),
      children: [
        Padding(
          padding: const EdgeInsets.all(McSpacing.md),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                '${l10n.teacherCommentsAverageStar}: ${summary.averageStar.toStringAsFixed(1)} / 5',
                style: McTextStyles.sectionTitle(context),
              ),
              Text(l10n.courseCommentsCount(summary.totalCount), style: style),
              const SizedBox(height: McSpacing.sm),
              for (final item in summary.starDistribution.reversed)
                Semantics(
                  label:
                      '${item.star} / 5: ${l10n.courseCommentsCount(item.count)}',
                  child: Padding(
                    padding: const EdgeInsets.symmetric(vertical: 4),
                    child: Row(
                      children: [
                        SizedBox(
                          width: sideWidth,
                          child: Text('${item.star} ★', style: style),
                        ),
                        Expanded(
                          child: Container(
                            height: 8,
                            decoration: BoxDecoration(
                              color: context.mc.secondary,
                              borderRadius: McRadii.xsBorder,
                            ),
                            child: FractionallySizedBox(
                              alignment: Alignment.centerLeft,
                              widthFactor: summary.totalCount == 0
                                  ? 0
                                  : (item.count / summary.totalCount).clamp(
                                      0,
                                      1,
                                    ),
                              child: DecoratedBox(
                                decoration: BoxDecoration(
                                  color: context.mc.primary,
                                  borderRadius: McRadii.xsBorder,
                                ),
                              ),
                            ),
                          ),
                        ),
                        SizedBox(
                          width: sideWidth,
                          child: Text(
                            '${item.count}',
                            textAlign: TextAlign.right,
                            style: style,
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
            ],
          ),
        ),
      ],
    );
  }
}

class _SubmitDialogContent extends StatelessWidget {
  const _SubmitDialogContent({
    required this.teacherController,
    required this.courseController,
    required this.commentController,
    required this.star,
    required this.isAuthenticated,
    required this.isSubmitting,
    required this.onStarChanged,
    required this.onSubmit,
  });

  final TextEditingController teacherController;
  final TextEditingController courseController;
  final TextEditingController commentController;
  final int star;
  final bool isAuthenticated;
  final bool isSubmitting;
  final ValueChanged<int> onStarChanged;
  final Future<void> Function() onSubmit;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          l10n.teacherCommentsCreateTitle,
          textAlign: TextAlign.center,
          style: McTextStyles.navTitle(context),
        ),
        const SizedBox(height: McSpacing.md),
        if (!isAuthenticated) ...[
          Text(
            l10n.teacherCommentsCreateSubtitle,
            textAlign: TextAlign.center,
            style: McTextStyles.footnote(context),
          ),
          const SizedBox(height: McSpacing.md),
          McButton.primary(
            expand: true,
            onPressed: () => context.go(AppRoutePaths.login),
            child: Text(l10n.teacherCommentsLoginRequired),
          ),
        ] else ...[
          McFormSection(
            footer: Text(l10n.teacherCommentsCreateSubtitle),
            children: [
              McField.text(
                controller: teacherController,
                placeholder: l10n.teacherCommentsTeacherPlaceholder,
                prefix: const Icon(CupertinoIcons.person),
                textInputAction: TextInputAction.next,
              ),
              McField.text(
                controller: courseController,
                placeholder: l10n.teacherCommentsCoursePlaceholder,
                prefix: const Icon(CupertinoIcons.book),
                textInputAction: TextInputAction.next,
              ),
              McFormRow(
                prefix: Text(l10n.teacherCommentsStarLabel),
                child: _StarRating(value: star, onChanged: onStarChanged),
              ),
              McField.text(
                controller: commentController,
                placeholder: l10n.teacherCommentsCommentPlaceholder,
                minLines: 3,
                maxLines: 4,
                maxLength: 2000,
              ),
            ],
          ),
          const SizedBox(height: McSpacing.md),
          McButton.primary(
            expand: true,
            loading: isSubmitting,
            onPressed: onSubmit,
            child: Text(l10n.teacherCommentsSubmit),
          ),
        ],
      ],
    );
  }
}

class _CommentCard extends StatelessWidget {
  const _CommentCard({
    super.key,
    required this.comment,
    this.isMine = false,
    this.onEdit,
    this.onDelete,
  });
  final TeacherCommentItem comment;
  final bool isMine;
  final VoidCallback? onEdit;
  final VoidCallback? onDelete;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final commentText = comment.comment?.trim().isNotEmpty == true
        ? comment.comment!.trim()
        : l10n.teacherCommentsNoComment;
    final authorName = comment.author?.name?.trim().isNotEmpty == true
        ? comment.author!.name!.trim()
        : l10n.anonymousUser;
    void copy() => Clipboard.setData(
      ClipboardData(
        text: '${comment.teacherName} - ${comment.courseName}\n$commentText',
      ),
    );
    final copyLabel = CupertinoLocalizations.of(context).copyButtonLabel;
    return ThreadFeedItem(
      leading: AppAvatar(
        url: comment.author?.avatar,
        name: authorName,
        size: 36,
      ),
      heading: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            authorName,
            style: McTextStyles.navTitle(context),
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
          ),
          Text(
            formatRelativeDateTime(comment.createdOn, l10n),
            style: McTextStyles.footnote(context),
          ),
        ],
      ),
      actions: [
        McContextMenuAction(
          label: copyLabel,
          icon: CupertinoIcons.doc_on_doc,
          onPressed: copy,
        ),
        if (isMine) ...[
          McContextMenuAction(
            label: l10n.teacherCommentsEdit,
            icon: CupertinoIcons.pencil,
            onPressed: () => onEdit?.call(),
          ),
          McContextMenuAction(
            label: l10n.teacherCommentsDelete,
            icon: CupertinoIcons.trash,
            isDestructive: true,
            onPressed: () => onDelete?.call(),
          ),
        ],
      ],
      swipeActions: [
        if (isMine)
          McSwipeActionItem(
            label: l10n.teacherCommentsEdit,
            icon: CupertinoIcons.pencil,
            onPressed: () => onEdit?.call(),
          )
        else
          McSwipeActionItem(
            label: copyLabel,
            icon: CupertinoIcons.doc_on_doc,
            onPressed: copy,
          ),
      ],
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            '${comment.teacherName} - ${comment.courseName}',
            style: context.mc.textBody.copyWith(
              fontWeight: FontWeight.w600,
              height: 1.35,
            ),
          ),
          const SizedBox(height: McSpacing.xxs),
          Text(commentText, style: context.mc.textBody),
          const SizedBox(height: McSpacing.xs),
          _StarRating(value: comment.star),
        ],
      ),
    );
  }
}

class _StarRating extends StatelessWidget {
  const _StarRating({required this.value, this.onChanged});

  final int value;
  final ValueChanged<int>? onChanged;

  @override
  Widget build(BuildContext context) {
    final activeColor = context.mc.primary;
    final inactiveColor = context.mc.secondaryLabel.withValues(alpha: 0.35);
    final isInteractive = onChanged != null;

    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        for (final item in [1, 2, 3, 4, 5])
          if (isInteractive)
            CupertinoButton(
              minimumSize: Size.zero,
              padding: const EdgeInsets.symmetric(horizontal: 1),
              onPressed: () => onChanged?.call(item),
              child: Icon(
                item <= value ? CupertinoIcons.star_fill : CupertinoIcons.star,
                size: 26,
                color: item <= value ? activeColor : inactiveColor,
              ),
            )
          else
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 1),
              child: Icon(
                item <= value ? CupertinoIcons.star_fill : CupertinoIcons.star,
                size: 15,
                color: item <= value ? activeColor : inactiveColor,
              ),
            ),
      ],
    );
  }
}
