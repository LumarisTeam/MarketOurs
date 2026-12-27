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
import '../school/join_school_screen.dart';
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
  late String _flowId = widget.registrationToken;
  Timer? _countdownTimer;
  int _countdown = 60;
  bool _isCodeValid = false;
  bool _isResending = false;

  @override
  void initState() {
    super.initState();
    _codeController.addListener(_onCodeChanged);
    _startCountdown();
  }

  void _onCodeChanged() {
    final valid = _codeController.text.trim().length == 6;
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
    if (_countdown > 0 || _isResending) return;

    final captchaToken = await _showCaptcha();
    if (captchaToken == null || !mounted) return;

    setState(() => _isResending = true);
    try {
      _flowId = await ref
          .read(authControllerProvider.notifier)
          .resendRegistrationCode(captchaToken);
      if (mounted) {
        setState(() {
          _isResending = false;
          _countdown = 60;
        });
        _startCountdown();
      }
    } catch (_) {
      if (!mounted) return;
      setState(() => _isResending = false);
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
      final notifier = ref.read(authControllerProvider.notifier);
      final success = await notifier.verifyRegistration(
        flowId: _flowId,
        account: widget.account ?? '',
        code: _codeController.text.trim(),
      );

      if (!mounted) return;
      if (!success) {
        if (openPendingEnrollment(context, notifier)) return;
        throw StateError('Registration was not completed');
      }

      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).registerComplete,
      );
      if (!mounted) return;
      context.go(AppRoutePaths.home);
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
        child: McButton.ghost(
          size: McButtonSize.large,
          onPressed: isSubmitting
              ? null
              : () => context.go(AppRoutePaths.register),
          child: Text(AppLocalizations.of(context).goBack),
        ),
      ),
      child: Form(
        key: _formKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            // Account confirmation
            if (widget.account != null && widget.account!.isNotEmpty) ...[
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: McSpacing.md),
                child: Text(
                  AppLocalizations.of(context)
                      .codeSentToAccount(widget.account!),
                  style: McTextStyles.footnote(context),
                ),
              ),
              const SizedBox(height: McSpacing.sm),
            ],

            // Code input
            McCard.elevated(
              // The button below the cells brings its own space.
              padding: const EdgeInsets.fromLTRB(
                McSpacing.md,
                McSpacing.sm,
                McSpacing.md,
                McSpacing.xxs,
              ),
              child: McCodeField(
                controller: _codeController,
                enabled: !isSubmitting,
                semanticLabel: AppLocalizations.of(context).authVerificationCode,
                validator: (value) {
                  if (value == null || value.trim().isEmpty) {
                    return AppLocalizations.of(context).validatorCodeRequired;
                  }
                  if (value.trim().length != 6) {
                    return AppLocalizations.of(context).authCodePlaceholder;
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
                          ? AppLocalizations.of(context).authSendingCode
                          : _countdown > 0
                          ? AppLocalizations.of(context)
                                .codeResendAfterSeconds(_countdown)
                          : AppLocalizations.of(context).authResendCode,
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
              child: Text(
                isSubmitting
                    ? AppLocalizations.of(context).profileSubmitting
                    : AppLocalizations.of(context).submit,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
