import 'dart:async';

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
  final _formKey = GlobalKey<FormState>();
  final _accountController = TextEditingController();
  final _passwordController = TextEditingController();
  final _otpController = TextEditingController();
  _LoginMode _loginMode = _LoginMode.password;
  Timer? _countdownTimer;
  int _countdown = 0;
  bool _isSendingCode = false;
  bool _agreedToTerms = false;

  @override
  void dispose() {
    _countdownTimer?.cancel();
    _accountController.dispose();
    _passwordController.dispose();
    _otpController.dispose();
    super.dispose();
  }

  Future<void> _sendCode() async {
    final account = _accountController.text.trim();
    if (account.isEmpty) {
      await McFeedback.showError(
        context,
        message: AppLocalizations.of(context).validatorAccountRequired,
      );
      return;
    }

    final captchaToken = await _showCaptcha();
    if (captchaToken == null || !mounted) return;

    setState(() => _isSendingCode = true);
    try {
      await ref
          .read(authControllerProvider.notifier)
          .sendLoginCode(account: account, captchaToken: captchaToken);
      if (!mounted) return;
      _startCountdown();
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).authSendCodeSuccess,
      );
    } catch (error) {
      if (!mounted) return;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    } finally {
      if (mounted) {
        setState(() => _isSendingCode = false);
      }
    }
  }

  Future<String?> _showCaptcha() {
    final l10n = AppLocalizations.of(context);
    return showMcDialog<String>(
      context: context,
      barrierDismissible: false,
      title: l10n.captchaComplete,
      message: l10n.captchaDragSlider,
      content: Builder(
        builder: (dialogContext) => SliderCaptcha(
          scene: CaptchaScene.login,
          account: _accountController.text,
          onVerify: (token) => Navigator.of(dialogContext).pop(token),
          onCancel: () => Navigator.of(dialogContext).pop(),
        ),
      ),
    );
  }

  void _startCountdown() {
    _countdownTimer?.cancel();
    setState(() => _countdown = 60);
    _countdownTimer = Timer.periodic(const Duration(seconds: 1), (timer) {
      if (_countdown <= 1) {
        timer.cancel();
        if (mounted) {
          setState(() => _countdown = 0);
        }
        return;
      }

      if (mounted) {
        setState(() => _countdown -= 1);
      }
    });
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
    final success = _loginMode == _LoginMode.password
        ? await notifier.login(
            account: _accountController.text.trim(),
            password: _passwordController.text,
          )
        : await notifier.loginByCode(
            account: _accountController.text.trim(),
            code: _otpController.text.trim(),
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

    final fallbackMessage = _loginMode == _LoginMode.password
        ? AppLocalizations.of(context).loginFailedCheckAccount
        : AppLocalizations.of(context).loginFailedCheckCode;
    await McFeedback.showError(
      context,
      message: (errorMessage != null && errorMessage.isNotEmpty)
          ? errorMessage
          : fallbackMessage,
    );
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider).asData?.value;
    final isSubmitting = authState?.isSubmitting ?? false;

    return AuthScaffold(
      title: AppLocalizations.of(context).authLogin,
      footer: Center(
        child: McButton.ghost(
          size: McButtonSize.large,
          onPressed: isSubmitting
              ? null
              : () => context.go(AppRoutePaths.register),
          child: Text(AppLocalizations.of(context).authNoAccount),
        ),
      ),
      child: Form(
        key: _formKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            McSegmentedControl<_LoginMode>(
              padding: const EdgeInsets.all(4),
              groupValue: _loginMode,
              onValueChanged: (value) {
                if (value != null) setState(() => _loginMode = value);
              },
              children: {
                _LoginMode.password: Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Text(AppLocalizations.of(context).authPasswordLogin),
                ),
                _LoginMode.otp: Padding(
                  padding: const EdgeInsets.symmetric(vertical: 10),
                  child: Text(AppLocalizations.of(context).authCodeLogin),
                ),
              },
            ),
            const SizedBox(height: McSpacing.xl),
            McFormSection(
              labelWidth: 68,
              children: [
                McField.text(
                  controller: _accountController,
                  label: AppLocalizations.of(context).authAccount,
                  placeholder:
                      AppLocalizations.of(context).authAccountPlaceholder,
                  textInputAction: TextInputAction.next,
                  validator: (value) {
                    if (value == null || value.trim().isEmpty) {
                      return AppLocalizations.of(
                        context,
                      ).validatorAccountRequired;
                    }
                    return null;
                  },
                ),
                if (_loginMode == _LoginMode.password)
                  PasswordFormField(
                    controller: _passwordController,
                    label: AppLocalizations.of(context).authPassword,
                    placeholder: AppLocalizations.of(
                      context,
                    ).validatorPasswordRequired,
                    onFieldSubmitted: (_) => isSubmitting ? null : _submit(),
                    validator: (value) {
                      if (value == null || value.isEmpty) {
                        return AppLocalizations.of(
                          context,
                        ).validatorPasswordRequired;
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
                  onPressed: isSubmitting
                      ? null
                      : () => context.go(AppRoutePaths.forgotPassword),
                  child: Text(
                    AppLocalizations.of(context).authForgotPasswordPrompt,
                  ),
                ),
              )
            else ...[
              const SizedBox(height: McSpacing.xl),
              McSectionHeader(
                title: Text(AppLocalizations.of(context).authVerificationCode),
              ),
              McCard.elevated(
                // The button below the cells brings its own space.
                padding: const EdgeInsets.fromLTRB(
                  McSpacing.md,
                  McSpacing.sm,
                  McSpacing.md,
                  McSpacing.xxs,
                ),
                child: McCodeField(
                  controller: _otpController,
                  enabled: !isSubmitting,
                  semanticLabel: AppLocalizations.of(context)
                      .authVerificationCode,
                  onFieldSubmitted: (_) => isSubmitting ? null : _submit(),
                  footer: Center(
                    child: McButton.ghost(
                      size: McButtonSize.large,
                      padding: const EdgeInsets.symmetric(
                        horizontal: McSpacing.md,
                      ),
                      onPressed: isSubmitting || _isSendingCode || _countdown > 0
                          ? null
                          : _sendCode,
                      child: Text(
                        _isSendingCode
                            ? AppLocalizations.of(context).profileSaving
                            : _countdown > 0
                            ? '${_countdown}s'
                            : AppLocalizations.of(context).authSendCode,
                      ),
                    ),
                  ),
                  validator: (value) {
                    if (value == null || value.trim().isEmpty) {
                      return AppLocalizations.of(context).validatorCodeRequired;
                    }
                    return null;
                  },
                ),
              ),
              const SizedBox(height: McSpacing.sm),
            ],
            AuthAgreement(
              value: _agreedToTerms,
              onChanged: (value) => setState(() => _agreedToTerms = value),
            ),
            const SizedBox(height: McSpacing.sm),
            McButton.primary(
              onPressed: isSubmitting || !_agreedToTerms ? null : _submit,
              loading: isSubmitting,
              expand: true,
              child: Text(AppLocalizations.of(context).authLogin),
            ),
            const SizedBox(height: McSpacing.xl),
            McSectionHeader(
              title: Text(AppLocalizations.of(context).oauthOtherMethods),
            ),
            Row(
              spacing: McSpacing.sm,
              children: [
                _SocialButton(
                  icon: CupertinoIcons.person_circle,
                  label: 'Ours',
                  onPressed: () => _handleOAuthLogin('Ours'),
                ),
                _SocialButton(
                  icon: CupertinoIcons.globe,
                  label: 'Google',
                  onPressed: () => _handleOAuthLogin('Google'),
                ),
                _SocialButton(
                  icon: CupertinoIcons.cloud,
                  label: 'GitHub',
                  onPressed: () => _handleOAuthLogin('Github'),
                ),
              ],
            ),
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
