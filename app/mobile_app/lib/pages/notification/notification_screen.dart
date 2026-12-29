import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton;

import 'package:mobile_app/l10n/app_localizations.dart';

import '../../components/app_skeletons.dart';
import '../../models/notification.dart';
import '../../providers/home_tab_provider.dart';
import '../../providers/notification_provider.dart';
import '../../providers/post_feed_provider.dart';
import '../../router/app_router.dart';
import '../../services/notification_service.dart';
import '../../ui/app_slivers.dart';
import '../../utils/date_formatters.dart';
import 'push_settings_screen.dart';

class NotificationScreen extends ConsumerStatefulWidget {
  final NotificationService service;

  const NotificationScreen({super.key, required this.service});

  @override
  ConsumerState<NotificationScreen> createState() => _NotificationScreenState();
}

enum _NotificationCategory { all, comments, reviews, other }

class _NotificationScreenState extends ConsumerState<NotificationScreen> {
  List<NotificationDto> _notifications = [];
  bool _isLoading = true;
  Locale? _lastLocale;
  _NotificationCategory _category = _NotificationCategory.all;

  @override
  void initState() {
    super.initState();
    _loadNotifications();
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final currentLocale = Localizations.localeOf(context);
    if (_lastLocale != null && _lastLocale != currentLocale) {
      _lastLocale = currentLocale;
      _loadNotifications();
    } else {
      _lastLocale ??= currentLocale;
    }
  }

  Future<void> _loadNotifications() async {
    setState(() => _isLoading = true);
    try {
      final result = await widget.service.getNotifications();
      if (!mounted) return;
      if (result != null) {
        setState(() {
          _notifications = result.items;
        });
      }
    } finally {
      if (mounted) setState(() => _isLoading = false);
    }
  }

  List<NotificationDto> get _visibleNotifications {
    return switch (_category) {
      _NotificationCategory.all => _notifications,
      _NotificationCategory.comments =>
        _notifications
            .where(
              (n) =>
                  n.type == NotificationType.commentReply ||
                  n.type == NotificationType.postReply,
            )
            .toList(),
      _NotificationCategory.reviews =>
        _notifications.where((n) => n.type == NotificationType.review).toList(),
      _NotificationCategory.other =>
        _notifications
            .where(
              (n) =>
                  n.type == NotificationType.hotList ||
                  n.type == NotificationType.system ||
                  n.type == NotificationType.unknown,
            )
            .toList(),
    };
  }

  IconData _getIcon(NotificationType type) {
    switch (type) {
      case NotificationType.commentReply:
        return CupertinoIcons.reply;
      case NotificationType.postReply:
        return CupertinoIcons.chat_bubble_2;
      case NotificationType.hotList:
        return CupertinoIcons.flame;
      case NotificationType.system:
        return CupertinoIcons.bell;
      case NotificationType.review:
        return CupertinoIcons.check_mark_circled;
      case NotificationType.unknown:
        return CupertinoIcons.bell;
    }
  }

