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
import 'auth_scaffold.dart';

class RegisterVerifyScreen extends ConsumerStatefulWidget {
  const RegisterVerifyScreen({
    super.key,
    required this.registrationToken,
    this.account,
  });

  final String registrationToken;
  final String? account;

  @override
  ConsumerState<RegisterVerifyScreen> createState() =>
      _RegisterVerifyScreenState();
}

class _RegisterVerifyScreenState extends ConsumerState<RegisterVerifyScreen> {
  final _formKey = GlobalKey<FormState>();
  final _codeController = TextEditingController();
  Timer? _countdownTimer;
  int _countdown = 60;
  bool _isCodeValid = false;

  @override
  void initState() {
    super.initState();
    _codeController.addListener(_onCodeChanged);
    _startCountdown();
  }

  void _onCodeChanged() {
    final valid = _codeController.text.trim().length >= 4;
    if (valid != _isCodeValid && mounted) {
      setState(() => _isCodeValid = valid);
    }
  }

  @override
  void dispose() {
    _countdownTimer?.cancel();
    _codeController.dispose();
    super.dispose();
  }

  void _startCountdown() {
    _countdownTimer?.cancel();
    _countdownTimer = Timer.periodic(const Duration(seconds: 1), (timer) {
      if (_countdown <= 1) {
        timer.cancel();
        if (mounted) setState(() => _countdown = 0);
        return;
      }
      if (mounted) setState(() => _countdown -= 1);
    });
  }

  Future<void> _resendCode() async {
    if (_countdown > 0) return;

    final captchaToken = await _showCaptcha();
    if (captchaToken == null) return;

    try {
      await ref
          .read(authControllerProvider.notifier)
          .sendRegistrationCode(
            widget.registrationToken,
            captchaToken: captchaToken,
          );
      if (mounted) {
        setState(() => _countdown = 60);
        _startCountdown();
      }
    } catch (_) {
      if (!mounted) return;
      final errorMessage = ref
          .read(authControllerProvider)
          .asData
          ?.value
          .errorMessage;
      await McFeedback.showError(
        context,
        message: (errorMessage != null && errorMessage.isNotEmpty)
            ? errorMessage
            : AppLocalizations.of(context).authSendCodeFailed,
      );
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
          scene: CaptchaScene.register,
          account: widget.account ?? '',
          onVerify: (token) => Navigator.of(dialogContext).pop(token),
          onCancel: () => Navigator.of(dialogContext).pop(),
        ),
      ),
    );
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) {
      return;
    }

    try {
      await ref
          .read(authControllerProvider.notifier)
          .verifyRegistration(
            registrationToken: widget.registrationToken,
            code: _codeController.text.trim(),
          );

      if (!mounted) return;

      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).registerComplete,
      );
      if (!mounted) return;
      context.go(AppRoutePaths.login);
    } catch (_) {
      if (!mounted) return;
      final errorMessage = ref
          .read(authControllerProvider)
          .asData
          ?.value
          .errorMessage;
      await McFeedback.showError(
        context,
        message: (errorMessage != null && errorMessage.isNotEmpty)
            ? errorMessage
            : AppLocalizations.of(context).authVerifyFailed,
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider).asData?.value;
    final isSubmitting = authState?.isSubmitting ?? false;

    return AuthScaffold(
      title: AppLocalizations.of(context).authRegisterVerifyTitle,
      footer: Center(
        child: CupertinoButton(
          onPressed: isSubmitting
              ? null
              : () => context.go(AppRoutePaths.register),
          child: Text(
            AppLocalizations.of(context).goBack,
            style: const TextStyle(fontWeight: FontWeight.w700),
          ),
        ),
      ),
      child: Form(
        key: _formKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            // Account confirmation
            if (widget.account != null && widget.account!.isNotEmpty) ...[
              Center(
                child: Text(
                  AppLocalizations.of(context)
                      .codeSentToAccount(widget.account!),
                  style: context.mc.textLabel,
                  textAlign: TextAlign.center,
                ),
              ),
              const SizedBox(height: 20),
            ],

            // Code input
            McField.text(
              controller: _codeController,
              placeholder: '------',
              keyboardType: TextInputType.number,
              prefix: Icon(
                CupertinoIcons.shield_fill,
                color: context.mc.secondaryLabel,
                size: 18,
              ),
              validator: (value) {
                if (value == null || value.trim().isEmpty) {
                  return AppLocalizations.of(context).validatorCodeRequired;
                }
                if (value.trim().length < 4) {
                  return AppLocalizations.of(context).codeMinLength;
                }
                return null;
              },
            ),
            const SizedBox(height: 20),

            // Resend button
            Center(
              child: CupertinoButton(
                onPressed: isSubmitting || _countdown > 0 ? null : _resendCode,
                padding: EdgeInsets.zero,
                child: Text(
                  _countdown > 0
                      ? AppLocalizations.of(context)
                            .codeResendAfterSeconds(_countdown)
                      : AppLocalizations.of(context).authResendCode,
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                    color: _countdown > 0
                        ? context.mc.secondaryLabel
                        : context.mc.primary,
                  ),
                ),
              ),
            ),
            const SizedBox(height: 24),

            McButton.primary(
              onPressed: isSubmitting || !_isCodeValid ? null : _submit,
              child: Text(
                isSubmitting
                    ? AppLocalizations.of(context).profileSaving
                    : AppLocalizations.of(context).submit,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
