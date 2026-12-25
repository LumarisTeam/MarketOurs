import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../l10n/app_localizations.dart';

class AuthLoadingScreen extends StatelessWidget {
  const AuthLoadingScreen({super.key});

  @override
  Widget build(BuildContext context) {
    return McPageScaffold.builder(
      bodyBuilder: (context, safePadding) => Padding(
        padding: safePadding,
        child: Center(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              ClipRRect(
                borderRadius: BorderRadius.circular(McRadii.tile),
                child: Image.asset(
                  'assets/app_icon.png',
                  width: 80,
                  height: 80,
                ),
              ),
              const SizedBox(height: McSpacing.md),
              Text(
                AppLocalizations.of(context).appSlogan,
                style: McTextStyles.subhead(context)
                    .copyWith(color: context.mc.secondaryLabel),
              ),
              const SizedBox(height: McSpacing.xl),
              const CupertinoActivityIndicator(radius: 14),
            ],
          ),
        ),
      ),
    );
  }
}
