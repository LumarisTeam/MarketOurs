import 'dart:io';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:material_ui/material_ui.dart' show IconButton;

import '../../components/app_avatar.dart';
import '../../components/app_update_dialog.dart';
import '../../components/cover_image.dart';
import '../../models/user.dart';
import '../../providers/auth_provider.dart';
import '../../providers/glass_style_provider.dart';
import '../../providers/locale_provider.dart';
import '../../providers/theme_provider.dart';
import '../../router/app_router.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../school/school_strings.dart';
import '../../services/app_permissions_service.dart';
import '../../services/app_update_service.dart';
import '../../ui/app_responsive.dart';
import '../../ui/app_slivers.dart';
import '../../utils/dto_validation.dart';
import '../../utils/oauth_providers.dart';
import 'change_password_sheet.dart';
import 'profile_edit_controller.dart';

const _sheetPadding = EdgeInsets.fromLTRB(16, 8, 16, 24);

class ProfileScreen extends ConsumerWidget {
  const ProfileScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final authState = ref.watch(authControllerProvider).asData?.value;
    final user = authState?.user;
    final isSubmitting = authState?.isSubmitting ?? false;
    final externalProvidersAsync = ref.watch(externalOAuthProvidersProvider);
    final showBindingsRow =
        !externalProvidersAsync.hasValue ||
        resolveBindingOAuthProviders(
          externalProvidersAsync.value!,
          user,
        ).isNotEmpty;
    // 邮箱验证与旧密码改密只有西建大的旧接口提供。
    final isLegacySchool = SchoolScope.instance.slug == legacySchoolSlug;
    final strings = SchoolStrings.of(context);

