import 'package:cupertino_ui/cupertino_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:luamris_ui/luamris_ui.dart';

import '../../l10n/app_localizations.dart';
import '../../providers/auth_provider.dart';
import '../../router/app_router.dart';
import '../../school/school_models.dart';
import '../../school/school_service.dart';
import '../../services/error_messages.dart';
import '../../ui/app_responsive.dart';
import '../../utils/oauth_providers.dart';

final _overviewProvider = FutureProvider.autoDispose<AccountOverview>(
  (ref) => ref.watch(schoolServiceProvider).overview(),
  retry: (_, _) => null,
);

/// 第三方登录方式属于平台账号，对所有学校生效。
class BindingScreen extends ConsumerWidget {
  const BindingScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final user = ref.watch(authControllerProvider).asData?.value.user;
    final overview = ref.watch(_overviewProvider).asData?.value;
    final enabled =
        ref.watch(externalOAuthProvidersProvider).asData?.value ?? const [];

    return McPageScaffold(
      title: l10n.bindingTitle,
      navigationBarStyle: McNavigationBarStyle.compact,
      onRefresh: () async {
        ref.invalidate(externalOAuthProvidersProvider);
        ref.invalidate(_overviewProvider);
        await ref.read(_overviewProvider.future);
      },
      slivers: [
        SliverToBoxAdapter(
          child: AppResponsiveCenter(
            padding: AppResponsive.sliverPagePadding(context),
            // 账号接口返回前，先显示本校资料中已有的绑定状态。
            child: _BindingSection(
              identities:
                  overview?.identities ??
                  [
                    for (final meta in oauthProviderCatalog)
                      if (meta.isBound(user)) meta.id,
                  ],
              enabledProviderIds: enabled,
            ),
          ),
        ),
      ],
    );
  }
}

class _BindingSection extends ConsumerWidget {
  const _BindingSection({
    required this.identities,
    required this.enabledProviderIds,
  });

  final List<String> identities;
  final List<String> enabledProviderIds;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final bound = {
      for (final identity in identities)
        ?normalizeOAuthProviderId(identity): identity,
    };
    final enabled = {
      for (final meta in resolveEnabledOAuthProviders(enabledProviderIds))
        meta.id,
    };
    final items = [
      for (final meta in oauthProviderCatalog)
        if (enabled.contains(meta.id) || bound.containsKey(meta.id)) meta,
    ];
    if (items.isEmpty) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: McSpacing.xxl),
        child: Center(
          child: Icon(
            CupertinoIcons.link,
            size: 36,
            color: context.mc.secondaryLabel,
          ),
        ),
      );
    }

    return McSection(
      children: [
        for (final meta in items)
          McListTile(
            leading: Icon(meta.icon, color: context.mc.primary),
            title: Text(meta.localizedLabel(l10n)),
            subtitle: bound.containsKey(meta.id)
                ? Text(l10n.bindingBound)
                : null,
            trailing: McButton.ghost(
              size: McButtonSize.small,
              padding: const EdgeInsets.symmetric(vertical: 6),
              onPressed: () => bound.containsKey(meta.id)
                  ? _unbind(context, ref, bound[meta.id]!)
                  : _bind(context, ref, meta.id),
              child: Text(
                bound.containsKey(meta.id)
                    ? l10n.bindingUnbind
                    : l10n.oauthGoBind,
                style: bound.containsKey(meta.id)
                    ? TextStyle(color: context.mc.destructive)
                    : null,
              ),
            ),
          ),
      ],
    );
  }

  Future<void> _bind(BuildContext context, WidgetRef ref, String id) async {
    await context.push(
      Uri(
        path: AppRoutePaths.oauthWebView,
        queryParameters: {
          'provider': id,
          'purpose': 'bind',
          '_ts': DateTime.now().microsecondsSinceEpoch.toString(),
        },
      ).toString(),
    );
    ref.invalidate(_overviewProvider);
  }

  Future<void> _unbind(
    BuildContext context,
    WidgetRef ref,
    String identity,
  ) async {
    final l10n = AppLocalizations.of(context);
    final service = ref.read(schoolServiceProvider);
    try {
      final flowId = await service.sendUnbindCode();
      if (!context.mounted) return;
      final code = await showMcInputDialog(
        context: context,
        title: l10n.profileEnterCode,
        cancelText: l10n.cancel,
        confirmText: l10n.submit,
        keyboardType: TextInputType.number,
      );
      if (code == null || code.trim().isEmpty) return;
      await service.unbindIdentity(
        provider: identity,
        flowId: flowId,
        code: code.trim(),
      );
      ref.invalidate(_overviewProvider);
    } catch (error) {
      if (!context.mounted) return;
      await McFeedback.showError(
        context,
        message: extractErrorFromException(error),
      );
    }
  }
}
