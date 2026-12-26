import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../models/user.dart';
import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../services/error_messages.dart';
import '../../ui/app_responsive.dart';
import '../../utils/oauth_providers.dart';
import '../../l10n/app_localizations.dart';

class BindingScreen extends ConsumerWidget {
  const BindingScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final authState = ref.watch(authControllerProvider).asData?.value;
    final user = authState?.user;
    final providersAsync = ref.watch(externalOAuthProvidersProvider);

    return McPageScaffold(
      title: AppLocalizations.of(context).bindingTitle,
      navigationBarStyle: McNavigationBarStyle.compact,
      onRefresh: () async {
        ref.invalidate(externalOAuthProvidersProvider);
        await Future.wait([
          ref.read(authControllerProvider.notifier).refreshProfile(),
          ref.read(externalOAuthProvidersProvider.future),
        ]);
      },
      slivers: [
        SliverToBoxAdapter(
          child: AppResponsiveCenter(
            padding: AppResponsive.sliverPagePadding(context),
            child: _BindingSection(
              user: user,
              enabledProviderIds: providersAsync.asData?.value ?? const [],
              isLoadingProviders: providersAsync.isLoading,
            ),
          ),
        ),
      ],
    );
  }
}

class _BindingSection extends StatelessWidget {
  const _BindingSection({
    required this.user,
    required this.enabledProviderIds,
    required this.isLoadingProviders,
  });

  final UserDto? user;
  final List<String> enabledProviderIds;
  final bool isLoadingProviders;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final items = resolveBindingOAuthProviders(enabledProviderIds, user);

    if (items.isEmpty) {
      if (isLoadingProviders) {
        return const Padding(
          padding: EdgeInsets.symmetric(vertical: McSpacing.xxl),
          child: Center(child: CupertinoActivityIndicator()),
        );
      }
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: McSpacing.xxl),
        child: Center(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                CupertinoIcons.link,
                size: 36,
                color: context.mc.secondaryLabel,
              ),
              const SizedBox(height: McSpacing.sm),
              Text(
                l10n.oauthNotBound,
                style: context.mc.textMuted,
              ),
            ],
          ),
        ),
      );
    }

    return McSection(
      footer: Text(l10n.bindingSubtitle),
      children: [
        for (final item in items)
          _BindingRow(
            item: item,
            label: item.meta.localizedLabel(l10n),
            onBind: () => _handleBind(context, item.meta.id),
            onUnbind: () => _handleUnbind(
              context,
              providerId: item.meta.id,
              providerLabel: item.meta.localizedLabel(l10n),
              currentUser: user,
            ),
          ),
      ],
    );
  }

  static void _handleBind(BuildContext context, String provider) {
    final location = Uri(
      path: AppRoutePaths.oauthWebView,
      queryParameters: {
        'provider': provider,
        'purpose': 'bind',
        '_ts': DateTime.now().microsecondsSinceEpoch.toString(),
      },
    ).toString();
    context.push(location);
  }

  static Future<void> _handleUnbind(
    BuildContext context, {
    required String providerId,
    required String providerLabel,
    required UserDto? currentUser,
  }) async {
    if (currentUser == null) {
      final l10n = AppLocalizations.of(context);
      await McFeedback.showError(context, message: l10n.postPleaseLogin);
      return;
    }

    if (!_hasText(currentUser.email) && !_hasText(currentUser.phone)) {
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).bindingFirstWarning,
      );
      return;
    }

    final confirmed = await McFeedback.confirm(
      context,
      title: AppLocalizations.of(context)
          .bindingUnbindCheckTitle(providerLabel),
      message: AppLocalizations.of(context).bindingUnbindCheckDesc,
      confirmText: AppLocalizations.of(context).bindingContinue,
      destructive: true,
      barrierDismissible: true,
    );
    if (confirmed != true || !context.mounted) return;

    final success = await showMcDialog<bool>(
      context: context,
      barrierDismissible: false,
      title: AppLocalizations.of(context).bindingUnbindTitle(providerLabel),
      // Actions live inside the content so their labels and enabled state can
      // follow the widget's submitting state.
      content: _UnbindThirdPartyDialog(
        provider: providerId,
        user: currentUser,
      ),
    );

    if (success == true && context.mounted) {
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context)
            .bindingUnboundSuccess(providerLabel),
      );
    }
  }

  static bool _hasText(String? value) =>
      value != null && value.trim().isNotEmpty;
}