    if (user == null) {
      return McPageScaffold(
        title: AppLocalizations.of(context).tabProfile,
        slivers: [
          AppCenteredSliver(
            child: AppResponsiveCenter(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  McEmpty.placeholder(
                    icon: CupertinoIcons.person,
                    title: AppLocalizations.of(context).profileNotLoggedIn,
                    description: AppLocalizations.of(context)
                        .profileNotLoggedInDesc,
                    action: McButton.primary(
                      onPressed: () => context.go(AppRoutePaths.login),
                      child: Text(AppLocalizations.of(context).profileGoLogin),
                    ),
                  ),
                  const SizedBox(height: McSpacing.md),
                  const _ThemeModeSection(),
                ],
              ),
            ),
          ),
        ],
      );
    }

    return McPageScaffold(
      title: AppLocalizations.of(context).tabProfile,
      trailing: IconButton(
        tooltip: AppLocalizations.of(context).profileEditProfile,
        onPressed: () => _openEditSheet(context, ref, user),
        icon: const Icon(CupertinoIcons.pencil),
      ),
      onRefresh: () =>
          ref.read(authControllerProvider.notifier).refreshProfile(),
      slivers: [
        SliverToBoxAdapter(
          child: AppResponsiveCenter(
            padding: AppResponsive.sliverPagePadding(context),
            child: AppTwoPane(
              key: const ValueKey('profile-responsive-two-pane'),
              secondaryFirstOnWide: true,
              stackGap: McSpacing.md,
              primary: Column(
                children: [
                  McSection(
                    header: Text(AppLocalizations.of(context).profileInfo),
                    children: [
                      _InfoRow(
                        label: AppLocalizations.of(context).profileNickname,
                        value: _fallback(
                          user.name,
                          AppLocalizations.of(context).profileNotSet,
                        ),
                      ),
                      _InfoRow(
                        label: AppLocalizations.of(context).profileBio,
                        value: _fallback(
                          user.info,
                          AppLocalizations.of(context).profileNoBio,
                        ),
                      ),
                      if (isLegacySchool) _InfoRow(
                        label: AppLocalizations.of(context).profileEmail,
                        value: _fallback(
                          user.email,
                          AppLocalizations.of(context).profileNoEmail,
                        ),
                      ),
                      if (isLegacySchool) _VerificationRow(
                        label: AppLocalizations.of(context)
                            .profileVerifyEmailTitle,
                        isVerified: user.isEmailVerified ?? false,
                        isBusy: isSubmitting,
                        onVerify: () => _startVerification(
                          context: context,
                          ref: ref,
                          sendCode: () => ref
                              .read(authControllerProvider.notifier)
                              .sendEmailCode(),
                          verifyCode: (code) => ref
                              .read(authControllerProvider.notifier)
                              .verifyEmailCode(code: code),
                          successMessage: AppLocalizations.of(context)
                              .profileEmailVerifySuccess,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: McSpacing.md),
                  McSection(
                    header: Text(AppLocalizations.of(context).profileSocial),
                    children: [
                      _NavRow(
                        icon: CupertinoIcons.person_2,
                        title: AppLocalizations.of(context).profileFollowBlock,
                        subtitle: AppLocalizations.of(context)
                            .profileFollowBlockDesc,
                        onTap: () => context.push(AppRoutePaths.following),
                      ),
                      if (showBindingsRow)
                        _NavRow(
                          icon: CupertinoIcons.link,
                          title: AppLocalizations.of(context).profileBindings,
                          subtitle: AppLocalizations.of(context)
                              .profileManageSocialDesc,
                          onTap: () => context.push(AppRoutePaths.bindings),
                        ),
                    ],
                  ),
                  const SizedBox(height: McSpacing.md),
                  McSection(
                    children: [
                      _NavRow(
                        icon: CupertinoIcons.building_2_fill,
                        title: strings.current,
                        subtitle:
                            ref.watch(currentSchoolProvider).asData?.value.name ??
                            SchoolScope.instance.slug,
                        onTap: () => context.push(AppRoutePaths.schools),
                      ),
                      _NavRow(
                        icon: CupertinoIcons.person_crop_circle,
                        title: strings.account,
                        subtitle: strings.accountHint,
                        onTap: () => context.push(AppRoutePaths.account),
                      ),
                    ],
                  ),
                  const SizedBox(height: McSpacing.md),
                  const _ThemeModeSection(showPermissions: true),
                  const SizedBox(height: McSpacing.md),
                  McSection(
                    header: Text(AppLocalizations.of(context).profileAbout),
                    children: [
                      _NavRow(
                        icon: CupertinoIcons.chat_bubble_2_fill,
                        title: AppLocalizations.of(context).feedbackTitle,
                        subtitle: AppLocalizations.of(context).feedbackSubtitle,
                        onTap: () => context.push(AppRoutePaths.feedback),
                      ),
                      _NavRow(
                        icon: CupertinoIcons.doc_text,
                        title: AppLocalizations.of(context).profileTerms,
                        subtitle: AppLocalizations.of(context).profileTermsDesc,
                        onTap: () => context.push(AppRoutePaths.terms),
                      ),
                      _NavRow(
                        icon: CupertinoIcons.shield_lefthalf_fill,
                        title: AppLocalizations.of(context).profilePrivacy,
                        subtitle: AppLocalizations.of(context)
                            .profilePrivacyDesc,
                        onTap: () => context.push(AppRoutePaths.privacy),
                      ),
                      const _AppVersionRow(),
                    ],
                  ),
                  const SizedBox(height: McSpacing.md),
                  McSection(
                    header: Text(AppLocalizations.of(context).profileSecurity),
                    children: [
                      _NavRow(
                        icon: CupertinoIcons.lock_rotation,
                        title: AppLocalizations.of(context)
                            .profileChangePasswordTitle,
                        subtitle: AppLocalizations.of(context)
                            .profileChangePasswordDesc,
                        onTap: () => isLegacySchool
                            ? _openChangePasswordSheet(context)
                            : _resetPassword(context, ref),
                      ),
                      _NavRow(
                        icon: CupertinoIcons.square_arrow_right,
                        title: AppLocalizations.of(context).authLogout,
                        subtitle: AppLocalizations.of(context).authLogoutDesc,
                        destructive: true,
                        onTap: isSubmitting
                            ? null
                            : () => _logout(context, ref),
                      ),
                    ],
                  ),
                ],
              ),
              secondary: _ProfileHero(
                user: user,
                onViewPublicProfile: () =>
                    context.push(buildPublicProfileLocation(user.id)),
              ),
            ),
          ),
        ),
      ],
    );
  }

  Future<void> _logout(BuildContext context, WidgetRef ref) async {
    final confirmed = await showMcConfirmDialog(
      context: context,
      title: AppLocalizations.of(context).profileConfirmLogout,
      message: AppLocalizations.of(context).profileConfirmLogoutDesc,
      cancelText: AppLocalizations.of(context).cancel,
      confirmText: AppLocalizations.of(context).authLogout,
      destructive: true,
    );

    if (confirmed != true) return;

    await ref.read(authControllerProvider.notifier).logout();
  }

  Future<void> _resetPassword(BuildContext context, WidgetRef ref) async {
    final strings = SchoolStrings.of(context);
    final confirmed = await showMcConfirmDialog(
      context: context,
      title: AppLocalizations.of(context).profileChangePasswordTitle,
      message: strings.resetPasswordHint,
      cancelText: strings.cancel,
      confirmText: strings.confirm,
    );
    if (confirmed != true) return;
    await ref
        .read(authControllerProvider.notifier)
        .logout(location: AppRoutePaths.forgotPassword);
  }

  Future<void> _openEditSheet(
    BuildContext context,
    WidgetRef ref,
    UserDto user,
  ) async {
    await showMcBottomSheet<void>(
      context: context,
      contentPadding: _sheetPadding,
      scrollable: true,
      builder: (context) => _ProfileEditSheet(initialUser: user),
    );
  }

  Future<void> _openChangePasswordSheet(BuildContext context) async {
    await showMcBottomSheet<void>(
      context: context,
      contentPadding: _sheetPadding,
      scrollable: true,
      builder: (context) => const ChangePasswordSheet(),
    );
  }

  Future<void> _startVerification({
    required BuildContext context,
    required WidgetRef ref,
    required Future<void> Function() sendCode,
    required Future<void> Function(String code) verifyCode,
    required String successMessage,
  }) async {
    final codeController = TextEditingController();

    try {
      await sendCode();
      if (!context.mounted) return;
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).authSendCodeSuccess,
      );
    } catch (_) {
      final errorMessage = ref
          .read(authControllerProvider)
          .asData
          ?.value
          .errorMessage;
      if (errorMessage != null && errorMessage.isNotEmpty && context.mounted) {
        await McFeedback.showError(context, message: errorMessage);
      }
      codeController.dispose();
      return;
    }

    if (!context.mounted) {
      codeController.dispose();
      return;
    }

    final shouldVerify = await showMcBottomSheet<bool>(
      context: context,
      contentPadding: _sheetPadding,
      scrollable: true,
      builder: (dialogContext) {
        return Padding(
          padding: EdgeInsets.only(
            bottom: MediaQuery.viewInsetsOf(dialogContext).bottom,
          ),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                AppLocalizations.of(context).profileEnterCode,
                textAlign: TextAlign.center,
                style: McTextStyles.navTitle(dialogContext),
              ),
              const SizedBox(height: McSpacing.md),
              McCodeField(controller: codeController),
              const SizedBox(height: McSpacing.md),
              Row(
                children: [
                  Expanded(
                    child: McButton.secondary(
                      expand: true,
                      onPressed: () => Navigator.of(dialogContext).pop(false),
                      child: Text(AppLocalizations.of(context).cancel),
                    ),
                  ),
                  const SizedBox(width: McSpacing.sm),
                  Expanded(
                    child: McButton.primary(
                      expand: true,
                      onPressed: () => Navigator.of(dialogContext).pop(true),
                      child: Text(
                        AppLocalizations.of(context).profileConfirmVerify,
                      ),
                    ),
                  ),
                ],
              ),
            ],
          ),
        );
      },
    );

    if (shouldVerify != true) {
      codeController.dispose();
      return;
    }

    try {
      await verifyCode(codeController.text.trim());
      if (!context.mounted) return;
      await McFeedback.showSuccess(context, message: successMessage);
    } catch (_) {
      final errorMessage = ref
          .read(authControllerProvider)
          .asData
          ?.value
          .errorMessage;
      if (errorMessage != null && errorMessage.isNotEmpty && context.mounted) {
        await McFeedback.showError(context, message: errorMessage);
      }
    } finally {
      codeController.dispose();
    }
  }

  static String _fallback(String? value, String fallback) {
    final trimmed = value?.trim();
    return trimmed == null || trimmed.isEmpty ? fallback : trimmed;
  }
}

