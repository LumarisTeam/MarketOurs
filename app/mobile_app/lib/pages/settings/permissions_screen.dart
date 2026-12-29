import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton;
import 'package:permission_handler/permission_handler.dart';

import '../../components/app_skeletons.dart';
import '../../l10n/app_localizations.dart';
import '../../services/app_permissions_service.dart';

/// Settings page for the runtime permissions requested by the app.
class PermissionsScreen extends ConsumerStatefulWidget {
  const PermissionsScreen({super.key});

  @override
  ConsumerState<PermissionsScreen> createState() => _PermissionsScreenState();
}

class _PermissionsScreenState extends ConsumerState<PermissionsScreen>
    with WidgetsBindingObserver {
  AppPermissionsSnapshot? _snapshot;
  bool _isLoading = true;
  bool _loadFailed = false;
  final Set<AppPermissionKind> _requesting = <AppPermissionKind>{};

  AppPermissionsService get _service => ref.read(appPermissionsServiceProvider);

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _load(showLoading: false);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    // Refresh after the user comes back from the system settings page.
    if (state == AppLifecycleState.resumed) {
      _load(showLoading: false);
    }
  }

  Future<void> _load({bool showLoading = true}) async {
    if (showLoading && mounted) {
      setState(() {
        _isLoading = true;
        _loadFailed = false;
      });
    }

    try {
      final snapshot = await _service.load();
      if (!mounted) return;
      setState(() {
        _snapshot = snapshot;
        _isLoading = false;
        _loadFailed = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _isLoading = false;
        _loadFailed = true;
      });
    }
  }

  Future<void> _handlePermissionTap(AppPermissionState permission) async {
    if (_requesting.contains(permission.kind)) return;

    if (permission.isGranted || permission.needsSystemSettings) {
      await _showManageDialog();
      return;
    }

    await _requestPermission(permission.kind);
  }

  Future<void> _requestPermission(AppPermissionKind kind) async {
    setState(() => _requesting.add(kind));

    try {
      final status = await _service.request(kind);
      if (!mounted) return;

      if (status.isGranted || status.isLimited || status.isProvisional) {
        unawaited(
          McFeedback.showSuccess(
            context,
            message: AppLocalizations.of(context).permissionGrantedToast,
          ),
        );
      } else if (status.isPermanentlyDenied || status.isRestricted) {
        await _showManageDialog();
      } else {
        unawaited(
          McFeedback.showError(
            context,
            message: AppLocalizations.of(context).permissionRequestDenied,
          ),
        );
      }

      if (mounted) await _load(showLoading: false);
    } catch (_) {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: AppLocalizations.of(context).permissionRequestFailed,
        );
      }
    } finally {
      if (mounted) setState(() => _requesting.remove(kind));
    }
  }

  Future<void> _showManageDialog() async {
    final l10n = AppLocalizations.of(context);
    final shouldOpen = await showMcConfirmDialog(
      context: context,
      title: l10n.permissionManageDialogTitle,
      message: l10n.permissionManageDialogMessage,
      cancelText: l10n.cancel,
      confirmText: l10n.permissionOpenSettings,
    );

    if (shouldOpen == true) {
      await _openSystemSettings();
    }
  }

  Future<void> _openSystemSettings() async {
    try {
      await _service.openSettings();
    } catch (_) {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: AppLocalizations.of(context).permissionRequestFailed,
        );
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final snapshot = _snapshot;

    return McPageScaffold(
      // Some translations are too long for the bar next to two buttons.
      titleWidget: FittedBox(
        fit: BoxFit.scaleDown,
        child: Text(l10n.permissionSettingsTitle, style: McAppBar.titleStyle),
      ),
      navigationBarStyle: McNavigationBarStyle.compact,
      trailing: IconButton(
        tooltip: l10n.reload,
        onPressed: _isLoading ? null : () => _load(),
        icon: _isLoading
            ? const McLoading(compact: true)
            : const Icon(CupertinoIcons.refresh),
      ),
      slivers: [
        AppSliverSkeletonGate(
          isLoading: _isLoading,
          skeletonSliverBuilder: (_) =>
              PermissionsSkeletonSliver(semanticLabel: l10n.postLoading),
          sliverBuilder: (context) => _loadFailed
              ? McSliverCenter(
                  child: McResponsiveCenter(
                    child: McEmpty.retry(
                      title: l10n.permissionLoadFailed,
                      description: l10n.permissionLoadFailedDesc,
                      onRetry: () => _load(),
                      retryLabel: l10n.retry,
                      card: false,
                    ),
                  ),
                )
              : snapshot == null || !snapshot.isSupported
              ? McSliverCenter(
                  child: McResponsiveCenter(
                    child: McEmpty.placeholder(
                      icon: CupertinoIcons.lock_shield,
                      title: l10n.permissionUnsupportedTitle,
                      description: l10n.permissionUnsupportedDesc,
                      card: false,
                    ),
                  ),
                )
              : SliverToBoxAdapter(
                  child: McResponsiveCenter(
                    maxWidth: McResponsive.readableMaxWidth(
                      context,
                      fallback: 720,
                    ),
                    padding: McResponsive.sliverPagePadding(context),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        _PermissionsSummaryCard(snapshot: snapshot),
                        const SizedBox(height: McSpacing.xl),
                        McSection(
                          header: Text(l10n.permissionSectionTitle),
                          footer: Text(l10n.permissionSettingsHint),
                          children: [
                            for (final permission in snapshot.permissions)
                              _PermissionRow(
                                permission: permission,
                                isRequesting: _requesting.contains(
                                  permission.kind,
                                ),
                                onTap: () => _handlePermissionTap(permission),
                              ),
                          ],
                        ),
                        const SizedBox(height: McSpacing.xl),
                        McButton.secondary(
                          expand: true,
                          onPressed: _openSystemSettings,
                          child: Text(l10n.permissionOpenSettings),
                        ),
                      ],
                    ),
                  ),
                ),
        ),
      ],
    );
  }
}

