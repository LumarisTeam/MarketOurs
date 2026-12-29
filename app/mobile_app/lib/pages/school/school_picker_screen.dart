import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../components/app_skeletons.dart';
import '../../router/app_router.dart';
import '../../school/school_models.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../school/school_strings.dart';
import '../../services/auth_storage.dart';
import '../../services/error_messages.dart';

final _signedInSchoolsProvider = FutureProvider.autoDispose
    .family<bool, String>(
      (ref, slug) async =>
          (await SecureAuthStorage(
            slug: slug,
          ).readRefreshToken())?.isNotEmpty ??
          false,
    );

class SchoolPickerScreen extends ConsumerWidget {
  const SchoolPickerScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = SchoolStrings.of(context);
    final directory = ref.watch(schoolDirectoryProvider);
    final canScan =
        !kIsWeb &&
        (defaultTargetPlatform == TargetPlatform.android ||
            defaultTargetPlatform == TargetPlatform.iOS);

    return McPageScaffold(
      title: strings.choose,
      navigationBarStyle: McNavigationBarStyle.compact,
      onRefresh: () => ref.refresh(schoolDirectoryProvider.future),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: McSpacing.md,
        children: [
          Text(strings.chooseHint, style: McTextStyles.footnote(context)),
          AppSkeletonGate(
            isLoading: directory.isLoading && !directory.hasValue,
            skeletonBuilder: (_) => const SectionListSkeleton(
              itemCount: 3,
              hasLeading: false,
              lines: 2,
            ),
            childBuilder: (_) => switch (directory) {
              AsyncData(:final value) when value.isEmpty => McEmpty.placeholder(
                icon: CupertinoIcons.building_2_fill,
                title: strings.none,
                card: false,
              ),
              AsyncData(:final value) => McSection(
                children: [for (final school in value) _SchoolRow(school)],
              ),
              AsyncError(:final error) => McEmpty.retry(
                title: extractErrorFromException(error),
                onRetry: () async {
                  ref.invalidate(schoolDirectoryProvider);
                  await ref.read(schoolDirectoryProvider.future);
                },
                retryLabel: strings.retry,
                card: false,
              ),
              _ => const SizedBox.shrink(),
            },
          ),
          McSection(
            children: [
              if (canScan)
                McListTile(
                  leading: Icon(
                    CupertinoIcons.qrcode_viewfinder,
                    color: context.mc.primary,
                  ),
                  title: Text(strings.scan),
                  subtitle: Text(strings.scanHint),
                  showChevron: true,
                  onTap: () => context.push(AppRoutePaths.scan),
                ),
              McListTile(
                leading: Icon(
                  CupertinoIcons.person_crop_circle,
                  color: context.mc.primary,
                ),
                title: Text(strings.account),
                subtitle: Text(strings.accountHint),
                showChevron: true,
                onTap: () => context.push(AppRoutePaths.account),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _SchoolRow extends ConsumerWidget {
  const _SchoolRow(this.school);

  final SchoolInfo school;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = SchoolStrings.of(context);
    final isCurrent = school.slug == SchoolScope.instance.slug;
    final signedIn =
        ref.watch(_signedInSchoolsProvider(school.slug)).asData?.value ?? false;
    return McListTile(
      key: ValueKey('school-${school.slug}'),
      title: Text(school.name),
      subtitle: Text(
        [
          if (school.region?.isNotEmpty ?? false) school.region!,
          if (isCurrent) strings.current,
          if (signedIn) strings.signedIn,
        ].join(' · '),
      ),
      selected: isCurrent,
      showChevron: !isCurrent,
      onTap: () => isCurrent
          ? context.pop()
          : SchoolScope.instance.switchTo(school.slug),
    );
  }
}
