import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../utils/dto_validation.dart';
import 'auth_scaffold.dart';
import 'password_form_field.dart';

class ResetPasswordScreen extends ConsumerStatefulWidget {
  const ResetPasswordScreen({super.key, this.initialToken, this.account});

  final String? initialToken;
  final String? account;

  @override
  ConsumerState<ResetPasswordScreen> createState() =>
      _ResetPasswordScreenState();
}

class _ResetPasswordScreenState extends ConsumerState<ResetPasswordScreen> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _tokenController;
  final _passwordController = TextEditingController();
  final _confirmPasswordController = TextEditingController();

  static final _passwordRegex = RegExp(
    r'^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{6,}$',
  );

  @override
  void initState() {
    super.initState();
    _tokenController = TextEditingController(text: widget.initialToken ?? '');
  }

  @override
  void dispose() {
    _tokenController.dispose();
    _passwordController.dispose();
    _confirmPasswordController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) {
      return;
    }

    try {
      await ref
          .read(authControllerProvider.notifier)
          .resetPassword(
            token: _tokenController.text.trim(),
            account: widget.account,
            newPassword: _passwordController.text,
          );

      if (!mounted) {
        return;
      }

      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).passwordResetSuccess,
      );
      if (!mounted) {
        return;
      }
      context.go(AppRoutePaths.login);
    } catch (_) {
      final errorMessage = ref
          .read(authControllerProvider)
          .asData
          ?.value
          .errorMessage;
      await McFeedback.showError(
        context,
        message: (errorMessage != null && errorMessage.isNotEmpty)
            ? errorMessage
            : AppLocalizations.of(context).authResetFailed,
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider).asData?.value;
    final isSubmitting = authState?.isSubmitting ?? false;

    return AuthScaffold(
      title: AppLocalizations.of(context).authResetPassword,
      footer: Center(
        child: McButton.ghost(
          size: McButtonSize.large,
          onPressed: isSubmitting
              ? null
              : () => context.go(AppRoutePaths.forgotPassword),
          child: Text(AppLocalizations.of(context).regenerateInstructions),
        ),
      ),
      child: Form(
        key: _formKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            McFormSection(
              footer: Text(
                AppLocalizations.of(context).authPasswordRequirement,
              ),
              children: [
                McField.text(
                  controller: _tokenController,
                  placeholder: AppLocalizations.of(context)
                      .validatorCodeRequiredToken,
                  textInputAction: TextInputAction.next,
                  validator: (value) {
                    if (value == null || value.trim().isEmpty) {
                      return AppLocalizations.of(context)
                          .validatorCodeRequiredToken;
                    }
                    return null;
                  },
                ),
                PasswordFormField(
                  controller: _passwordController,
                  placeholder:
                      AppLocalizations.of(context).passwordRequirementHint,
                  maxLength: DtoLimits.userPasswordMax,
                  textInputAction: TextInputAction.next,
                  validator: (value) {
                    if (value == null || value.isEmpty) {
                      return AppLocalizations.of(
                        context,
                      ).validatorPasswordRequired;
                    }
                    if (value.length < DtoLimits.userPasswordMin) {
                      return AppLocalizations.of(
                        context,
                      ).validatorPasswordMinLength;
                    }
                    if (value.length > DtoLimits.userPasswordMax) {
                      return AppLocalizations.of(
                        context,
                      ).passwordMaxLength(DtoLimits.userPasswordMax);
                    }
                    if (!_passwordRegex.hasMatch(value)) {
                      return AppLocalizations.of(
                        context,
                      ).authPasswordRequirement;
                    }
                    return null;
                  },
                ),
                PasswordFormField(
                  controller: _confirmPasswordController,
                  placeholder: AppLocalizations.of(context).authConfirmPassword,
                  maxLength: DtoLimits.userPasswordMax,
                  textInputAction: TextInputAction.done,
                  validator: (value) {
                    if (value != _passwordController.text) {
                      return AppLocalizations.of(context)
                          .validatorConfirmPasswordMismatch;
                    }
                    return null;
                  },
                ),
              ],
            ),
            const SizedBox(height: McSpacing.xl),
            McButton.primary(
              onPressed: isSubmitting ? null : _submit,
              loading: isSubmitting,
              expand: true,
              child: Text(
                isSubmitting
                    ? AppLocalizations.of(context).profileSubmitting
                    : AppLocalizations.of(context).authResetPassword,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
