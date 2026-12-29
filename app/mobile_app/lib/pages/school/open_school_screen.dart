import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../components/app_skeletons.dart';
import '../../components/app_update_dialog.dart';
import '../../router/app_router.dart';
import '../../school/school_models.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../school/school_strings.dart';
import '../../services/app_update_service.dart';
import '../../services/error_messages.dart';

final _targetSchoolProvider = FutureProvider.autoDispose
    .family<SchoolInfo, String>(
      (ref, slug) => ref.watch(schoolServiceProvider).info(slug),
    );

/// 他校链接的落地页：说明目标学校，由用户决定是否切换。取消时留在原学校。
class OpenSchoolScreen extends ConsumerWidget {
  const OpenSchoolScreen({
    super.key,
    required this.slug,
    required this.location,
    this.isSupported = true,
  });

  final String slug;
  final String location;
  final bool isSupported;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = SchoolStrings.of(context);
    final target = isSupported ? ref.watch(_targetSchoolProvider(slug)) : null;
    final current =
        ref.watch(currentSchoolProvider).asData?.value.name ??
        SchoolScope.instance.slug;

    return McPageScaffold(
      title: strings.choose,
      navigationBarStyle: McNavigationBarStyle.compact,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: McSpacing.md,
        children: [
          const SizedBox(height: McSpacing.xl),
          if (!isSupported) ...[
            Text(strings.unsupported, textAlign: TextAlign.center),
            McButton.primary(
              expand: true,
              onPressed: () => _checkUpdate(context),
              child: Text(strings.checkUpdate),
            ),
          ] else
            AppSkeletonGate(
              isLoading: target == null || (target.isLoading && !target.hasValue),
              skeletonBuilder: (_) => const OpenSchoolSkeleton(),
              childBuilder: (context) => switch (target) {
                AsyncData(:final value) => Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  spacing: McSpacing.md,
                  children: [
                    Text(
                      strings.openTitle(value.name),
                      textAlign: TextAlign.center,
                      style: McTextStyles.sectionTitle(context),
                    ),
                    Text(
                      strings.openHint(current),
                      textAlign: TextAlign.center,
                      style: context.mc.textMuted,
                    ),
                    McButton.primary(
                      expand: true,
                      onPressed: () => SchoolScope.instance.switchTo(
                        slug,
                        location: location,
                      ),
                      child: Text(strings.open),
                    ),
                  ],
                ),
                AsyncError(:final error) => Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  spacing: McSpacing.md,
                  children: [
                    Text(
                      extractErrorFromException(error),
                      textAlign: TextAlign.center,
                    ),
                    McButton.secondary(
                      expand: true,
                      onPressed: () =>
                          ref.invalidate(_targetSchoolProvider(slug)),
                      child: Text(strings.retry),
                    ),
                  ],
                ),
                _ => const SizedBox.shrink(),
              },
            ),
          McButton.ghost(
            expand: true,
            onPressed: () => context.go(AppRoutePaths.home),
            child: Text(strings.stay),
          ),
        ],
      ),
    );
  }

  Future<void> _checkUpdate(BuildContext context) async {
    final result = await AppUpdateService.instance.checkForUpdate();
    if (!context.mounted) return;
    final release = result.latestRelease;
    if (result.hasUpdate && release != null) {
      await showAppUpdateDialog(context, release: release);
    } else {
      await McFeedback.showInfo(
        context,
        message: SchoolStrings.of(context).upToDate,
      );
    }
  }
}
