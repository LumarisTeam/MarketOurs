import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../../l10n/app_localizations.dart';
import '../../../providers/home_tab_provider.dart';

/// Horizontally scrollable top tab bar used by the home page.
///
/// Shows 最新, 热榜 and one tab per active tag.
class HomeTabBar extends StatelessWidget {
  const HomeTabBar({
    super.key,
    required this.tabs,
    required this.selectedKey,
    required this.onSelected,
    this.isLoadingTags = false,
    this.hasTagError = false,
    this.onRetryTags,
  });

  final List<HomeTab> tabs;
  final String selectedKey;
  final ValueChanged<HomeTab> onSelected;
  final bool isLoadingTags;
  final bool hasTagError;
  final VoidCallback? onRetryTags;

  static const double height = 48;

  String _labelFor(BuildContext context, HomeTab tab) {
    final l10n = AppLocalizations.of(context);
    return switch (tab.kind) {
      HomeTabKind.latest => l10n.homeTabLatest,
      HomeTabKind.hot => l10n.tabHot,
      HomeTabKind.tag =>
        tab.tagName?.trim().isNotEmpty == true
            ? tab.tagName!.trim()
            : l10n.unnamedTag,
    };
  }

  @override
  Widget build(BuildContext context) {
    if (tabs.isEmpty) return const SizedBox(height: height);

    final selectedIndex = tabs.indexWhere((tab) => tab.key == selectedKey);
    final safeIndex = selectedIndex < 0
        ? 0
        : selectedIndex.clamp(0, tabs.length - 1);

    final Widget? trailing;
    if (isLoadingTags) {
      trailing = const Padding(
        padding: EdgeInsets.symmetric(horizontal: 10),
        child: Center(child: CupertinoActivityIndicator(radius: 8)),
      );
    } else if (hasTagError && onRetryTags != null) {
      trailing = CupertinoButton(
        padding: const EdgeInsets.symmetric(horizontal: 10),
        minimumSize: Size.zero,
        onPressed: onRetryTags,
        child: Semantics(
          label: AppLocalizations.of(context).retry,
          button: true,
          child: Icon(
            CupertinoIcons.arrow_clockwise,
            size: 18,
            color: context.mc.secondaryLabel,
          ),
        ),
      );
    } else {
      trailing = null;
    }

    return SizedBox(
      height: height,
      child: Center(
        child: McTabBar.controlled(
          labels: [for (final tab in tabs) _labelFor(context, tab)],
          selectedIndex: safeIndex,
          onSelected: (index) => onSelected(tabs[index]),
          trailing: trailing,
        ),
      ),
    );
  }
}

/// Places the [HomeTabBar] below the app bar, aligned with the page content.
class HomeTabBarSlot extends StatelessWidget implements PreferredSizeWidget {
  const HomeTabBarSlot({super.key, required this.child});

  final Widget child;

  @override
  Size get preferredSize => const Size.fromHeight(HomeTabBar.height);

  @override
  Widget build(BuildContext context) {
    final horizontalPadding = McResponsive.horizontalPadding(context);
    return DecoratedBox(
      decoration: BoxDecoration(
        border: McGlassTheme.isLiquid(context)
            ? null
            : Border(
                bottom: BorderSide(
                  color: context.mc.border.withValues(alpha: 0.3),
                  width: 0.5,
                ),
              ),
      ),
      child: Align(
        alignment: Alignment.center,
        child: ConstrainedBox(
          constraints: BoxConstraints(
            maxWidth: McResponsive.contentMaxWidth(context),
          ),
          child: Padding(
            padding: EdgeInsets.symmetric(horizontal: horizontalPadding),
            child: child,
          ),
        ),
      ),
    );
  }
}