class _ProfileHero extends StatelessWidget {
  const _ProfileHero({required this.user, required this.onViewPublicProfile});

  final UserDto user;
  final VoidCallback onViewPublicProfile;

  @override
  Widget build(BuildContext context) {
    return McCard.elevated(
      onPressed: onViewPublicProfile,
      child: Row(
        children: [
          AppAvatar(
            url: user.avatar,
            name: user.name,
            size: 56,
            radius: McRadii.tile,
            isCircle: false,
          ),
          const SizedBox(width: McSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  user.name?.trim().isNotEmpty == true
                      ? user.name!.trim()
                      : AppLocalizations.of(context).profileNoNickname,
                  style: context.mc.textSection,
                ),
                const SizedBox(height: McSpacing.xxs),
                Text(
                  user.info?.trim().isNotEmpty == true
                      ? user.info!.trim()
                      : AppLocalizations.of(context).profileOwnerLowkey,
                  style: context.mc.textMuted,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                ),
              ],
            ),
          ),
          Icon(
            CupertinoIcons.chevron_right,
            size: 18,
            color: context.mc.tertiaryLabel,
          ),
        ],
      ),
    );
  }
}

class _NavRow extends StatelessWidget {
  const _NavRow({
    required this.icon,
    required this.title,
    required this.subtitle,
    this.destructive = false,
    this.onTap,
  });

