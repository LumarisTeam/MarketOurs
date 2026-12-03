import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../ui/app_responsive.dart';

class AuthScaffold extends StatelessWidget {
  const AuthScaffold({
    super.key,
    required this.title,
    required this.child,
    this.footer,
    this.useCard = true,
  });

  final String title;
  final Widget child;
  final Widget? footer;
  final bool useCard;

  @override
  Widget build(BuildContext context) {
    return CupertinoPageScaffold(
      backgroundColor: context.mc.background,
      child: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
            padding: AppResponsive.pagePadding(context, narrow: 20, wide: 28),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 460),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Container(
                    padding: useCard
                        ? const EdgeInsets.all(28)
                        : const EdgeInsets.only(top: 24, bottom: 32),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        if (!useCard) ...[
                          Text(
                            'MarketOurs',
                            style: context.mc.textLabel.copyWith(
                              color: context.mc.primary,
                              fontWeight: FontWeight.w700,
                              letterSpacing: 0.5,
                            ),
                          ),
                          const SizedBox(height: 12),
                        ],
                        Text(title, style: context.mc.textHero),
                      ],
                    ),
                  ),
                  if (useCard)
                    McCard.glass(
                      padding: const EdgeInsets.all(24),
                      child: child,
                    )
                  else
                    child,
                  if (footer != null) ...[const SizedBox(height: 14), footer!],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
