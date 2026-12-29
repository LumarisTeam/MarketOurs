import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../l10n/app_localizations.dart';

/// Full-width Threads-style feed row with a hairline bottom divider.
/// Swipe reveals actions without committing.
class ThreadFeedItem extends StatelessWidget {
  const ThreadFeedItem({
    super.key,
    required this.leading,
    required this.heading,
    required this.child,
    required this.actions,
    this.swipeActions = const [],
    this.subtitle,
    this.media,
    this.footer,
    this.contentIndent = defaultContentIndent,
    this.onTap,
    this.enableContextMenu = true,
  });

  /// Default left indent matching 16px outer padding + 36px avatar + 12px gap.
  static const double defaultContentIndent = 64;

  final Widget leading;
  final Widget heading;
  final Widget? subtitle;
  final Widget child;

  /// Optional media section, as wide as the row, rendered between [child] and [footer].
  final Widget? media;

  /// Optional action/footer row aligned with the text column at [contentIndent].
  final Widget? footer;

  final double contentIndent;
  final List<McContextMenuAction> actions;
  final List<McSwipeActionItem> swipeActions;
  final VoidCallback? onTap;
  final bool enableContextMenu;

  Future<void> _showActions(BuildContext context) async {
    final index = await showMcActionSheet<int>(
      context: context,
      cancelText: AppLocalizations.of(context).cancel,
      options: [
        for (final (index, action) in actions.indexed)
          McActionSheetOption(
            value: index,
            label: action.label,
            icon: action.icon,
            isDestructive: action.isDestructive,
            isDefault: action.isDefault,
          ),
      ],
    );
    if (index == null || !context.mounted) return;
    actions[index].onPressed();
  }

  Widget _buildContent(BuildContext context) {
    return Padding(
      padding: EdgeInsets.fromLTRB(
        16,
        14,
        12,
        media == null && footer == null ? 12 : 0,
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Padding(padding: const EdgeInsets.only(top: 2), child: leading),
          const SizedBox(width: 12),
          Expanded(
            child: McSeparatorAnchor(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Expanded(child: heading),
                      CupertinoButton(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 6,
                          vertical: 2,
                        ),
                        minimumSize: Size.zero,
                        onPressed: () => _showActions(context),
                        child: Icon(
                          CupertinoIcons.ellipsis,
                          size: 20,
                          color: context.mc.secondaryLabel,
                        ),
                      ),
                    ],
                  ),
                  ?subtitle,
                  child,
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildFooter() => Padding(
    padding: EdgeInsets.fromLTRB(contentIndent, 0, 12, 12),
    child: footer!,
  );

  Widget _tappable(BuildContext context, Widget child, {Color? background}) =>
      GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: onTap,
        child: ColoredBox(
          color: background ?? context.mc.groupedBackground,
          child: child,
        ),
      );

  /// The part a long press lifts. Media stays behind, because a row with a
  /// large image would leave no room for the menu.
  ///
  /// McContextMenu builds its child a second time in the root overlay as the
  /// preview, where this item is no longer an ancestor.
  Widget _buildLiftable(BuildContext context) {
    final isPreview =
        context.findAncestorWidgetOfExactType<ThreadFeedItem>() == null;
    final content = _tappable(
      context,
      media != null || footer == null
          ? _buildContent(context)
          : Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [_buildContent(context), _buildFooter()],
            ),
      background: isPreview ? context.mc.card : context.mc.groupedBackground,
    );
    if (!isPreview) return content;
    return ClipRSuperellipse(
      borderRadius: BorderRadius.circular(McGlassTheme.cardRadiusOf(context)),
      // The overlay is only as tall as the screen; cut off a taller row.
      child: OverflowBox(
        alignment: Alignment.topCenter,
        minHeight: 0,
        maxHeight: double.infinity,
        child: content,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final content = Builder(builder: _buildLiftable);
    final menu = enableContextMenu
        ? McContextMenu(
            actions: [
              for (final action in actions)
                McContextMenuAction(
                  label: action.label,
                  icon: action.icon,
                  isDestructive: action.isDestructive,
                  isDefault: action.isDefault,
                  onPressed: () {
                    // Let the preview detach before an action changes routes.
                    WidgetsBinding.instance.addPostFrameCallback((_) {
                      if (context.mounted) action.onPressed();
                    });
                  },
                ),
            ],
            child: content,
          )
        : content;
    final media = this.media;

    final body = media == null
        ? menu
        : Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              menu,
              _tappable(
                context,
                Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    media,
                    if (footer != null)
                      _buildFooter()
                    else
                      const SizedBox(height: 12),
                  ],
                ),
              ),
            ],
          );

    return DecoratedBox(
      position: DecorationPosition.foreground,
      decoration: BoxDecoration(
        border: Border(
          bottom: BorderSide(
            color: context.mc.border.withValues(alpha: 0.45),
            width: 0.5,
          ),
        ),
      ),
      child: swipeActions.isEmpty
          ? body
          : McSwipeAction(
              borderRadius: BorderRadius.zero,
              leftActions: swipeActions,
              child: body,
            ),
    );
  }
}
