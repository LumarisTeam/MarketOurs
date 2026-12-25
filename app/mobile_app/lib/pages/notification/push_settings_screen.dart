import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import 'package:mobile_app/l10n/app_localizations.dart';

import '../../models/notification.dart';
import '../../services/notification_service.dart';
import '../../ui/app_responsive.dart';
import '../../ui/app_slivers.dart';

class PushSettingsScreen extends StatefulWidget {
  final NotificationService service;

  const PushSettingsScreen({super.key, required this.service});

  @override
  State<PushSettingsScreen> createState() => _PushSettingsScreenState();
}

class _PushSettingsScreenState extends State<PushSettingsScreen> {
  bool _isLoading = true;
  bool _isSaving = false;

  bool _emailEnabled = true;
  bool _hotListEnabled = true;
  bool _commentReplyEnabled = true;

  @override
  void initState() {
    super.initState();
    _loadSettings();
  }

  Future<void> _loadSettings() async {
    setState(() => _isLoading = true);
    final settings = await widget.service.getSettings();
    if (settings != null) {
      setState(() {
        _emailEnabled = settings.enableEmailNotifications;
        _hotListEnabled = settings.enableHotListPush;
        _commentReplyEnabled = settings.enableCommentReplyPush;
      });
    }
    setState(() => _isLoading = false);
  }

  Future<void> _saveSettings() async {
    setState(() => _isSaving = true);
    final success = await widget.service.updateSettings(
      PushSettingsDto(
        enableEmailNotifications: _emailEnabled,
        enableHotListPush: _hotListEnabled,
        enableCommentReplyPush: _commentReplyEnabled,
      ),
    );
    setState(() => _isSaving = false);

    if (mounted) {
      if (success) {
        await McFeedback.showSuccess(
          context,
          message: AppLocalizations.of(context).notificationSaved,
        );
      } else {
        await McFeedback.showError(
          context,
          message: AppLocalizations.of(context).notificationSaveFailed,
        );
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return McPageScaffold(
      title: l10n.notificationPushSettings,
      navigationBarStyle: McNavigationBarStyle.compact,
      maxContentWidth: AppResponsive.readableMaxWidth(context, fallback: 720),
      slivers: _isLoading
          ? const [
              AppCenteredSliver(child: CupertinoActivityIndicator(radius: 14)),
            ]
          : null,
      child: _isLoading
          ? null
          : Column(
              children: [
                McSection(
                  children: [
                    _buildSwitchTile(
                      title: l10n.notificationEmail,
                      subtitle: l10n.notificationEmailDesc,
                      value: _emailEnabled,
                      onChanged: (val) => setState(() => _emailEnabled = val),
                      icon: CupertinoIcons.mail,
                    ),
                    _buildSwitchTile(
                      title: l10n.notificationCommentPush,
                      subtitle: l10n.notificationCommentPushDesc,
                      value: _commentReplyEnabled,
                      onChanged: (val) =>
                          setState(() => _commentReplyEnabled = val),
                      icon: CupertinoIcons.chat_bubble_text,
                    ),
                    _buildSwitchTile(
                      title: l10n.notificationHotListPush,
                      subtitle: l10n.notificationHotListPushDesc,
                      value: _hotListEnabled,
                      onChanged: (val) => setState(() => _hotListEnabled = val),
                      icon: CupertinoIcons.flame,
                    ),
                  ],
                ),
                const SizedBox(height: McSpacing.xl),
                McButton.primary(
                  expand: true,
                  loading: _isSaving,
                  onPressed: _saveSettings,
                  child: Text(
                    _isSaving
                        ? l10n.profileSaving
                        : l10n.notificationSaveSettings,
                  ),
                ),
              ],
            ),
    );
  }

  Widget _buildSwitchTile({
    required String title,
    required String subtitle,
    required bool value,
    required ValueChanged<bool> onChanged,
    required IconData icon,
  }) {
    return McListTile(
      leading: Icon(icon, color: context.mc.primary),
      title: Text(title),
      subtitle: Text(subtitle),
      trailing: McSwitch(value: value, onChanged: onChanged),
    );
  }
}