  Color _getIconColor(BuildContext context, NotificationType type) {
    switch (type) {
      case NotificationType.commentReply:
        return context.mc.primary;
      case NotificationType.postReply:
        return context.mc.success;
      case NotificationType.hotList:
        return context.mc.warning;
      case NotificationType.system:
        return context.mc.secondaryLabel;
      case NotificationType.review:
        return context.mc.purple;
      case NotificationType.unknown:
        return context.mc.secondaryLabel;
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<NavigationRefreshEvent?>(navigationRefreshTargetProvider, (
      _,
      event,
    ) {
      if (event?.index == 2 && mounted) unawaited(_loadNotifications());
    });
    final l10n = AppLocalizations.of(context);
    final visibleNotifications = _visibleNotifications;
    final twoColumns = McResponsive.listColumnCount(context) > 1;
    // Lines the title and the control up with AppSliverSection, whose maximum
    // width does not include the page margins.
    final maxWidth = twoColumns
        ? McResponsive.contentMaxWidth(context)
        : 720 + 2 * McSpacing.xl;
    final categoryLabels = {
      _NotificationCategory.all: l10n.tabNotifications,
      _NotificationCategory.comments: l10n.notificationTypePostReplyTitle,
      _NotificationCategory.reviews: l10n.notificationTypeReviewTitle,
      _NotificationCategory.other: l10n.notificationTypeSystemTitle,
    };
    return McPageScaffold(
      title: l10n.tabNotifications,
      maxContentWidth: maxWidth,
      onRefresh: _loadNotifications,
      actions: [
        if (_notifications.any((n) => !n.isRead))
          IconButton(
            icon: const Icon(CupertinoIcons.trash),
            onPressed: _markAllAsReadOptimistically,
          ),
        IconButton(
          icon: const Icon(CupertinoIcons.settings),
          tooltip: l10n.notificationPushSettings,
          onPressed: () {
            Navigator.of(context).push(
              McPageRoute(
                builder: (_) => PushSettingsScreen(service: widget.service),
              ),
            );
          },
        ),
      ],
      slivers: [
        SliverToBoxAdapter(
          child: McResponsiveCenter(
            maxWidth: maxWidth,
            padding: McResponsive.sliverPagePadding(
              context,
              top: McSpacing.md,
              bottom: McSpacing.sm,
            ),
            child: SizedBox(
              width: double.infinity,
              child: McSegmentedControl<_NotificationCategory>(
                groupValue: _category,
                children: {
                  for (final MapEntry(:key, :value) in categoryLabels.entries)
                    key: Text(
                      value,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                    ),
                },
                onValueChanged: (value) {
                  if (value != null && mounted) {
                    setState(() => _category = value);
                  }
                },
              ),
            ),
          ),
        ),
        AppSliverSkeletonGate(
          isLoading: _isLoading && visibleNotifications.isEmpty,
          skeletonSliverBuilder: (_) => NotificationListSkeletonSliver(
            twoColumns: twoColumns,
            maxWidth: maxWidth,
            semanticLabel: l10n.postLoading,
          ),
          sliverBuilder: (context) => visibleNotifications.isEmpty
              ? McSliverCenter(
                  child: McResponsiveCenter(
                    maxWidth: maxWidth,
                    padding: McResponsive.sliverPagePadding(
                      context,
                      top: 0,
                      bottom: McSpacing.xl,
                    ),
                    child: McEmpty.placeholder(
                      icon: CupertinoIcons.bell_slash,
                      title: categoryLabels[_category]!,
                      description: l10n.notificationEmpty,
                      card: false,
                    ),
                  ),
                )
              : twoColumns
              ? SliverToBoxAdapter(
                  child: McResponsiveCenter(
                    maxWidth: maxWidth,
                    padding: McResponsive.sliverPagePadding(context, top: 0),
                    child: _buildColumns(visibleNotifications),
                  ),
                )
              : AppSliverSection(
                  key: const ValueKey('notification-list-columns-1'),
                  itemCount: visibleNotifications.length,
                  itemBuilder: (context, index) =>
                      _buildTile(visibleNotifications[index]),
                ),
        ),
      ],
    );
  }

  Widget _buildTile(NotificationDto notification) => _NotificationTile(
    key: ValueKey(notification.id),
    notification: notification,
    icon: _getIcon(notification.type),
    iconColor: _getIconColor(context, notification.type),
    formattedDate: formatNotificationDateTime(
      notification.createdAt,
      AppLocalizations.of(context),
    ),
    onPressed: () => _openNotification(notification),
  );

  Widget _buildColumns(List<NotificationDto> notifications) => Row(
    key: const ValueKey('notification-list-columns-2'),
    crossAxisAlignment: CrossAxisAlignment.start,
    spacing: McSpacing.sm,
    children: [
      for (var column = 0; column < 2; column++)
        Expanded(
          child: notifications.length <= column
              ? const SizedBox.shrink()
              : McSection(
                  children: [
                    for (var i = column; i < notifications.length; i += 2)
                      _buildTile(notifications[i]),
                  ],
                ),
        ),
    ],
  );

  Future<void> _openNotification(NotificationDto n) async {
    final index = _notifications.indexWhere((item) => item.id == n.id);
    if (index < 0) return;
    if (!n.isRead) {
      setState(() {
        _notifications[index] = _copyNotification(n, isRead: true);
      });
      widget.service
          .markAsRead(n.id)
          .then((success) {
            if (success) {
              unawaited(
                ref.read(unreadNotificationCountProvider.notifier).refresh(),
              );
            } else if (mounted) {
              _loadNotifications();
            }
          })
          .catchError((_) {
            if (mounted) _loadNotifications();
          });
    }

    if (!mounted) {
      return;
    }

    final params = n.typedParams;
    if (n.type == NotificationType.hotList) {
      ref.read(homeTabControllerProvider.notifier).selectHot();
      context.go(AppRoutePaths.home);
    } else if (params is ReviewParams &&
        params.entityType == 'teacherComment') {
      return;
    } else if (n.targetId?.isNotEmpty == true) {
      context.push(buildPostDetailLocation(n.targetId!));
    }
  }

  Future<void> _markAllAsReadOptimistically() async {
    final previous = _notifications;
    setState(() {
      _notifications = [
        for (final n in _notifications) _copyNotification(n, isRead: true),
      ];
    });

    try {
      final success = await widget.service.markAllAsRead();
      if (success) {
        ref.read(unreadNotificationCountProvider.notifier).clear();
      } else if (mounted) {
        setState(() => _notifications = previous);
      }
    } catch (_) {
      if (mounted) setState(() => _notifications = previous);
    }
  }

  NotificationDto _copyNotification(NotificationDto n, {required bool isRead}) {
    return NotificationDto(
      id: n.id,
      userId: n.userId,
      title: n.title,
      content: n.content,
      type: n.type,
      targetId: n.targetId,
      isRead: isRead,
      createdAt: n.createdAt,
      params: n.params,
    );
  }
}

class _NotificationTile extends StatelessWidget {
  const _NotificationTile({
    super.key,
    required this.notification,
    required this.icon,
    required this.iconColor,
    required this.formattedDate,
    required this.onPressed,
  });

