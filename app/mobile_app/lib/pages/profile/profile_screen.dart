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
import '../../school/school_models.dart';
import '../../providers/glass_style_provider.dart';
import '../../providers/locale_provider.dart';
import '../../providers/theme_provider.dart';
import '../../router/app_router.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../school/school_strings.dart';
import '../../services/app_permissions_service.dart';
import '../../services/app_update_service.dart';
import '../../services/error_messages.dart';
import '../../utils/dto_validation.dart';
import '../../utils/oauth_providers.dart';
import 'change_password_sheet.dart';
import 'profile_edit_controller.dart';

const _sheetPadding = EdgeInsets.fromLTRB(16, 8, 16, 24);

final _accountOverviewProvider = FutureProvider.autoDispose<AccountOverview?>((
  ref,
) async {
  final (userId, hasToken) = ref.watch(
    authControllerProvider.select((state) {
      final session = state.asData?.value.session;
      return (session?.user?.id, session?.hasToken ?? false);
    }),
  );
  if (userId == null || !hasToken) return null;
  return ref.watch(schoolServiceProvider).overview();
}, retry: (_, _) => null);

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
    final strings = SchoolStrings.of(context);

    if (user == null) {
      return McPageScaffold(
        title: AppLocalizations.of(context).tabProfile,
        slivers: [
          McSliverCenter(
            child: McResponsiveCenter(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  McEmpty.placeholder(
                    icon: CupertinoIcons.person,
                    title: AppLocalizations.of(context).profileNotLoggedIn,
                    description: AppLocalizations.of(context)
                        .profileNotLoggedInDesc,
                    card: false,
                    action: McButton.primary(
                      onPressed: () => context.go(AppRoutePaths.login),
                      child: Text(AppLocalizations.of(context).profileGoLogin),
                    ),
                  ),
                  const SizedBox(height: McSpacing.xl),
                  const _ThemeModeSection(),
                ],
              ),
            ),
          ),
        ],
      );
    }

    final overview = ref.watch(_accountOverviewProvider).asData?.value;
    return McPageScaffold(
      title: AppLocalizations.of(context).tabProfile,
      trailing: IconButton(
        tooltip: AppLocalizations.of(context).profileEditProfile,
        onPressed: () => _openEditSheet(context, ref, user),
        icon: const Icon(CupertinoIcons.pencil),
      ),
      onRefresh: () async {
        ref.invalidate(_accountOverviewProvider);
        await ref.read(authControllerProvider.notifier).refreshProfile();
      },
      slivers: [
        SliverToBoxAdapter(
          child: McResponsiveCenter(
            padding: McResponsive.sliverPagePadding(context),
            child: McTwoPane(
              key: const ValueKey('profile-responsive-two-pane'),
              secondaryFirstOnWide: true,
              stackGap: McSpacing.xl,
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
                      if (overview != null) ...[
                        _InfoRow(
                          label: AppLocalizations.of(context).profileEmail,
                          value: _fallback(
                            overview.maskedEmail,
                            AppLocalizations.of(context).profileNoEmail,
                          ),
                        ),
                        _InfoRow(
                          label: AppLocalizations.of(context).profilePhone,
                          value: _fallback(
                            overview.maskedPhone,
                            AppLocalizations.of(context).profileNoEmail,
                          ),
                        ),
                      ],
                    ],
                  ),
                  const SizedBox(height: McSpacing.xl),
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
                      _NavRow(
                        icon: CupertinoIcons.building_2_fill,
                        title: strings.current,
                        subtitle:
                            ref
                                .watch(currentSchoolProvider)
                                .asData
                                ?.value
                                .name ??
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
                  const SizedBox(height: McSpacing.xl),
                  const _ThemeModeSection(showPermissions: true),
                  const SizedBox(height: McSpacing.xl),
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
                  const SizedBox(height: McSpacing.xl),
                  McSection(
                    header: Text(AppLocalizations.of(context).profileSecurity),
                    children: [
                      _NavRow(
                        icon: CupertinoIcons.mail,
                        title: strings.changeContact,
                        subtitle: strings.changeContactDesc,
                        onTap: () => _openChangeContactSheet(context),
                      ),
                      _NavRow(
                        icon: CupertinoIcons.lock_rotation,
                        title: AppLocalizations.of(context)
                            .profileChangePasswordTitle,
                        subtitle: AppLocalizations.of(context)
                            .profileChangePasswordDesc,
                        onTap: () => _openChangePasswordSheet(context),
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

  Future<void> _openChangeContactSheet(BuildContext context) async {
    await showMcBottomSheet<void>(
      context: context,
      contentPadding: _sheetPadding,
      scrollable: true,
      builder: (context) => const _ChangeContactSheet(),
    );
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
      titleTextStyle: destructive
          ? TextStyle(color: context.mc.destructive)
          : null,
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
        McMenuTile<AppThemeMode>(
          leading: Icon(themeMode.icon, color: context.mc.primary),
          title: Text(l10n.themeMode),
          items: [
            for (final mode in AppThemeMode.values)
              McPopoverMenuItem(
                value: mode,
                label: _themeModeLabel(mode, l10n),
                icon: mode.icon,
              ),
          ],
          selectedValue: themeMode,
          onSelected: (mode) =>
              ref.read(themeModeNotifierProvider.notifier).setMode(mode),
        ),
        // McMenuTile values cannot be null, so null (follow the system) is an
        // empty language code here.
        McMenuTile<String>(
          leading: Icon(CupertinoIcons.globe, color: context.mc.primary),
          title: Text(l10n.settingsLanguage),
          items: [
            McPopoverMenuItem(value: '', label: l10n.followSystem),
            for (final locale in supportedLocales)
              McPopoverMenuItem(
                value: locale.languageCode,
                label: _localeLabel(locale, l10n),
              ),
          ],
          selectedValue: currentLocale?.languageCode ?? '',
          onSelected: (code) => ref
              .read(localeNotifierProvider.notifier)
              .setLocale(code.isEmpty ? null : Locale(code)),
        ),
        McListTile(
          leading: Icon(CupertinoIcons.sparkles, color: context.mc.primary),
          title: Text(l10n.settingsLiquidGlass),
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
          style: DefaultTextStyle.of(context).style
              .merge(const TextStyle(fontSize: 17)),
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
          ? McListTile(title: Text(label), trailing: Text(value))
          : McListTile(title: Text(label), subtitle: Text(value)),
    );
  }
}

class _ChangeContactSheet extends ConsumerStatefulWidget {
  const _ChangeContactSheet();

  @override
  ConsumerState<_ChangeContactSheet> createState() =>
      _ChangeContactSheetState();
}

class _ChangeContactSheetState extends ConsumerState<_ChangeContactSheet> {
  final _contactController = TextEditingController();
  final _codeController = TextEditingController();
  String? _flowId;
  bool _busy = false;

  @override
  void dispose() {
    _contactController.dispose();
    _codeController.dispose();
    super.dispose();
  }

  Future<bool> _run(Future<void> Function() action) async {
    if (_busy) return false;
    setState(() => _busy = true);
    try {
      await action();
      return true;
    } catch (error) {
      if (mounted) {
        await McFeedback.showError(
          context,
          message: extractErrorFromException(error),
        );
      }
      return false;
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _sendCode() async {
    final contact = _contactController.text.trim();
    if (contact.isEmpty) {
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).validatorEmailOrPhoneRequired,
      );
      return;
    }
    await _run(() async {
      final flowId = await ref
          .read(schoolServiceProvider)
          .sendContactCode(contact);
      if (mounted) {
        _codeController.clear();
        setState(() => _flowId = flowId);
      }
      if (mounted) {
        await McFeedback.showSuccess(
          context,
          message: AppLocalizations.of(context).authSendCodeSuccess,
        );
      }
    });
  }

  Future<void> _confirm() async {
    final flowId = _flowId;
    if (flowId == null) return;
    if (_codeController.text.trim().isEmpty) {
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).validatorCodeRequired,
      );
      return;
    }
    final done = await _run(() async {
      await ref
          .read(schoolServiceProvider)
          .changeContact(
            flowId: flowId,
            contact: _contactController.text.trim(),
            code: _codeController.text.trim(),
          );
      ref.invalidate(_accountOverviewProvider);
      await ref.read(authControllerProvider.notifier).refreshProfile();
    });
    if (!done || !mounted) return;
    await McFeedback.showSuccess(
      context,
      message: SchoolStrings.of(context).contactChanged,
    );
    if (mounted) Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final strings = SchoolStrings.of(context);
    return Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          strings.changeContact,
          textAlign: TextAlign.center,
          style: McTextStyles.navTitle(context),
        ),
        const SizedBox(height: McSpacing.md),
        McField.text(
          controller: _contactController,
          label: l10n.authAccountPlaceholder,
          placeholder: strings.newContactPlaceholder,
          enabled: !_busy && _flowId == null,
        ),
        if (_flowId != null) ...[
          Wrap(
            alignment: WrapAlignment.spaceBetween,
            children: [
              CupertinoButton(
                onPressed: _busy
                    ? null
                    : () {
                        _codeController.clear();
                        setState(() => _flowId = null);
                      },
                child: Text(l10n.edit),
              ),
              CupertinoButton(
                onPressed: _busy ? null : _sendCode,
                child: Text(l10n.authResendCode),
              ),
            ],
          ),
          McCodeField(
            controller: _codeController,
            semanticLabel: l10n.authVerificationCode,
          ),
        ],
        const SizedBox(height: McSpacing.md),
        McButton.primary(
          expand: true,
          loading: _busy,
          onPressed: _flowId == null ? _sendCode : _confirm,
          child: Text(
            _flowId == null ? l10n.authSendCode : l10n.profileConfirmVerify,
          ),
        ),
      ],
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

  Future<void> _showAvatarOptions() async {
    final l10n = AppLocalizations.of(context);
    final action = await showMcActionSheet<String>(
      context: context,
      title: l10n.authSelectAvatar,
      cancelText: l10n.cancel,
      options: [
        McActionSheetOption(
          value: 'gallery',
          label: l10n.authPickFromGallery,
          icon: CupertinoIcons.photo,
        ),
        McActionSheetOption(
          value: 'camera',
          label: l10n.authTakePhoto,
          icon: CupertinoIcons.camera,
        ),
      ],
    );
    if (!mounted || action == null) return;
    switch (action) {
      case 'gallery':
        _pickFromGallery();
      case 'camera':
        _takePhoto();
    }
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

    return Form(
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
                  maxMessage: l10n.validatorNameTooLong(DtoLimits.userNameMax),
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
