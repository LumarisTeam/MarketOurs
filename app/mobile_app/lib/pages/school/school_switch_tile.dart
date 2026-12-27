import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../router/app_router.dart';
import '../../school/school_scope.dart';
import '../../school/school_service.dart';
import '../../school/school_strings.dart';

/// 显示当前学校，点按可切换。
class SchoolSwitchTile extends ConsumerWidget {
  const SchoolSwitchTile({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final school = ref.watch(currentSchoolProvider).asData?.value;
    return McCard.elevated(
      onPressed: () => context.push(AppRoutePaths.schools),
      padding: const EdgeInsets.symmetric(
        horizontal: McSpacing.md,
        vertical: McSpacing.sm,
      ),
      child: Row(
        children: [
          Icon(
            CupertinoIcons.building_2_fill,
            size: 18,
            color: context.mc.primary,
          ),
          const SizedBox(width: McSpacing.sm),
          Expanded(
            child: Text(
              school?.name ?? SchoolScope.instance.slug,
              key: const ValueKey('current-school-name'),
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
            ),
          ),
          Text(
            SchoolStrings.of(context).choose,
            style: McTextStyles.footnote(context),
          ),
          Icon(
            CupertinoIcons.chevron_right,
            size: 14,
            color: context.mc.secondaryLabel,
          ),
        ],
      ),
    );
  }
}
