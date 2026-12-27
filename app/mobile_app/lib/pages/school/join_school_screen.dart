import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../school/school_strings.dart';
import '../../services/error_messages.dart';
import '../auth/auth_scaffold.dart';

/// 登录结果需要确认入校或属于其他学校时，转到说明页。返回是否已处理。
bool openPendingEnrollment(BuildContext context, AuthController controller) {
  if (controller.pendingEnrollment == null) return false;
  context.go(AppRoutePaths.join);
  return true;
}

class JoinSchoolScreen extends ConsumerStatefulWidget {
  const JoinSchoolScreen({super.key});

  @override
  ConsumerState<JoinSchoolScreen> createState() => _JoinSchoolScreenState();
}

class _JoinSchoolScreenState extends ConsumerState<JoinSchoolScreen> {
  final _inviteController = TextEditingController();
  bool _submitting = false;

  @override
  void dispose() {
    _inviteController.dispose();
    super.dispose();
  }

  Future<void> _join() async {
    setState(() => _submitting = true);
    final code = _inviteController.text.trim();
    final notifier = ref.read(authControllerProvider.notifier);
    final success = await notifier.confirmMembership(
      inviteCode: code.isEmpty ? null : code,
    );
    if (!mounted) return;
    setState(() => _submitting = false);
    if (success) {
      context.go(AppRoutePaths.home);
      return;
    }
    await McFeedback.showError(
      context,
      message:
          ref.read(authControllerProvider).asData?.value.errorMessage ??
          errorMessageFromCode(null),
    );
  }

  @override
  Widget build(BuildContext context) {
    final strings = SchoolStrings.of(context);
    final pending = ref.read(authControllerProvider.notifier).pendingEnrollment;
    final name =
        ref.watch(currentSchoolProvider).asData?.value.name ??
        SchoolScope.instance.slug;
    final policy = pending?.joinPolicy;
    final bound = pending?.currentSlug;
    final back = McButton.ghost(
      expand: true,
      onPressed: _submitting ? null : () => context.go(AppRoutePaths.login),
      child: Text(strings.cancel),
    );

    if (bound != null) {
      final boundName = pending?.currentName ?? bound;
      return AuthScaffold(
        title: strings.boundTitle,
        footer: back,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: McSpacing.md,
          children: [
            Text(strings.boundHint(boundName)),
            McButton.primary(
              expand: true,
              onPressed: () => SchoolScope.instance.switchTo(bound),
              child: Text(strings.goTo(boundName)),
            ),
            McButton.secondary(
              expand: true,
              onPressed: () => context.push(AppRoutePaths.account),
              child: Text(strings.applyTransfer),
            ),
          ],
        ),
      );
    }

    return AuthScaffold(
      title: strings.joinTitle(name),
      footer: back,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: McSpacing.md,
        children: [
          Text(strings.joinPolicy(policy)),
          // 内测学校无论准入方式都凭邀请加入，因此始终可以填写。
          if (policy != 'Closed')
            McFormSection(
              children: [
                McField.text(
                  controller: _inviteController,
                  label: strings.inviteCode,
                ),
              ],
            ),
          Text(strings.oneSchool, style: McTextStyles.footnote(context)),
          McButton.primary(
            expand: true,
            loading: _submitting,
            onPressed:
                _submitting || pending?.ticket == null || policy == 'Closed'
                ? null
                : _join,
            child: Text(strings.join),
          ),
        ],
      ),
    );
  }
}