  final IconData icon;
  final String title;
  final String subtitle;
  final bool destructive;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final color = destructive ? context.mc.destructive : context.mc.primary;
    return McListTile(
      onTap: onTap,
      leading: Icon(icon, color: color),
      title: Text(title),
      titleTextStyle: TextStyle(
        fontSize: 16,
        color: destructive ? context.mc.destructive : null,
      ),
      subtitle: Text(subtitle),
      showChevron: true,
    );
  }
}

class _AppVersionRow extends StatefulWidget {
  const _AppVersionRow();

  @override
  State<_AppVersionRow> createState() => _AppVersionRowState();
}

class _AppVersionRowState extends State<_AppVersionRow> {
  String _versionLabel = '';
  bool _checking = false;

  @override
  void initState() {
    super.initState();
    _loadVersion();
  }

  Future<void> _loadVersion() async {
    try {
      final version = await AppUpdateService.instance.getCurrentVersionLabel();
      if (mounted) {
        setState(() => _versionLabel = version);
      }
    } catch (_) {
      // 忽略测试环境或不支持平台获取版本号失败
    }
  }

  Future<void> _checkUpdates() async {
    if (_checking) return;
    setState(() => _checking = true);
    try {
      final result = await AppUpdateService.instance.checkForUpdate(
        manual: true,
      );
      if (!mounted) return;
      final latest = result.latestRelease;
      if (result.hasUpdate && latest != null) {
        await showAppUpdateDialog(context, release: latest);
      } else {
        await McFeedback.showInfo(
          context,
          message: AppLocalizations.of(context).appUpdateUpToDate,
        );
      }
    } catch (_) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).appUpdateCheckFailed,
      );
    } finally {
      if (mounted) {
        setState(() => _checking = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final canCheck = AppUpdateService.shouldCheckForUpdates();
    final versionText = _versionLabel.isEmpty ? '...' : 'v$_versionLabel';
    final subtitle = _checking
        ? l10n.appUpdateChecking
        : canCheck
        ? l10n.appVersionCheckSubtitle(versionText)
        : l10n.appVersionCurrentSubtitle(versionText);

    return _NavRow(
      icon: CupertinoIcons.arrow_down_circle,
      title: l10n.appVersionTitle,
      subtitle: subtitle,
      onTap: canCheck && !_checking ? _checkUpdates : null,
    );
  }
}

class _ThemeModeSection extends ConsumerWidget {
  const _ThemeModeSection({this.showPermissions = false});

  final bool showPermissions;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final themeMode = ref.watch(themeModeNotifierProvider);
    final currentLocale = ref.watch(localeNotifierProvider);
    final glassStyle = ref.watch(glassStyleNotifierProvider);
    final isLiquidSupported = McGlassTheme.isLiquidSupported(context);
    final l10n = AppLocalizations.of(context);

    return McSection(
      header: Text(l10n.profileDisplaySettings),
      children: [
        McPopoverMenu<AppThemeMode>(
          alignment: McPopoverMenuAlignment.end,
          selectedValue: themeMode,
          onSelected: (mode) =>
              ref.read(themeModeNotifierProvider.notifier).setMode(mode),
          items: [
            for (final mode in AppThemeMode.values)
              McPopoverMenuItem(
                value: mode,
                label: _themeModeLabel(mode, l10n),
                icon: mode.icon,
              ),
          ],
          child: McListTile(
            leading: Icon(themeMode.icon, color: context.mc.primary),
            title: Text(l10n.themeMode),
            titleTextStyle: const TextStyle(fontSize: 16),
            trailing: Text(
              _themeModeLabel(themeMode, l10n),
              textAlign: TextAlign.end,
              style: const TextStyle(fontSize: 15),
            ),
          ),
        ),
        // The menu marks no row for a null value, so null (follow the system)
        // is an empty language code here.
        McPopoverMenu<String>(
          alignment: McPopoverMenuAlignment.end,
          selectedValue: currentLocale?.languageCode ?? '',
          onSelected: (code) => ref
              .read(localeNotifierProvider.notifier)
              .setLocale(code.isEmpty ? null : Locale(code)),
          items: [
            McPopoverMenuItem(value: '', label: l10n.followSystem),
            for (final locale in supportedLocales)
              McPopoverMenuItem(
                value: locale.languageCode,
                label: _localeLabel(locale, l10n),
              ),
          ],
          child: McListTile(
            leading: Icon(CupertinoIcons.globe, color: context.mc.primary),
            title: Text(l10n.settingsLanguage),
            titleTextStyle: const TextStyle(fontSize: 16),
            trailing: Text(
              _localeLabel(currentLocale, l10n),
              textAlign: TextAlign.end,
              style: const TextStyle(fontSize: 15),
            ),
          ),
        ),
        McListTile(
          leading: Icon(CupertinoIcons.sparkles, color: context.mc.primary),
          title: Text(l10n.settingsLiquidGlass),
          titleTextStyle: const TextStyle(fontSize: 16),
          subtitle: Text(
            isLiquidSupported
                ? l10n.settingsLiquidGlassDesc
                : l10n.settingsLiquidGlassUnsupported,
          ),
          trailing: McSwitch(
            key: const ValueKey('liquid-glass-switch'),
            value: isLiquidSupported && glassStyle == McGlassStyle.liquid,
            onChanged: isLiquidSupported
                ? (enabled) => ref
                      .read(glassStyleNotifierProvider.notifier)
                      .setLiquidEnabled(enabled)
                : null,
          ),
        ),
        if (showPermissions)
          _NavRow(
            icon: CupertinoIcons.lock_shield,
            title: l10n.permissionSettingsTitle,
            subtitle: l10n.permissionSettingsEntryDesc,
            onTap: () => context.push(AppRoutePaths.permissions),
          ),
      ],
    );
  }

  String _themeModeLabel(AppThemeMode mode, AppLocalizations l10n) {
    return switch (mode) {
      AppThemeMode.system => l10n.themeSystem,
      AppThemeMode.light => l10n.themeLight,
      AppThemeMode.dark => l10n.themeDark,
    };
  }

  String _localeLabel(Locale? locale, AppLocalizations l10n) {
    if (locale == null) return l10n.followSystem;

    return switch (locale.languageCode) {
      'zh' => l10n.language_zh,
      'en' => l10n.language_en,
      'ja' => l10n.language_ja,
      'ru' => l10n.language_ru,
      'fr' => l10n.language_fr,
      'de' => l10n.language_de,
      'ko' => l10n.language_ko,
      _ => locale.toString(),
    };
  }
}