class _BindingRow extends StatelessWidget {
  const _BindingRow({
    required this.item,
    required this.label,
    required this.onBind,
    required this.onUnbind,
  });

  final BindingOAuthProviderItem item;
  final String label;
  final VoidCallback onBind;
  final VoidCallback onUnbind;

  @override
  Widget build(BuildContext context) {
    return McListTile(
      leading: Icon(item.meta.icon, color: context.mc.primary),
      title: Text(label),
      subtitle: item.isBound
          ? Text(AppLocalizations.of(context).bindingBound)
          : null,
      trailing: item.isBound
          ? McButton.ghost(
              size: McButtonSize.small,
              padding: const EdgeInsets.symmetric(vertical: 6),
              onPressed: onUnbind,
              child: Text(
                AppLocalizations.of(context).bindingUnbind,
                style: TextStyle(color: context.mc.destructive),
              ),
            )
          : item.isEnabled
          ? McButton.ghost(
              size: McButtonSize.small,
              padding: const EdgeInsets.symmetric(vertical: 6),
              onPressed: onBind,
              child: Text(AppLocalizations.of(context).bindingGoBind),
            )
          : null,
    );
  }
}

class _VerificationChannel {
  const _VerificationChannel({
    required this.id,
    required this.label,
    required this.destination,
    required this.icon,
  });

  final String id;
  final String label;
  final String destination;
  final IconData icon;
}

class _UnbindThirdPartyDialog extends ConsumerStatefulWidget {
  const _UnbindThirdPartyDialog({required this.provider, required this.user});

  final String provider;
  final UserDto user;

  @override
  ConsumerState<_UnbindThirdPartyDialog> createState() =>
      _UnbindThirdPartyDialogState();
}

