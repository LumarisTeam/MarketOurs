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
    final isTablet = McResponsive.isTablet(context);
    final isDesktop = McResponsive.isDesktop(context);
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

    final navItems = <McBottomBarItem>[
      for (final entry in items)
        McBottomBarItem(
          icon: Icon(entry.icon),
          selectedIcon: Icon(entry.activeIcon),
          label: entry.label,
          badge: entry.branch == 2 && unreadCount > 0
              ? (unreadCount > 99 ? '99+' : '$unreadCount')
              : null,
          badgeSemanticLabel: entry.branch == 2 && unreadCount > 0
              ? '$unreadCount'
              : null,
        ),
    ];

    // Phones: pages reach behind the bar, so its glass has content to refract.
    // They read the space to keep clear from MediaQuery.paddingOf.
    final scaffold = McPageScaffold.builder(
      bottomNavigationBar: isTablet
          ? null
          : McBottomBar(
              selectedIndex: selectedIndex,
              onItemSelected: (index) => _onTap(context, items[index].branch),
              items: navItems,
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
                  onItemSelected: (index) =>
                      _onTap(context, items[index].branch),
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
                McNavigationRail(
                  key: const ValueKey('main-shell-tablet-side-navigation'),
                  items: navItems,
                  selectedIndex: selectedIndex,
                  onItemSelected: (index) =>
                      _onTap(context, items[index].branch),
                ),
                Expanded(
                  child: MediaQuery.removePadding(
                    context: context,
                    removeLeft: Directionality.of(context) == TextDirection.ltr,
                    removeRight:
                        Directionality.of(context) == TextDirection.rtl,
                    child: widget.navigationShell,
                  ),
                ),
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
