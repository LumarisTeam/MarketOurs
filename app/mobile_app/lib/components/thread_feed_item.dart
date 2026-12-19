import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../l10n/app_localizations.dart';

/// Shared continuous feed surface. Swipe reveals actions without committing.
class ThreadFeedItem extends StatelessWidget {
  const ThreadFeedItem({
    super.key,
    required this.leading,
    required this.heading,
    required this.child,
    required this.actions,
    required this.swipeActions,
    this.subtitle,
    this.onTap,
  });

  final Widget leading;
  final Widget heading;
  final Widget? subtitle;
  final Widget child;
  final List<McContextMenuAction> actions;
  final List<McSwipeActionItem> swipeActions;
  final VoidCallback? onTap;

  void _showActions(BuildContext context) {
    showCupertinoModalPopup<void>(
      context: context,
      builder: (sheetContext) => CupertinoActionSheet(
        actions: [
          for (final action in actions)
            CupertinoActionSheetAction(
              isDestructiveAction: action.isDestructive,
              onPressed: () {
                Navigator.of(sheetContext).pop();
                action.onPressed();
              },
              child: Text(action.label),
            ),
        ],
        cancelButton: CupertinoActionSheetAction(
          onPressed: () => Navigator.of(sheetContext).pop(),
          child: Text(AppLocalizations.of(context).cancel),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return McSwipeAction(
      borderRadius: BorderRadius.zero,
      backgroundColor: context.mc.background,
      leftActions: swipeActions,
      child: McContextMenu(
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
        child: ColoredBox(
          color: context.mc.background,
          child: GestureDetector(
            behavior: HitTestBehavior.opaque,
            onTap: onTap,
            child: Container(
              padding: const EdgeInsets.fromLTRB(16, 14, 12, 12),
              decoration: BoxDecoration(
                border: Border(
                  bottom: BorderSide(color: context.mc.border, width: 0.5),
                ),
              ),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Padding(
                    padding: const EdgeInsets.only(top: 2),
                    child: leading,
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            Expanded(child: heading),
                            CupertinoButton(
                              padding: EdgeInsets.zero,
                              minimumSize: const Size(44, 44),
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
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