class _UnbindThirdPartyDialogState
    extends ConsumerState<_UnbindThirdPartyDialog> {
  // The default padding wraps the labels on a 320pt wide phone.
  static const _actionPadding = EdgeInsets.symmetric(
    vertical: 14,
    horizontal: 8,
  );

  final _codeController = TextEditingController();
  Timer? _timer;
  int _countdown = 0;
  bool _isSending = false;
  bool _isSubmitting = false;
  String? _errorMessage;
  late final List<_VerificationChannel> _channels;
  _VerificationChannel? _selectedChannel;

  @override
  void initState() {
    super.initState();
    _channels = [
      if (_hasText(widget.user.email))
        _VerificationChannel(
          id: 'email',
          label: AppLocalizations.of(context).bindingEmailTab,
          destination: widget.user.email!,
          icon: CupertinoIcons.mail,
        ),
      if (_hasText(widget.user.phone))
        _VerificationChannel(
          id: 'phone',
          label: AppLocalizations.of(context).bindingPhoneTab,
          destination: widget.user.phone!,
          icon: CupertinoIcons.phone,
        ),
    ];
    _selectedChannel = _channels.isEmpty ? null : _channels.first;
  }

  @override
  void dispose() {
    _timer?.cancel();
    _codeController.dispose();
    super.dispose();
  }

  Future<void> _sendCode() async {
    final channel = _selectedChannel;
    if (channel == null || _isSending || _countdown > 0) return;

    setState(() {
      _isSending = true;
      _errorMessage = null;
    });

    try {
      final notifier = ref.read(authControllerProvider.notifier);
      if (channel.id == 'email') {
        await notifier.sendEmailCode(purpose: 'unbind-third-party');
      } else {
        await notifier.sendPhoneCode();
      }
      _startCountdown();
      if (mounted) {
        await McFeedback.showSuccess(
          context,
          message: AppLocalizations.of(context).bindingCodeSent,
        );
      }
    } catch (error) {
      if (mounted) {
        setState(() => _errorMessage = extractErrorFromException(error));
      }
    } finally {
      if (mounted) {
        setState(() => _isSending = false);
      }
    }
  }

  Future<void> _submit() async {
    final channel = _selectedChannel;
    final code = _codeController.text.trim();
    if (channel == null || code.isEmpty || _isSubmitting) {
      setState(
        () => _errorMessage = AppLocalizations.of(context).bindingEnterCode,
      );
      return;
    }

    setState(() {
      _isSubmitting = true;
      _errorMessage = null;
    });

    try {
      await ref
          .read(authControllerProvider.notifier)
          .unbindThirdParty(
            provider: widget.provider,
            channel: channel.id,
            code: code,
          );
      if (mounted) {
        Navigator.of(context).pop(true);
      }
    } catch (error) {
      if (mounted) {
        setState(() => _errorMessage = extractErrorFromException(error));
      }
    } finally {
      if (mounted) {
        setState(() => _isSubmitting = false);
      }
    }
  }

  void _startCountdown() {
    _timer?.cancel();
    setState(() => _countdown = 60);
    _timer = Timer.periodic(const Duration(seconds: 1), (timer) {
      if (_countdown <= 1) {
        timer.cancel();
        if (mounted) setState(() => _countdown = 0);
        return;
      }
      if (mounted) setState(() => _countdown -= 1);
    });
  }

  @override
  Widget build(BuildContext context) {
    final channel = _selectedChannel;

    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        Text(
          AppLocalizations.of(context).bindingUnbindDesc,
          style: context.mc.textMuted,
          textAlign: TextAlign.center,
        ),
        const SizedBox(height: McSpacing.sm),
        if (_channels.length > 1)
          McSegmentedControl<String>(
            groupValue: channel?.id,
            children: {
              for (final item in _channels)
                item.id: Text(item.label),
            },
            onValueChanged: (value) {
              if (_isSubmitting || _isSending || value == null) return;
              final next = _channels.firstWhere(
                (item) => item.id == value,
                orElse: () => _channels.first,
              );
              setState(() {
                _selectedChannel = next;
                _errorMessage = null;
              });
            },
          ),
        if (channel != null) ...[
          const SizedBox(height: McSpacing.sm),
          Row(
            children: [
              Icon(channel.icon, size: 16, color: context.mc.primary),
              const SizedBox(width: McSpacing.xs),
              Expanded(
                child: Text(
                  channel.destination,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: context.mc.textMuted,
                ),
              ),
            ],
          ),
        ],
        const SizedBox(height: McSpacing.sm),
        McCodeField(
          controller: _codeController,
          onFieldSubmitted: (_) => _submit(),
          footer: McButton.ghost(
            size: McButtonSize.small,
            padding: EdgeInsets.zero,
            onPressed: _isSending || _countdown > 0 || channel == null
                ? null
                : _sendCode,
            child: Text(
              _countdown > 0
                  ? '${_countdown}s'
                  : _isSending
                  ? AppLocalizations.of(context).bindingSending
                  : AppLocalizations.of(context).bindingSendCode,
            ),
          ),
        ),
        if (_errorMessage != null) ...[
          const SizedBox(height: McSpacing.xs),
          Text(
            _errorMessage!,
            style: McTextStyles.footnote(
              context,
            ).copyWith(color: context.mc.destructive),
          ),
        ],
        const SizedBox(height: McSpacing.md),
        Row(
          children: [
            Expanded(
              child: McButton.secondary(
                expand: true,
                padding: _actionPadding,
                onPressed: _isSubmitting
                    ? null
                    : () => Navigator.of(context).pop(false),
                child: Text(AppLocalizations.of(context).cancel),
              ),
            ),
            const SizedBox(width: McSpacing.sm),
            Expanded(
              child: McButton.danger(
                expand: true,
                loading: _isSubmitting,
                padding: _actionPadding,
                onPressed: _submit,
                child: Text(
                  _isSubmitting
                      ? AppLocalizations.of(context).bindingUnbinding
                      : AppLocalizations.of(context).bindingConfirmUnbind,
                ),
              ),
            ),
          ],
        ),
      ],
    );
  }

  static bool _hasText(String? value) =>
      value != null && value.trim().isNotEmpty;
}
