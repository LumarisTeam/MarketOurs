import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../../l10n/app_localizations.dart';
import '../../../providers/home_tab_provider.dart';
import '../../../ui/app_responsive.dart';

/// Horizontally scrollable top tab bar used by the home page.
///
/// Shows 最新, 热榜 and one tab per active tag.
class HomeTabBar extends StatefulWidget {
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

  @override
  State<HomeTabBar> createState() => _HomeTabBarState();
}

class _HomeTabBarState extends State<HomeTabBar> {
  final ScrollController _scrollController = ScrollController();
  final GlobalKey _rowKey = GlobalKey();
  final Map<String, GlobalKey> _itemKeys = {};

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _ensureSelectedVisible();
    });
  }

  @override
  void didUpdateWidget(HomeTabBar oldWidget) {
    super.didUpdateWidget(oldWidget);
    _itemKeys.removeWhere(
      (key, _) => !widget.tabs.any((tab) => tab.key == key),
    );
    final selectionChanged = oldWidget.selectedKey != widget.selectedKey;
    final tabsChanged = oldWidget.tabs.length != widget.tabs.length;
    if (selectionChanged || tabsChanged) {
      _ensureSelectedVisible();
    }
  }

  @override
  void dispose() {
    _scrollController.dispose();
    super.dispose();
  }

  void _ensureSelectedVisible() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || !_scrollController.hasClients) return;

      final itemContext = _itemKeys[widget.selectedKey]?.currentContext;
      final rowContext = _rowKey.currentContext;
      if (itemContext == null || rowContext == null) return;

      final itemBox = itemContext.findRenderObject();
      final rowBox = rowContext.findRenderObject();
      if (itemBox is! RenderBox || rowBox is! RenderBox) return;

      final offset = _scrollController.offset;
      final viewportWidth = _scrollController.position.viewportDimension;
      final itemOffset = itemBox.localToGlobal(Offset.zero, ancestor: rowBox);
      final leading = itemOffset.dx;
      final trailing = leading + itemBox.size.width;

      // Already fully visible: don't disturb the user's scroll position.
      if (leading >= offset && trailing <= offset + viewportWidth) {
        return;
      }

      final itemCenter = leading + itemBox.size.width / 2;
      final target = (itemCenter - viewportWidth / 2).clamp(
        0.0,
        _scrollController.position.maxScrollExtent,
      );
      _scrollController.animateTo(
        target,
        duration: const Duration(milliseconds: 220),
        curve: Curves.easeOutCubic,
      );
    });
  }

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

  Widget _buildTab(BuildContext context, HomeTab tab) {
    final isSelected = tab.key == widget.selectedKey;
    final itemKey = _itemKeys.putIfAbsent(tab.key, GlobalKey.new);

    return Semantics(
      button: true,
      selected: isSelected,
      child: GestureDetector(
        key: ValueKey('home-tab-${tab.key}'),
        behavior: HitTestBehavior.opaque,
        onTap: () => widget.onSelected(tab),
        child: KeyedSubtree(
          key: itemKey,
          child: McGlassTheme.isLiquid(context)
              ? _buildCapsule(context, tab, isSelected: isSelected)
              : _buildUnderlined(context, tab, isSelected: isSelected),
        ),
      ),
    );
  }

  Widget _buildLabel(
    BuildContext context,
    HomeTab tab, {
    required bool isSelected,
    required double selectedSize,
    required FontWeight selectedWeight,
  }) {
    return ConstrainedBox(
      constraints: const BoxConstraints(maxWidth: 160),
      child: AnimatedDefaultTextStyle(
        duration: const Duration(milliseconds: 160),
        curve: Curves.easeOut,
        style: TextStyle(
          fontSize: isSelected ? selectedSize : 15,
          fontWeight: isSelected ? selectedWeight : FontWeight.w500,
          color: isSelected ? context.mc.foreground : context.mc.secondaryLabel,
        ),
        child: Text(
          _labelFor(context, tab),
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
      ),
    );
  }

  /// Same look as McTabBar with Liquid Glass.
  Widget _buildCapsule(
    BuildContext context,
    HomeTab tab, {
    required bool isSelected,
  }) {
    final fill = McGlass.contentFillOf(context);
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: AnimatedContainer(
        duration: const Duration(milliseconds: 160),
        curve: Curves.easeOut,
        alignment: Alignment.center,
        padding: const EdgeInsets.symmetric(horizontal: 16),
        decoration: ShapeDecoration(
          color: isSelected ? fill : fill.withValues(alpha: 0),
          shape: const StadiumBorder(),
        ),
        child: _buildLabel(
          context,
          tab,
          isSelected: isSelected,
          selectedSize: 15,
          selectedWeight: FontWeight.w600,
        ),
      ),
    );
  }

  Widget _buildUnderlined(
    BuildContext context,
    HomeTab tab, {
    required bool isSelected,
  }) {
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 10),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        mainAxisSize: MainAxisSize.min,
        children: [
          _buildLabel(
            context,
            tab,
            isSelected: isSelected,
            selectedSize: 17,
            selectedWeight: FontWeight.w700,
          ),
          const SizedBox(height: 5),
          AnimatedContainer(
            duration: const Duration(milliseconds: 160),
            curve: Curves.easeOut,
            width: isSelected ? 18 : 0,
            height: 3,
            decoration: BoxDecoration(
              color: context.mc.primary,
              borderRadius: BorderRadius.circular(McRadii.pill),
            ),
          ),
        ],
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      height: HomeTabBar.height,
      child: Row(
        children: [
          Expanded(
            child: SingleChildScrollView(
              controller: _scrollController,
              scrollDirection: Axis.horizontal,
              physics: const BouncingScrollPhysics(),
              padding: const EdgeInsets.symmetric(horizontal: 6),
              child: Row(
                key: _rowKey,
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  for (final tab in widget.tabs)
                    // The bar has a fixed height, so labels grow only so far.
                    MediaQuery.withClampedTextScaling(
                      maxScaleFactor: 1.4,
                      child: _buildTab(context, tab),
                    ),
                  if (widget.isLoadingTags)
                    const Padding(
                      padding: EdgeInsets.symmetric(horizontal: 10),
                      child: Center(
                        child: CupertinoActivityIndicator(radius: 8),
                      ),
                    ),
                  if (widget.hasTagError && widget.onRetryTags != null)
                    CupertinoButton(
                      padding: const EdgeInsets.symmetric(horizontal: 10),
                      minimumSize: Size.zero,
                      onPressed: widget.onRetryTags,
                      child: Semantics(
                        label: AppLocalizations.of(context).retry,
                        button: true,
                        child: Icon(
                          CupertinoIcons.arrow_clockwise,
                          size: 18,
                          color: context.mc.secondaryLabel,
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ),
        ],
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
    final horizontalPadding = AppResponsive.horizontalPadding(context);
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
            maxWidth: AppResponsive.contentMaxWidth(context),
          ),
          child: Padding(
            // HomeTabBar adds 6px of its own padding around the tabs.
            padding: EdgeInsets.symmetric(
              horizontal: horizontalPadding > 6 ? horizontalPadding - 6 : 0,
            ),
            child: child,
          ),
        ),
      ),
    );
  }
}