class _PermissionsSummaryCard extends StatelessWidget {
  const _PermissionsSummaryCard({required this.snapshot});

  final AppPermissionsSnapshot snapshot;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);

    return McCard.elevated(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Container(
            width: 52,
            height: 52,
            decoration: BoxDecoration(
              color: context.mc.primarySoft,
              borderRadius: BorderRadius.circular(McRadii.lg),
            ),
            child: Icon(
              CupertinoIcons.lock_shield,
              color: context.mc.primary,
              size: 26,
            ),
          ),
          const SizedBox(width: McSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  l10n.permissionSummary(
                    snapshot.grantedCount,
                    snapshot.totalCount,
                  ),
                  style: context.mc.textSection,
                ),
                const SizedBox(height: McSpacing.xxs),
                Text(
                  l10n.permissionSettingsIntro,
                  style: McTextStyles.footnote(context),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _PermissionRow extends StatelessWidget {
  const _PermissionRow({
    required this.permission,
    required this.isRequesting,
    required this.onTap,
  });

  final AppPermissionState permission;
  final bool isRequesting;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);

    return McListTile(
      onTap: isRequesting ? null : onTap,
      leading: Icon(_iconFor(permission.kind), color: context.mc.primary),
      title: Text(_titleFor(permission.kind, l10n)),
      subtitle: Text(_descriptionFor(permission.kind, l10n)),
      trailing: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (isRequesting)
            const McLoading(compact: true)
          else
            Flexible(child: _PermissionStatusBadge(status: permission.status)),
          const SizedBox(width: 6),
          Icon(
            CupertinoIcons.chevron_right,
            size: 18,
            color: context.mc.tertiaryLabel,
          ),
        ],
      ),
    );
  }

  static String _titleFor(AppPermissionKind kind, AppLocalizations l10n) {
    return switch (kind) {
      AppPermissionKind.notifications => l10n.permissionNotificationsTitle,
      AppPermissionKind.camera => l10n.permissionCameraTitle,
      AppPermissionKind.photos => l10n.permissionPhotosTitle,
    };
  }

  static String _descriptionFor(AppPermissionKind kind, AppLocalizations l10n) {
    return switch (kind) {
      AppPermissionKind.notifications => l10n.permissionNotificationsDesc,
      AppPermissionKind.camera => l10n.permissionCameraDesc,
      AppPermissionKind.photos => l10n.permissionPhotosDesc,
    };
  }

  static IconData _iconFor(AppPermissionKind kind) {
    return switch (kind) {
      AppPermissionKind.notifications => CupertinoIcons.bell_fill,
      AppPermissionKind.camera => CupertinoIcons.camera_fill,
      AppPermissionKind.photos => CupertinoIcons.photo_fill_on_rectangle_fill,
    };
  }
}

class _PermissionStatusBadge extends StatelessWidget {
  const _PermissionStatusBadge({required this.status});

  final PermissionStatus status;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return switch (status) {
      PermissionStatus.granted => McBadge.success(
        child: Text(l10n.permissionStatusGranted),
      ),
      PermissionStatus.limited || PermissionStatus.provisional =>
        McBadge.warning(child: Text(l10n.permissionStatusLimited)),
      PermissionStatus.permanentlyDenied => McBadge.error(
        child: Text(l10n.permissionStatusPermanentlyDenied),
      ),
      PermissionStatus.restricted => McBadge.warning(
        child: Text(l10n.permissionStatusRestricted),
      ),
      PermissionStatus.denied => McBadge.neutral(
        child: Text(l10n.permissionStatusDenied),
      ),
    };
  }
}
