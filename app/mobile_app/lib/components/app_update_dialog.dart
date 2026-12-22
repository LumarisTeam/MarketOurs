import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../l10n/app_localizations.dart';
import '../services/app_update_service.dart';

/// 展示 Downloader 发现的新版本弹窗，并提供忽略/跳转下载操作。
Future<void> showAppUpdateDialog(
  BuildContext context, {
  required AppReleaseInfo release,
  AppUpdateService? updateService,
}) async {
  final service = updateService ?? AppUpdateService.instance;
  final l10n = AppLocalizations.of(context);
  final releaseNotes = release.context.isEmpty
      ? l10n.appUpdateNoNotes
      : release.context;

  final actions = <McDialogAction<void>>[
    if (!release.isForced) McDialogAction<void>(label: l10n.appUpdateLater),
    if (!release.isForced)
      McDialogAction<void>(
        label: l10n.appUpdateIgnoreVersion,
        onPressed: () async {
          await service.ignoreVersion(release.releaseId);
        },
      ),
    McDialogAction<void>(
      label: l10n.appUpdateDownload,
      isDefaultAction: true,
      autoPop: !release.isForced,
      onPressed: () async {
        final opened = await service.openDownloadUrl(release);
        if (!context.mounted) return;
        if (opened) {
          await McFeedback.showSuccess(
            context,
            message: l10n.appUpdateDownloadOpened,
          );
        } else {
          await McFeedback.showError(
            context,
            message: l10n.appUpdateOpenDownloadFailed,
          );
        }
      },
    ),
  ];

  await showMcDialog<void>(
    context: context,
    title: l10n.appUpdateAvailableTitle(release.releaseId),
    barrierDismissible: !release.isForced,
    content: ConstrainedBox(
      constraints: const BoxConstraints(maxHeight: 260),
      child: SingleChildScrollView(
        child: Text(releaseNotes, style: context.mc.textBody),
      ),
    ),
    actions: actions,
  );
}
