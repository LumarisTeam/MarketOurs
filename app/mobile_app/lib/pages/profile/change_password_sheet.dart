import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:mobile_app/l10n/app_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../providers/auth_provider.dart';
import '../../utils/dto_validation.dart';
import '../auth/password_form_field.dart';

class ChangePasswordSheet extends ConsumerStatefulWidget {
  const ChangePasswordSheet({super.key});

  @override
  ConsumerState<ChangePasswordSheet> createState() =>
      _ChangePasswordSheetState();
}

class _ChangePasswordSheetState extends ConsumerState<ChangePasswordSheet> {
  final _formKey = GlobalKey<FormState>();
  final _oldPasswordController = TextEditingController();
  final _newPasswordController = TextEditingController();
  final _confirmPasswordController = TextEditingController();

  @override
  void dispose() {
    _oldPasswordController.dispose();
    _newPasswordController.dispose();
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
          .changePassword(
            oldPassword: _oldPasswordController.text,
            newPassword: _newPasswordController.text,
          );
      if (!mounted) {
        return;
      }
      await McFeedback.showSuccess(
        context,
        message: AppLocalizations.of(context).passwordChanged,
      );
      if (!mounted) {
        return;
      }
      Navigator.of(context).pop();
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
            : AppLocalizations.of(context).authChangePasswordFailed,
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final authState = ref.watch(authControllerProvider).asData?.value;
    final isSubmitting = authState?.isSubmitting ?? false;

    return Padding(
      padding: EdgeInsets.only(
        left: 20,
        right: 20,
        top: 20,
        bottom: MediaQuery.of(context).viewInsets.bottom + 20,
      ),
      child: Form(
        key: _formKey,
        child: ListView(
          shrinkWrap: true,
          children: [
            Text(
              l10n.profileChangePasswordTitle,
              style: context.mc.textSection,
            ),
            const SizedBox(height: 20),
            McFormSection(
              children: [
                PasswordFormField(
                  controller: _oldPasswordController,
                  placeholder: l10n.currentPasswordPlaceholder,
                  textInputAction: TextInputAction.next,
                  validator: (value) {
                    if (value == null || value.isEmpty) {
                      return l10n.enterCurrentPassword;
                    }
                    return null;
                  },
                ),
                PasswordFormField(
                  controller: _newPasswordController,
                  placeholder: l10n.newPasswordPlaceholder,
                  maxLength: DtoLimits.userPasswordMax,
                  textInputAction: TextInputAction.next,
                  validator: (value) {
                    return passwordLengthValidator(
                      value,
                      emptyMessage: l10n.enterNewPassword,
                      minMessage: l10n.passwordMinLength(
                        DtoLimits.userPasswordMin,
                      ),
                      maxMessage: l10n.passwordMaxLength(
                        DtoLimits.userPasswordMax,
                      ),
                    );
                  },
                ),
                PasswordFormField(
                  controller: _confirmPasswordController,
                  placeholder: l10n.confirmPasswordPlaceholder,
                  textInputAction: TextInputAction.done,
                  validator: (value) {
                    if (value != _newPasswordController.text) {
                      return l10n.passwordsMismatch;
                    }
                    return null;
                  },
                ),
              ],
            ),
            const SizedBox(height: 24),
            McButton.primary(
              onPressed: isSubmitting ? null : _submit,
              child: Text(isSubmitting ? l10n.profileSubmitting : l10n.save),
            ),
          ],
        ),
      ),
    );
  }
}
