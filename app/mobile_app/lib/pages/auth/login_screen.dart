import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../components/slider_captcha.dart';
import '../../services/auth_service.dart' show CaptchaScene;
import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../services/error_messages.dart';
import '../../utils/oauth_providers.dart';
import '../school/join_school_screen.dart';
import '../school/school_switch_tile.dart';
import 'auth_agreement.dart';
import 'auth_scaffold.dart';
import 'password_form_field.dart';

enum _LoginMode { password, otp }

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  static final _emailRegex = RegExp(r'^[^\s@]+@[^\s@]+\.[^\s@]+$');
  static final _phoneRegex = RegExp(r'^1[3-9]\d{9}$');

  final _formKey = GlobalKey<FormState>();
  final _accountController = TextEditingController();
  final _passwordController = TextEditingController();
  _LoginMode _loginMode = _LoginMode.password;
  bool _isSendingCode = false;
  bool _agreedToTerms = false;

  @override
  void dispose() {
    _accountController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  Future<void> _sendCodeAndProceed() async {
    if (!_formKey.currentState!.validate()) {
      return;
    }

    if (!_agreedToTerms) {
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).authMustAgreeTerms,
      );
      return;
    }

    final account = _accountController.text.trim();
    final captchaToken = await _showCaptcha(account);
    if (captchaToken == null || !mounted) return;

    setState(() => _isSendingCode = true);
    try {
      await ref
          .read(authControllerProvider.notifier)
          .sendLoginCode(account: account, captchaToken: captchaToken);
      if (!mounted) return;
      setState(() => _isSendingCode = false);
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).authSendCodeSuccess,
      );
      if (!mounted) return;
      context.pushNamed(
        AppRouteNames.loginVerify,
        queryParameters: {'account': account},
      );
    } catch (error) {
      if (!mounted) return;
      setState(() => _isSendingCode = false);
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    }
  }

  Future<String?> _showCaptcha(String account) {
    final l10n = AppLocalizations.of(context);
    return showMcDialog<String>(
      context: context,
      barrierDismissible: false,
      title: l10n.captchaComplete,
      message: l10n.captchaDragSlider,
      content: Builder(
        builder: (dialogContext) => SliderCaptcha(
          scene: CaptchaScene.login,
          account: account,
          onVerify: (token) => Navigator.of(dialogContext).pop(token),
          onCancel: () => Navigator.of(dialogContext).pop(),
        ),
      ),
    );
  }

  void _handleOAuthLogin(String provider) {
    final location = Uri(
      path: AppRoutePaths.oauthWebView,
      queryParameters: {
        'provider': provider,
        '_ts': DateTime.now().microsecondsSinceEpoch.toString(),
      },
    ).toString();
    context.push(location);
  }

  Future<void> _submit() async {
    if (_loginMode == _LoginMode.otp) {
      await _sendCodeAndProceed();
      return;
    }

    if (!_formKey.currentState!.validate()) {
      return;
    }

    if (!_agreedToTerms) {
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).authMustAgreeTerms,
      );
      return;
    }

    final notifier = ref.read(authControllerProvider.notifier);
    final success = await notifier.login(
      account: _accountController.text.trim(),
      password: _passwordController.text,
    );

    if (!mounted) {
      return;
    }

    final authState = ref.read(authControllerProvider).asData?.value;
    final errorMessage = authState?.errorMessage;
    if (success) {
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).authLoginSuccess,
      );
      if (!mounted) {
        return;
      }
      context.go(AppRoutePaths.home);
      return;
    }
    if (openPendingEnrollment(context, notifier)) return;

    await McFeedback.showError(
      context,
      message: (errorMessage != null && errorMessage.isNotEmpty)
          ? errorMessage
          : AppLocalizations.of(context).loginFailedCheckAccount,
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final authState = ref.watch(authControllerProvider).asData?.value;
    final externalProviderIds =
        ref.watch(externalOAuthProvidersProvider).asData?.value ??
        const <String>[];
    final enabledProviders = resolveEnabledOAuthProviders(externalProviderIds);
    final isSubmitting = authState?.isSubmitting ?? false;
    final isBusy = isSubmitting || _isSendingCode;

    return AuthScaffold(
      title: l10n.authLogin,
      footer: Center(
        child: McButton.ghost(
          size: McButtonSize.large,
          onPressed: isBusy ? null : () => context.go(AppRoutePaths.register),
          child: Text(l10n.authNoAccount),
        ),
      ),
      child: Form(
        key: _formKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const SchoolSwitchTile(),
            const SizedBox(height: McSpacing.md),
            McSegmentedControl<_LoginMode>(
              padding: const EdgeInsets.all(4),
              groupValue: _loginMode,
              onValueChanged: (value) {
                if (value != null && !isBusy) {
                  setState(() => _loginMode = value);
                }
              },
              children: {
                _LoginMode.password: Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Text(l10n.authPasswordLogin),
                ),
                _LoginMode.otp: Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Text(l10n.authCodeLogin),
                ),
              },
            ),
            const SizedBox(height: McSpacing.xl),
            McFormSection(
              labelWidth: 68,
              children: [
                McField.text(
                  controller: _accountController,
                  label: l10n.authAccount,
                  placeholder: _loginMode == _LoginMode.otp
                      ? l10n.authAccountHint
                      : l10n.authAccountPlaceholder,
                  keyboardType: TextInputType.emailAddress,
                  textInputAction: _loginMode == _LoginMode.otp
                      ? TextInputAction.done
                      : TextInputAction.next,
                  onFieldSubmitted: _loginMode == _LoginMode.otp
                      ? (_) {
                          if (!isBusy && _agreedToTerms) {
                            _submit();
                          }
                        }
                      : null,
                  validator: (value) {
                    final trimmed = value?.trim() ?? '';
                    if (trimmed.isEmpty) {
                      return l10n.validatorAccountRequired;
                    }
                    if (_loginMode == _LoginMode.otp &&
                        !_emailRegex.hasMatch(trimmed) &&
                        !_phoneRegex.hasMatch(trimmed)) {
                      return l10n.validatorEmailOrPhoneRequired;
                    }
                    return null;
                  },
                ),
                if (_loginMode == _LoginMode.password)
                  PasswordFormField(
                    controller: _passwordController,
                    label: l10n.authPassword,
                    placeholder: l10n.validatorPasswordRequired,
                    onFieldSubmitted: (_) => isBusy ? null : _submit(),
                    validator: (value) {
                      if (value == null || value.isEmpty) {
                        return l10n.validatorPasswordRequired;
                      }
                      return null;
                    },
                  ),
              ],
            ),
            if (_loginMode == _LoginMode.password)
              Align(
                alignment: AlignmentDirectional.centerEnd,
                child: McButton.ghost(
                  size: McButtonSize.large,
                  padding: const EdgeInsets.symmetric(horizontal: McSpacing.md),
                  onPressed: isBusy
                      ? null
                      : () => context.go(AppRoutePaths.forgotPassword),
                  child: Text(l10n.authForgotPasswordPrompt),
                ),
              )
            else
              const SizedBox(height: McSpacing.md),
            AuthAgreement(
              value: _agreedToTerms,
              onChanged: (value) => setState(() => _agreedToTerms = value),
            ),
            const SizedBox(height: McSpacing.sm),
            McButton.primary(
              onPressed: isBusy || !_agreedToTerms ? null : _submit,
              loading: isBusy,
              expand: true,
              child: Text(
                _loginMode == _LoginMode.otp
                    ? (_isSendingCode ? l10n.authSendingCode : l10n.authSendCode)
                    : (isSubmitting ? l10n.profileSubmitting : l10n.authLogin),
              ),
            ),
            if (enabledProviders.isNotEmpty) ...[
              const SizedBox(height: McSpacing.xl),
              McSectionHeader(title: Text(l10n.oauthOtherMethods)),
              Row(
                spacing: McSpacing.sm,
                children: [
                  for (final provider in enabledProviders)
                    _SocialButton(
                      icon: provider.icon,
                      label: provider.localizedLabel(l10n),
                      onPressed: isBusy
                          ? null
                          : () => _handleOAuthLogin(provider.id),
                    ),
                ],
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _SocialButton extends StatelessWidget {
  const _SocialButton({
    required this.icon,
    required this.label,
    this.onPressed,
  });
  final IconData icon;
  final String label;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    return Expanded(
      child: McCard.elevated(
        padding: const EdgeInsets.symmetric(
          horizontal: McSpacing.xs,
          vertical: McSpacing.md,
        ),
        onPressed: onPressed,
        child: Column(
          children: [
            Icon(icon, color: context.mc.primary),
            const SizedBox(height: McSpacing.xs),
            Text(
              label,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: McTextStyles.footnote(context),
            ),
          ],
        ),
      ),
    );
  }
}
