import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../ui/app_responsive.dart';

class AuthScaffold extends StatelessWidget {
  const AuthScaffold({
    super.key,
    required this.title,
    required this.child,
    this.footer,
  });

  final String title;
  final Widget child;
  final Widget? footer;

  @override
  Widget build(BuildContext context) {
    return McPageScaffold.builder(
      bodyBuilder: (context, safePadding) => Stack(
        children: [
          Align(
            alignment: AppResponsive.isPhone(context)
                ? Alignment.topCenter
                : Alignment.center,
            child: SingleChildScrollView(
              keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
              padding: AppResponsive.pagePadding(context) + safePadding,
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 460),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    const SizedBox(height: McSpacing.md),
                    Text(
                      'MarketOurs',
                      style: McTextStyles.label(context)
                          .copyWith(color: context.mc.primary),
                    ),
                    const SizedBox(height: McSpacing.xs),
                    Text(title, style: McTextStyles.largeTitle(context)),
                    const SizedBox(height: McSpacing.xl),
                    child,
                    if (footer != null) ...[
                      const SizedBox(height: McSpacing.sm),
                      footer!,
                    ],
                  ],
                ),
              ),
            ),
          ),
          Positioned(
            top: 0,
            left: 0,
            right: 0,
            child: McStatusBarBlur(tintColor: context.mc.groupedBackground),
          ),
        ],
      ),
    );
  }
}
