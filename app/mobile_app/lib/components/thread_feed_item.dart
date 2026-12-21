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
    this.media,
    this.footer,
    this.contentIndent = defaultContentIndent,
    this.onTap,
  });

  /// Default left indent matching 16px outer padding + 36px avatar + 12px gap.
  static const double defaultContentIndent = 64;

  final Widget leading;
  final Widget heading;
  final Widget? subtitle;
  final Widget child;

  /// Optional full-bleed media section rendered between [child] and [footer].
  final Widget? media;

  /// Optional action/footer row aligned with the text column at [contentIndent].
  final Widget? footer;

  final double contentIndent;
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

  static const double _previewBorderRadius = McRadii.panel;

  Widget _buildRow(
    BuildContext context, {
    required double openProgress,
  }) {
    final colors = context.mc;
    final backgroundColor = Color.lerp(
      colors.background,
      colors.card,
      openProgress,
    )!;
    final dividerAlpha = (colors.border.a * (1 - openProgress)).clamp(0.0, 1.0);

    return ColoredBox(
      color: backgroundColor,
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: onTap,
        child: Container(
          decoration: BoxDecoration(
            border: Border(
              bottom: BorderSide(
                color: colors.border.withValues(alpha: dividerAlpha),
                width: 0.5,
              ),
            ),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Padding(
                padding: EdgeInsets.fromLTRB(
                  16,
                  14,
                  12,
                  media == null && footer == null ? 12 : 0,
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
                                  color: colors.secondaryLabel,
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
              ?media,
              if (footer != null)
                Padding(
                  padding: EdgeInsets.fromLTRB(contentIndent, 0, 12, 12),
                  child: footer!,
                )
              else if (media != null)
                const SizedBox(height: 12),
            ],
          ),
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
      child: _ThreadContextMenu(
        previewBorderRadius: _previewBorderRadius,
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
        previewBuilder: (previewContext, openProgress) =>
            _buildRow(previewContext, openProgress: openProgress),
        child: _buildRow(context, openProgress: 0),
      ),
    );
  }
}

class _ThreadContextMenu extends StatefulWidget {
  const _ThreadContextMenu({
    required this.actions,
    required this.previewBorderRadius,
    required this.previewBuilder,
    required this.child,
  }) : assert(
         actions.length > 0,
         '_ThreadContextMenu requires at least one action.',
       );

  final List<McContextMenuAction> actions;
  final double previewBorderRadius;
  final Widget Function(BuildContext context, double openProgress)
  previewBuilder;
  final Widget child;

  @override
  State<_ThreadContextMenu> createState() => _ThreadContextMenuState();
}

class _ThreadContextMenuState extends State<_ThreadContextMenu> {
  final _sourceKey = GlobalKey();
  Size? _sourceSize;

  void _captureSize() {
    final box = _sourceKey.currentContext?.findRenderObject() as RenderBox?;
    if (box != null && box.hasSize) _sourceSize = box.size;
  }

  List<McContextMenuAction> get _orderedActions => [
    ...widget.actions.where((action) => !action.isDestructive),
    ...widget.actions.where((action) => action.isDestructive),
  ];

  List<Widget> _actions(BuildContext menuContext) => [
    for (final action in _orderedActions)
      CupertinoContextMenuAction(
        isDestructiveAction: action.isDestructive,
        isDefaultAction: action.isDefault,
        trailingIcon: action.icon,
        onPressed: () {
          Navigator.of(menuContext, rootNavigator: true).pop();
          action.onPressed();
        },
        child: Text(action.label),
      ),
  ];

  Future<void> _showSecondaryMenu(TapDownDetails details) async {
    McHaptics.light();
    final themes = InheritedTheme.capture(
      from: context,
      to: Navigator.of(context, rootNavigator: true).context,
    );
    await showCupertinoDialog<void>(
      context: context,
      barrierDismissible: true,
      barrierColor: CupertinoColors.transparent,
      builder: (menuContext) => themes.wrap(
        CustomSingleChildLayout(
          delegate: _ContextMenuPosition(
            details.globalPosition,
            MediaQuery.paddingOf(menuContext),
          ),
          child: ClipRRect(
            borderRadius: BorderRadius.circular(McRadii.navigation),
            child: CupertinoPopupSurface(
              child: SingleChildScrollView(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: _actions(menuContext),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final themes = InheritedTheme.capture(from: context, to: null);
    return Listener(
      key: _sourceKey,
      onPointerDown: (_) => _captureSize(),
      child: GestureDetector(
        behavior: HitTestBehavior.translucent,
        onSecondaryTapDown: _showSecondaryMenu,
        child: CupertinoContextMenu.builder(
          enableHapticFeedback: true,
          actions: _actions(context),
          builder: (previewContext, animation) {
            final size = _sourceSize;
            if (size == null || animation.isDismissed) return widget.child;

            final t = animation.value.clamp(0.0, 1.0);
            final openProgress = Interval(
              CupertinoContextMenu.animationOpensAt,
              1.0,
              curve: Curves.easeOut,
            ).transform(t);
            final borderRadius = BorderRadius.circular(
              widget.previewBorderRadius * openProgress,
            );

            final clipped = ClipRSuperellipse(
              borderRadius: borderRadius,
              child: SizedBox.fromSize(
                size: size,
                child: themes.wrap(
                  Builder(
                    builder: (themedContext) =>
                        widget.previewBuilder(themedContext, openProgress),
                  ),
                ),
              ),
            );

            final preview = t < CupertinoContextMenu.animationOpensAt
                ? DecoratedBox(
                    decoration: BoxDecoration(
                      boxShadow: BoxShadow.lerpList(
                        const <BoxShadow>[],
                        CupertinoContextMenu.kEndBoxShadow,
                        Interval(
                          0.0,
                          CupertinoContextMenu.animationOpensAt,
                        ).transform(t),
                      ),
                    ),
                    child: clipped,
                  )
                : clipped;

            return FittedBox(fit: BoxFit.scaleDown, child: preview);
          },
        ),
      ),
    );
  }
}

class _ContextMenuPosition extends SingleChildLayoutDelegate {
  const _ContextMenuPosition(this.position, this.padding);

  final Offset position;
  final EdgeInsets padding;
  static const _inset = 8.0;

  @override
  BoxConstraints getConstraintsForChild(BoxConstraints constraints) {
    final width = (constraints.maxWidth - padding.horizontal - 2 * _inset)
        .clamp(0.0, 250.0);
    return BoxConstraints(
      minWidth: width,
      maxWidth: width,
      maxHeight: (constraints.maxHeight - padding.vertical - 2 * _inset).clamp(
        0.0,
        double.infinity,
      ),
    );
  }

  @override
  Offset getPositionForChild(Size size, Size childSize) => Offset(
    position.dx.clamp(
      padding.left + _inset,
      size.width - padding.right - _inset - childSize.width,
    ),
    position.dy.clamp(
      padding.top + _inset,
      size.height - padding.bottom - _inset - childSize.height,
    ),
  );

  @override
  bool shouldRelayout(_ContextMenuPosition oldDelegate) =>
      position != oldDelegate.position || padding != oldDelegate.padding;
}
