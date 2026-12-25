import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/gestures.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../l10n/app_localizations.dart';
import '../../router/app_router.dart';

/// Checkbox row that accepts the terms and the privacy policy.
class AuthAgreement extends StatelessWidget {
  const AuthAgreement({
    super.key,
    required this.value,
    required this.onChanged,
  });

  final bool value;
  final ValueChanged<bool> onChanged;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final linkStyle = TextStyle(
      color: context.mc.primary,
      fontWeight: FontWeight.w600,
    );
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        McCheckbox(
          value: value,
          onChanged: onChanged,
          semanticLabel:
              '${l10n.authAgreeToTermsPrefix} ${l10n.termsOfService} '
              '${l10n.authAnd} ${l10n.privacyPolicy}',
        ),
        Expanded(
          child: GestureDetector(
            behavior: HitTestBehavior.opaque,
            excludeFromSemantics: true,
            onTap: () => onChanged(!value),
            child: Padding(
              // Centers the first line on the 44pt checkbox.
              padding: const EdgeInsets.symmetric(vertical: 13),
              child: Text.rich(
                TextSpan(
                  children: [
                    TextSpan(text: '${l10n.authAgreeToTermsPrefix} '),
                    TextSpan(
                      text: l10n.termsOfService,
                      style: linkStyle,
                      recognizer: TapGestureRecognizer()
                        ..onTap = () => context.push(AppRoutePaths.terms),
                    ),
                    TextSpan(text: ' ${l10n.authAnd} '),
                    TextSpan(
                      text: l10n.privacyPolicy,
                      style: linkStyle,
                      recognizer: TapGestureRecognizer()
                        ..onTap = () => context.push(AppRoutePaths.privacy),
                    ),
                  ],
                ),
                style: McTextStyles.footnote(context),
              ),
            ),
          ),
        ),
      ],
    );
  }
}