  final NotificationDto notification;
  final IconData icon;
  final Color iconColor;
  final String formattedDate;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    return McListTile(
      onTap: onPressed,
      leading: Container(
        width: 40,
        height: 40,
        decoration: BoxDecoration(
          color: iconColor.withValues(alpha: 0.12),
          shape: BoxShape.circle,
        ),
        child: Icon(icon, color: iconColor, size: 18),
      ),
      title: _NotificationTitle(
        type: notification.type,
        isRead: notification.isRead,
      ),
      subtitle: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          _NotificationBodyV2(
            params: notification.typedParams,
            content: notification.content,
            type: notification.type,
            onPostTap: (postId) {
              context.push(buildPostDetailLocation(postId));
            },
          ),
          const SizedBox(height: McSpacing.xxs),
          Text(formattedDate, style: McTextStyles.footnote(context)),
        ],
      ),
      trailing: notification.isRead
          ? null
          : Container(
              width: 8,
              height: 8,
              decoration: BoxDecoration(
                color: context.mc.primary,
                shape: BoxShape.circle,
              ),
            ),
    );
  }
}

class _NotificationTitle extends StatelessWidget {
  const _NotificationTitle({required this.type, required this.isRead});

  final NotificationType type;
  final bool isRead;

  @override
  Widget build(BuildContext context) {
    final loc = AppLocalizations.of(context);
    final title = switch (type) {
      NotificationType.commentReply => loc.notificationTypeCommentReplyTitle,
      NotificationType.postReply => loc.notificationTypePostReplyTitle,
      NotificationType.hotList => loc.notificationTypeHotListTitle,
      NotificationType.review => loc.notificationTypeReviewTitle,
      NotificationType.system => loc.notificationTypeSystemTitle,
      _ => loc.tabNotifications,
    };
    return Text(title, style: isRead ? null : McTextStyles.navTitle(context));
  }
}

class _NotificationBodyV2 extends StatelessWidget {
  const _NotificationBodyV2({
    required this.params,
    required this.content,
    required this.type,
    required this.onPostTap,
  });

  final NotificationParams? params;
  final String content;
  final NotificationType type;
  final ValueChanged<String> onPostTap;

  @override
  Widget build(BuildContext context) {
    final loc = AppLocalizations.of(context);
    final p = params;

    switch (type) {
      case NotificationType.commentReply:
        if (p is CommentReplyParams) {
          return _plainText(
            loc.notificationTypeCommentReplyContent(
              p.commenterName,
              p.bodySnippet,
            ),
            context,
          );
        }
        return _plainText(content, context);

      case NotificationType.postReply:
        if (p is PostReplyParams) {
          return _plainText(
            loc.notificationTypePostReplyContent(
              p.commenterName,
              p.bodySnippet,
            ),
            context,
          );
        }
        return _plainText(content, context);

      case NotificationType.hotList:
        final header = loc.notificationTypeHotListHeader;
        if (p is HotListParams && p.posts.isNotEmpty) {
          return Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(header, style: context.mc.textMuted),
              const SizedBox(height: McSpacing.xxs),
              for (final post in p.posts)
                _HotPostLine(
                  title: post.title,
                  onTap: () => onPostTap(post.id),
                ),
            ],
          );
        }
        return _plainText(content, context);

      case NotificationType.review:
        if (p is ReviewParams) {
          final entity = switch (p.entityType) {
            'post' => loc.notificationTypeReviewEntityPost,
            'teacherComment' => loc.notificationTypeReviewEntityTeacherComment,
            _ => loc.notificationTypeReviewEntityComment,
          };
          if (p.approved) {
            return _plainText(
              loc.notificationTypeReviewApproved(entity, p.name),
              context,
            );
          }
          return _plainText(
            loc.notificationTypeReviewRejected(entity, p.name, p.reason ?? ''),
            context,
          );
        }
        return _plainText(content, context);

      default:
        return _plainText(content, context);
    }
  }

  Widget _plainText(String text, BuildContext context) {
    return Text(
      text,
      style: context.mc.textMuted,
      maxLines: 10,
      overflow: TextOverflow.ellipsis,
    );
  }
}

class _HotPostLine extends StatelessWidget {
  const _HotPostLine({required this.title, required this.onTap});

  final String title;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: onTap,
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 2),
        child: Text(
          title,
          style: context.mc.textMuted.copyWith(color: context.mc.primary),
        ),
      ),
    );
  }
}
