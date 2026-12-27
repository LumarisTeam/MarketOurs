import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../components/app_update_dialog.dart';
import '../providers/notification_provider.dart';
import '../providers/post_feed_provider.dart';
import '../school/school_scope.dart';
import '../school/school_service.dart';
import '../services/app_update_service.dart';
import '../ui/app_responsive.dart';
import '../ui/macos_window.dart';

class MainShell extends ConsumerStatefulWidget {
  const MainShell({super.key, required this.navigationShell});

  final StatefulNavigationShell navigationShell;

  @override
  ConsumerState<MainShell> createState() => _MainShellState();
}

class _MainShellState extends ConsumerState<MainShell>
    with WidgetsBindingObserver {
  static const _exitWindow = Duration(seconds: 2);
  static bool _hasCheckedUpdateThisSession = false;
  Timer? _unreadRefreshTimer;
  final _sidebarController = McSidebarController();

  DateTime? _lastExitAttemptAt;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _unreadRefreshTimer = Timer.periodic(const Duration(seconds: 30), (_) {
      unawaited(ref.read(unreadNotificationCountProvider.notifier).refresh());
    });
    if (!_hasCheckedUpdateThisSession &&
        AppUpdateService.shouldCheckForUpdates()) {
      _hasCheckedUpdateThisSession = true;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        unawaited(_checkForUpdatesOnStartup());
      });
    }
  }

  Future<void> _checkForUpdatesOnStartup() async {
    final result = await AppUpdateService.instance.checkForUpdate();
    final latest = result.latestRelease;
    if (!mounted || !result.hasUpdate || latest == null) {
      return;
    }
    await showAppUpdateDialog(context, release: latest);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _unreadRefreshTimer?.cancel();
    _sidebarController.dispose();
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) {
      unawaited(ref.read(unreadNotificationCountProvider.notifier).refresh());
    }
  }

  void _onTap(BuildContext context, int index) {
    if (index != widget.navigationShell.currentIndex) {
      _lastExitAttemptAt = null;
    }

    widget.navigationShell.goBranch(
      index,
      initialLocation: index == widget.navigationShell.currentIndex,
    );

    // Branches are kept alive by StatefulShellRoute, so explicitly signal
    // the selected screen to reload its data when it becomes visible again.
    ref.read(navigationRefreshTargetProvider.notifier).setTarget(index);
    if (index == 2) {
      unawaited(ref.read(unreadNotificationCountProvider.notifier).refresh());
    }
  }

  void _handleHomeExitAttempt() {
    final now = DateTime.now();
    final lastExitAttemptAt = _lastExitAttemptAt;

    if (lastExitAttemptAt != null &&
        now.difference(lastExitAttemptAt) <= _exitWindow) {
      unawaited(SystemNavigator.pop());
      return;
    }

    _lastExitAttemptAt = now;
    ref.read(navigationRefreshTargetProvider.notifier).setTarget(0);
    unawaited(
      McFeedback.showInfo(
        context,
        message: AppLocalizations.of(context).nextExit,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final isTablet = AppResponsive.isTablet(context);
    final isDesktop = AppResponsive.isDesktop(context);
    final unreadCount = ref.watch(unreadNotificationCountProvider).value ?? 0;
    final teacherReviews =
        ref.watch(currentSchoolProvider).asData?.value.teacherReviews ??
        SchoolScope.instance.slug == legacySchoolSlug;
    final items = _navigationItems(context, teacherReviews: teacherReviews);
    final selected = items.indexWhere(
      (item) => item.branch == widget.navigationShell.currentIndex,
    );
    final selectedIndex = selected < 0 ? 0 : selected;
    final shouldInterceptExit =
        !kIsWeb && defaultTargetPlatform == TargetPlatform.android;

    // Phones: pages reach behind the bar, so its glass has content to refract.
    // They read the space to keep clear from MediaQuery.paddingOf.
    final scaffold = McPageScaffold.builder(
      bottomNavigationBar: isTablet
          ? null
          : McBottomBar(
              selectedIndex: selectedIndex,
              onItemSelected: (index) => _onTap(context, items[index].branch),
              items: [
                for (final entry in items.indexed)
                  McBottomBarItem(
                    icon: _navigationIcon(
                      context,
                      entry.$2.icon,
                      hasUnread: entry.$2.branch == 2 && unreadCount > 0,
                    ),
                    selectedIcon: _navigationIcon(
                      context,
                      entry.$2.activeIcon,
                      hasUnread: entry.$2.branch == 2 && unreadCount > 0,
                    ),
                    label: entry.$2.label,
                  ),
              ],
            ),
      bodyBuilder: (context, _) => isDesktop
          ? SafeArea(
              top: !MacosWindow.isMacOS,
              child: McSidebarShell(
                controller: _sidebarController,
                sidebar: McSidebar(
                  items: [
                    for (final entry in items.indexed)
                      McSidebarDestination(
                        icon: entry.$2.icon,
                        selectedIcon: entry.$2.activeIcon,
                        label: entry.$2.label,
                        badge: entry.$2.branch == 2 && unreadCount > 0
                            ? (unreadCount > 99 ? '99+' : '$unreadCount')
                            : null,
                      ),
                  ],
                  selectedIndex: selectedIndex,
                  onItemSelected: (index) => _onTap(context, items[index].branch),
                  top: MacosWindow.isMacOS
                      ? GestureDetector(
                          behavior: HitTestBehavior.opaque,
                          onPanStart: (_) => MacosWindow.startDragging(),
                          onDoubleTap: MacosWindow.zoom,
                          child: const SizedBox(height: 44),
                        )
                      : null,
                ),
                toolbar: _buildToolbar(context, items),
                child: widget.navigationShell,
              ),
            )
          : isTablet
          ? Row(
              children: [
                _TabletSideNavigation(
                  items: items,
                  currentIndex: widget.navigationShell.currentIndex,
                  hasUnreadNotifications: unreadCount > 0,
                  onTap: (index) => _onTap(context, index),
                ),
                Expanded(child: widget.navigationShell),
              ],
            )
          : widget.navigationShell,
    );

    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, result) {
        if (didPop) return;

        if (widget.navigationShell.currentIndex != 0) {
          widget.navigationShell.goBranch(0);
          return;
        }

        if (shouldInterceptExit) {
          _handleHomeExitAttempt();
        }
      },
      child: scaffold,
    );
  }

  PreferredSizeWidget _buildToolbar(
    BuildContext context,
    List<_MainNavigationItem> items,
  ) {
    return PreferredSize(
      preferredSize: const Size.fromHeight(52),
      child: ListenableBuilder(
        listenable: _sidebarController,
        builder: (context, _) {
          final inset = MacosWindow.isMacOS && !_sidebarController.isVisible
              ? 80.0
              : 0.0;
          return McToolBar(
            automaticallyImplyLeading: false,
            leadingWidth: 40 + inset,
            leading: Padding(
              padding: EdgeInsets.only(left: inset),
              child: McToolBarIconButton(
                key: const ValueKey('main-shell-sidebar-toggle'),
                label: AppLocalizations.of(context).toggleSidebar,
                icon: const Icon(CupertinoIcons.sidebar_left),
                onPressed: _sidebarController.toggle,
              ),
            ),
            title: Text(
              items
                      .where(
                        (item) =>
                            item.branch == widget.navigationShell.currentIndex,
                      )
                      .firstOrNull
                      ?.label ??
                  '',
            ),
            onBackgroundPanStart: MacosWindow.isMacOS
                ? (_) => MacosWindow.startDragging()
                : null,
            onBackgroundDoubleTap: MacosWindow.isMacOS
                ? MacosWindow.zoom
                : null,
          );
        },
      ),
    );
  }
}