class _InfoRow extends StatelessWidget {
  const _InfoRow({required this.label, required this.value});

  final String label;
  final String value;

  /// Whether label and value fit on one line of a row this wide.
  bool _fitsOnOneLine(BuildContext context, double rowWidth) {
    if (value.contains('\n')) return false;
    double widthOf(String text) {
      final painter = TextPainter(
        text: TextSpan(
          text: text,
          style: DefaultTextStyle.of(context).style.merge(
            const TextStyle(fontSize: 16),
          ),
        ),
        textDirection: Directionality.of(context),
        textScaler: MediaQuery.textScalerOf(context),
      )..layout();
      final width = painter.width;
      painter.dispose();
      return width;
    }

    final valueWidth = widthOf(value);
    // McListTile gives the trailing widget at most half of the screen.
    return valueWidth <= MediaQuery.widthOf(context) * 0.5 &&
        widthOf(label) + McSpacing.sm + valueWidth <=
            rowWidth - 2 * McSpacing.md;
  }

  @override
  Widget build(BuildContext context) {
    return LayoutBuilder(
      builder: (context, constraints) =>
          _fitsOnOneLine(context, constraints.maxWidth)
          ? McListTile(
              title: Text(label),
              titleTextStyle: const TextStyle(fontSize: 16),
              trailing: Text(value, style: const TextStyle(fontSize: 15)),
            )
          : McListTile(
              title: Text(label),
              titleTextStyle: const TextStyle(fontSize: 16),
              subtitle: Text(value),
            ),
    );
  }
}

