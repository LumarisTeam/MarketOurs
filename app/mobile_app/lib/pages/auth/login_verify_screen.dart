import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';

import '../../components/slider_captcha.dart';
import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../services/auth_service.dart' show CaptchaScene;
import '../../services/error_messages.dart';
import '../school/join_school_screen.dart';
import 'auth_scaffold.dart';

class LoginVerifyScreen extends ConsumerStatefulWidget {
  const LoginVerifyScreen({super.key, required this.account});

  final String account;

  @override
  ConsumerState<LoginVerifyScreen> createState() => _LoginVerifyScreenState();
}

class _LoginVerifyScreenState extends ConsumerState<LoginVerifyScreen> {
  final _formKey = GlobalKey<FormState>();
  final _codeController = TextEditingController();
  Timer? _countdownTimer;
  int _countdown = 60;
  bool _isCodeValid = false;
  bool _isResending = false;
  bool _isSubmittingLocal = false;
  McCodeStatus _codeStatus = McCodeStatus.idle;
  String? _statusCode;

  @override
  void initState() {
    super.initState();
    _codeController.addListener(_onCodeChanged);
    _startCountdown();
  }

  void _onCodeChanged() {
    final text = _codeController.text.trim();
    final valid = text.length == 6;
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
    setState(() => _countdown = 60);
    _countdownTimer = Timer.periodic(const Duration(seconds: 1), (timer) {
      if (_countdown <= 1) {
        timer.cancel();
        if (mounted) setState(() => _countdown = 0);
        return;
      }
      if (mounted) setState(() => _countdown -= 1);
    });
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
          account: widget.account,
          onVerify: (token) => Navigator.of(dialogContext).pop(token),
          onCancel: () => Navigator.of(dialogContext).pop(),
        ),
      ),
    );
  }

  Future<void> _resendCode() async {
    if (_countdown > 0 || _isResending) return;

    final captchaToken = await _showCaptcha();
    if (captchaToken == null || !mounted) return;

    setState(() => _isResending = true);
    try {
      await ref
          .read(authControllerProvider.notifier)
          .sendLoginCode(account: widget.account, captchaToken: captchaToken);
      if (!mounted) return;
      setState(() => _isResending = false);
      _startCountdown();
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).authSendCodeSuccess,
      );
    } catch (error) {
      if (!mounted) return;
      setState(() => _isResending = false);
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    }
  }

  Future<void> _submit([String? completedCode]) async {
    if (_isSubmittingLocal) return;
    if (!_formKey.currentState!.validate()) {
      return;
    }

    final code = (completedCode ?? _codeController.text).trim();
    if (code.length != 6) return;

    setState(() {
      _isSubmittingLocal = true;
      _codeStatus = McCodeStatus.verifying;
      _statusCode = code;
    });

    final success = await ref
        .read(authControllerProvider.notifier)
        .loginByCode(account: widget.account, code: code);

    if (!mounted) return;

    if (success) {
      setState(() {
        _isSubmittingLocal = false;
        _codeStatus = McCodeStatus.success;
        _statusCode = code;
      });
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).authLoginSuccess,
      );
      if (!mounted) return;
      context.go(AppRoutePaths.home);
      return;
    }
    if (openPendingEnrollment(
      context,
      ref.read(authControllerProvider.notifier),
    )) {
      return;
    }

    final errorMessage = ref
        .read(authControllerProvider)
        .asData
        ?.value
        .errorMessage;
    setState(() {
      _isSubmittingLocal = false;
      _codeStatus = McCodeStatus.error;
      _statusCode = code;
    });
    await McFeedback.showError(
      context,
      message: (errorMessage != null && errorMessage.isNotEmpty)
          ? errorMessage
          : AppLocalizations.of(context).loginFailedCheckCode,
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final authState = ref.watch(authControllerProvider).asData?.value;
    final isSubmitting = _isSubmittingLocal || (authState?.isSubmitting ?? false);

    return AuthScaffold(
      title: l10n.authLoginVerifyTitle,
      footer: Center(
        child: McButton.ghost(
          size: McButtonSize.large,
          onPressed: isSubmitting
              ? null
              : () {
                  if (context.canPop()) {
                    context.pop();
                  } else {
                    context.go(AppRoutePaths.login);
                  }
                },
          child: Text(l10n.goBack),
        ),
      ),
      child: Form(
        key: _formKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: McSpacing.md),
              child: Text(
                l10n.codeSentToAccount(widget.account),
                style: McTextStyles.footnote(context),
              ),
            ),
            const SizedBox(height: McSpacing.sm),
            McCard.elevated(
              padding: const EdgeInsets.fromLTRB(
                McSpacing.md,
                McSpacing.sm,
                McSpacing.md,
                McSpacing.xxs,
              ),
              child: McCodeField(
                controller: _codeController,
                autofocus: true,
                enabled: !isSubmitting,
                status: _codeStatus,
                statusCode: _statusCode,
                semanticLabel: l10n.authVerificationCode,
                onCompleted: (value) => _submit(value),
                onFieldSubmitted: (_) => isSubmitting ? null : _submit(),
                validator: (value) {
                  if (value == null || value.trim().isEmpty) {
                    return l10n.validatorCodeRequired;
                  }
                  if (value.trim().length != 6) {
                    return l10n.authCodePlaceholder;
                  }
                  return null;
                },
                footer: Center(
                  child: McButton.ghost(
                    size: McButtonSize.large,
                    padding: const EdgeInsets.symmetric(
                      horizontal: McSpacing.md,
                    ),
                    onPressed: isSubmitting || _isResending || _countdown > 0
                        ? null
                        : _resendCode,
                    child: Text(
                      _isResending
                          ? l10n.authSendingCode
                          : _countdown > 0
                          ? l10n.codeResendAfterSeconds(_countdown)
                          : l10n.authResendCode,
                    ),
                  ),
                ),
              ),
            ),
            const SizedBox(height: McSpacing.xl),
            McButton.primary(
              onPressed: isSubmitting || !_isCodeValid ? null : _submit,
              loading: isSubmitting,
              expand: true,
              child: Text(isSubmitting ? l10n.profileSubmitting : l10n.authLogin),
            ),
          ],
        ),
      ),
    );
  }
}