class _TabletSideNavigation extends StatelessWidget {
  const _TabletSideNavigation({
    required this.items,
    required this.currentIndex,
    required this.hasUnreadNotifications,
    required this.onTap,
  });

  final List<_MainNavigationItem> items;
  final int currentIndex;
  final bool hasUnreadNotifications;
  final ValueChanged<int> onTap;

  @override
  Widget build(BuildContext context) {
    final backgroundColor = context.mc.background;
    final borderColor = context.mc.border;

    return Container(
      key: const ValueKey('main-shell-tablet-side-navigation'),
      width: 104,
      decoration: BoxDecoration(
        color: backgroundColor.withValues(alpha: 0.92),
        border: Border(
          right: BorderSide(
            color: borderColor.withValues(alpha: 0.3),
            width: 0.5,
          ),
        ),
      ),
      child: SafeArea(
        right: false,
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 12, horizontal: 10),
          child: Column(
            children: [
              for (final item in items)
                _TabletSideNavigationItem(
                  item: item,
                  isSelected: item.branch == currentIndex,
                  hasUnread: item.branch == 2 && hasUnreadNotifications,
                  onPressed: () => onTap(item.branch),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _TabletSideNavigationItem extends StatelessWidget {
  const _TabletSideNavigationItem({
    required this.item,
    required this.isSelected,
    required this.hasUnread,
    required this.onPressed,
  });

  final _MainNavigationItem item;
  final bool isSelected;
  final bool hasUnread;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    final foregroundColor = isSelected
        ? context.mc.primary
        : context.mc.secondaryLabel.withValues(alpha: 0.8);
    final Color? backgroundColor = isSelected
        ? context.mc.primary.withValues(alpha: 0.12)
        : null;

    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: CupertinoButton(
        minimumSize: Size.zero,
        padding: EdgeInsets.zero,
        borderRadius: BorderRadius.circular(McRadii.md),
        onPressed: onPressed,
        child: Container(
          height: 64,
          width: double.infinity,
          decoration: BoxDecoration(
            color: backgroundColor,
            borderRadius: BorderRadius.circular(McRadii.md),
          ),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              _navigationIcon(
                context,
                isSelected ? item.activeIcon : item.icon,
                hasUnread: hasUnread,
                color: foregroundColor,
                size: 24,
              ),
              const SizedBox(height: 5),
              Text(
                item.label,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  color: foregroundColor,
                  fontSize: 12,
                  height: 1.2,
                  fontWeight: isSelected ? FontWeight.w700 : FontWeight.w600,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

Widget _navigationIcon(
  BuildContext context,
  IconData icon, {
  required bool hasUnread,
  Color? color,
  double? size,
}) {
  final iconWidget = Icon(icon, color: color, size: size);
  if (!hasUnread) return iconWidget;
  return Stack(
    clipBehavior: Clip.none,
    children: [
      iconWidget,
      Positioned(
        right: -4,
        top: -3,
        child: Container(
          width: 8,
          height: 8,
          decoration: BoxDecoration(
            color: context.mc.destructive,
            shape: BoxShape.circle,
            border: Border.all(color: context.mc.background, width: 1.5),
          ),
        ),
      ),
    ],
  );
}

class _MainNavigationItem {
  const _MainNavigationItem({
    required this.branch,
    required this.icon,
    required this.activeIcon,
    required this.label,
  });

  /// 对应的路由分支；菜单可按学校功能隐藏，分支序号不变。
  final int branch;
  final IconData icon;
  final IconData activeIcon;
  final String label;
}

List<_MainNavigationItem> _navigationItems(
  BuildContext context, {
  required bool teacherReviews,
}) {
  final l10n = AppLocalizations.of(context);
  return [
    _MainNavigationItem(
      branch: 0,
      icon: CupertinoIcons.house,
      activeIcon: CupertinoIcons.house_fill,
      label: l10n.tabHome,
    ),
    if (teacherReviews)
      _MainNavigationItem(
      branch: 1,
      icon: CupertinoIcons.book,
      activeIcon: CupertinoIcons.book_fill,
      label: l10n.tabTeacherComments,
    ),
    _MainNavigationItem(
      branch: 2,
      icon: CupertinoIcons.bell,
      activeIcon: CupertinoIcons.bell_fill,
      label: l10n.tabNotifications,
    ),
    _MainNavigationItem(
      branch: 3,
      icon: CupertinoIcons.person,
      activeIcon: CupertinoIcons.person_fill,
      label: l10n.tabProfile,
    ),
  ];
}