class _VerificationRow extends StatelessWidget {
  const _VerificationRow({
    required this.label,
    required this.isVerified,
    required this.isBusy,
    required this.onVerify,
  });

  final String label;
  final bool isVerified;
  final bool isBusy;
  final VoidCallback onVerify;

  @override
  Widget build(BuildContext context) {
    return McListTile(
      title: Text(label),
      titleTextStyle: const TextStyle(fontSize: 16),
      subtitle: Text(
        isVerified
            ? AppLocalizations.of(context).profileEmailVerified
            : AppLocalizations.of(context).profileEmailNotVerified,
      ),
      trailing: isVerified
          ? Icon(
              CupertinoIcons.check_mark_circled_solid,
              color: context.mc.success,
              size: 20,
            )
          : McButton.ghost(
              size: McButtonSize.small,
              padding: const EdgeInsets.symmetric(vertical: 6),
              onPressed: isBusy ? null : onVerify,
              child: Text(AppLocalizations.of(context).profileVerifyEmail),
            ),
    );
  }
}

class _ProfileEditSheet extends ConsumerStatefulWidget {
  const _ProfileEditSheet({required this.initialUser});

  final UserDto initialUser;

  @override
  ConsumerState<_ProfileEditSheet> createState() => _ProfileEditSheetState();
}

class _ProfileEditSheetState extends ConsumerState<_ProfileEditSheet> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _nameController;
  late final TextEditingController _infoController;

  @override
  void initState() {
    super.initState();
    _nameController = TextEditingController(
      text: widget.initialUser.name ?? '',
    );
    _infoController = TextEditingController(
      text: widget.initialUser.info ?? '',
    );
  }

  @override
  void dispose() {
    _nameController.dispose();
    _infoController.dispose();
    super.dispose();
  }

  void _generateRandomAvatar() {
    ref
        .read(profileEditControllerProvider(widget.initialUser).notifier)
        .generateRandomAvatar();
  }

  Future<void> _pickFromGallery() async {
    await ref
        .read(profileEditControllerProvider(widget.initialUser).notifier)
        .pickFromGallery();
  }

  Future<void> _takePhoto() async {
    final granted = await requestCameraPermission();
    if (!granted) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).permissionCameraNeeded,
      );
      return;
    }

    await ref
        .read(profileEditControllerProvider(widget.initialUser).notifier)
        .takePhoto();
  }

  void _showAvatarOptions() {
    showCupertinoModalPopup<void>(
      context: context,
      builder: (ctx) => McActionSheet(
        title: Text(AppLocalizations.of(context).authSelectAvatar),
        actions: [
          if (SchoolScope.instance.slug == legacySchoolSlug)
          McActionSheetAction(
            onPressed: () {
              Navigator.pop(ctx);
              _generateRandomAvatar();
            },
            child: Text(AppLocalizations.of(context).authRandomAvatar),
          ),
          McActionSheetAction(
            onPressed: () {
              Navigator.pop(ctx);
              _pickFromGallery();
            },
            child: Text(AppLocalizations.of(context).authPickFromGallery),
          ),
          McActionSheetAction(
            onPressed: () {
              Navigator.pop(ctx);
              _takePhoto();
            },
            child: Text(AppLocalizations.of(context).authTakePhoto),
          ),
        ],
        cancelButton: McActionSheetAction(
          isDefaultAction: true,
          onPressed: () => Navigator.pop(ctx),
          child: Text(AppLocalizations.of(context).cancel),
        ),
      ),
    );
  }

  Future<void> _submit() async {
    if (_formKey.currentState?.validate() != true) return;
    try {
      await ref
          .read(profileEditControllerProvider(widget.initialUser).notifier)
          .submit(name: _nameController.text, info: _infoController.text);
      if (!mounted) return;
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).profileUpdated,
      );
      if (!mounted) return;
      Navigator.of(context).pop();
    } on ProfileAvatarUploadException {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: AppLocalizations.of(context).errorAvatarUploadFailed,
        );
      }
    } catch (_) {
      final errorMessage = ref
          .read(authControllerProvider)
          .asData
          ?.value
          .errorMessage;
      if (mounted) {
        await McFeedback.showError(
          context,
          message: errorMessage?.isNotEmpty == true
              ? errorMessage!
              : AppLocalizations.of(context).profileUpdateFailed,
        );
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final authState = ref.watch(authControllerProvider).asData?.value;
    final editState = ref.watch(
      profileEditControllerProvider(widget.initialUser),
    );
    final isSubmitting =
        editState.isSaving || (authState?.isSubmitting ?? false);

    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: Form(
        key: _formKey,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              l10n.profileEditProfile,
              textAlign: TextAlign.center,
              style: McTextStyles.navTitle(context),
            ),
            const SizedBox(height: McSpacing.md),

            // Avatar picker
            Center(
              child: GestureDetector(
                onTap: isSubmitting ? null : _showAvatarOptions,
                child: Stack(
                  clipBehavior: Clip.none,
                  children: [
                    _AvatarPreview(
                      file: editState.avatarFile,
                      url: editState.avatarUrl,
                      name: _nameController.text,
                    ),
                    Positioned(
                      right: -4,
                      bottom: -4,
                      child: Container(
                        width: 32,
                        height: 32,
                        decoration: BoxDecoration(
                          color: context.mc.primary,
                          shape: BoxShape.circle,
                        ),
                        child: const Icon(
                          CupertinoIcons.camera,
                          size: 16,
                          color: CupertinoColors.white,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(height: McSpacing.xs),
            Text(
              l10n.profileClickToChangeAvatar,
              textAlign: TextAlign.center,
              style: McTextStyles.footnote(context),
            ),
            const SizedBox(height: McSpacing.md),

            McFormSection(
              labelWidth: 64,
              children: [
                McField.text(
                  controller: _nameController,
                  label: l10n.profileNickname,
                  placeholder: l10n.profileNickname,
                  maxLength: DtoLimits.userNameMax,
                  textInputAction: TextInputAction.next,
                  validator: (v) => optionalMaxValidator(
                    v,
                    max: DtoLimits.userNameMax,
                    maxMessage: l10n.validatorNameTooLong(
                      DtoLimits.userNameMax,
                    ),
                  ),
                ),
                McField.text(
                  controller: _infoController,
                  placeholder: l10n.profileBioPlaceholder,
                  minLines: 2,
                  maxLines: 3,
                  maxLength: DtoLimits.userInfoMax,
                  validator: (v) => optionalMaxValidator(
                    v,
                    max: DtoLimits.userInfoMax,
                    maxMessage: l10n.profileBioTooLong(DtoLimits.userInfoMax),
                  ),
                ),
              ],
            ),
            const SizedBox(height: McSpacing.md),
            McButton.primary(
              expand: true,
              loading: isSubmitting,
              onPressed: _submit,
              child: Text(
                isSubmitting ? l10n.profileSaving : l10n.profileSaveChanges,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _AvatarPreview extends StatelessWidget {
  const _AvatarPreview({required this.file, required this.url, this.name});

  final XFile? file;
  final String url;
  final String? name;

  @override
  Widget build(BuildContext context) {
    final localFile = file;
    if (localFile == null) {
      return AppAvatar(url: url, name: name, size: 88, radius: 44);
    }

    return Container(
      width: 88,
      height: 88,
      decoration: BoxDecoration(
        color: context.mc.secondary,
        borderRadius: BorderRadius.circular(44),
      ),
      clipBehavior: Clip.antiAlias,
      child: Image(
        image: CoverImage.square(
          FileImage(File(localFile.path)),
          88,
          MediaQuery.devicePixelRatioOf(context),
        ),
        fit: BoxFit.cover,
      ),
    );
  }
}
