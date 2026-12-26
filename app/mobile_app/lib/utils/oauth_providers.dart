import 'package:cupertino_ui/cupertino_ui.dart';

import '../l10n/app_localizations.dart';
import '../models/user.dart';

class OAuthProviderMeta {
  const OAuthProviderMeta({
    required this.id,
    required this.icon,
    required this.localizedLabel,
    required this.boundId,
  });

  final String id;
  final IconData icon;
  final String Function(AppLocalizations l10n) localizedLabel;
  final String? Function(UserDto? user) boundId;

  bool isBound(UserDto? user) {
    final value = boundId(user);
    return value != null && value.trim().isNotEmpty;
  }
}

class BindingOAuthProviderItem {
  const BindingOAuthProviderItem({
    required this.meta,
    required this.isBound,
    required this.isEnabled,
  });

  final OAuthProviderMeta meta;
  final bool isBound;
  final bool isEnabled;
}

final List<OAuthProviderMeta> oauthProviderCatalog = <OAuthProviderMeta>[
  OAuthProviderMeta(
    id: 'Ours',
    icon: CupertinoIcons.person_circle,
    localizedLabel: (l10n) => l10n.oauthOurs,
    boundId: (user) => user?.oursId,
  ),
  OAuthProviderMeta(
    id: 'Google',
    icon: CupertinoIcons.globe,
    localizedLabel: (l10n) => l10n.oauthGoogle,
    boundId: (user) => user?.googleId,
  ),
  OAuthProviderMeta(
    id: 'GitHub',
    icon: CupertinoIcons.cloud,
    localizedLabel: (l10n) => l10n.oauthGithub,
    boundId: (user) => user?.githubId,
  ),
  OAuthProviderMeta(
    id: 'Weixin',
    icon: CupertinoIcons.chat_bubble_text,
    localizedLabel: (l10n) => l10n.oauthWeixin,
    boundId: (user) => user?.weixinId,
  ),
];

final Map<String, OAuthProviderMeta> _catalogById = {
  for (final meta in oauthProviderCatalog) meta.id: meta,
};

String? normalizeOAuthProviderId(String? raw) {
  if (raw == null) return null;
  switch (raw.trim().toLowerCase()) {
    case 'ours':
      return 'Ours';
    case 'google':
      return 'Google';
    case 'github':
      return 'GitHub';
    case 'weixin':
    case 'wechat':
      return 'Weixin';
    default:
      return null;
  }
}

OAuthProviderMeta? findOAuthProviderMeta(String? raw) {
  final id = normalizeOAuthProviderId(raw);
  if (id == null) return null;
  return _catalogById[id];
}

List<OAuthProviderMeta> resolveEnabledOAuthProviders(
  Iterable<String> backendIds,
) {
  final seen = <String>{};
  final result = <OAuthProviderMeta>[];

  for (final raw in backendIds) {
    final id = normalizeOAuthProviderId(raw);
    if (id == null || !seen.add(id)) continue;
    final meta = _catalogById[id];
    if (meta != null) {
      result.add(meta);
    }
  }

  return result;
}

List<BindingOAuthProviderItem> resolveBindingOAuthProviders(
  Iterable<String> backendIds,
  UserDto? user,
) {
  final enabledMetas = resolveEnabledOAuthProviders(backendIds);
  final enabledIds = {for (final meta in enabledMetas) meta.id};
  final items = <BindingOAuthProviderItem>[
    for (final meta in enabledMetas)
      BindingOAuthProviderItem(
        meta: meta,
        isBound: meta.isBound(user),
        isEnabled: true,
      ),
  ];

  // 未启用平台不展示「去绑定」，但若用户此前已绑定过仍保留展示并允许解绑
  for (final meta in oauthProviderCatalog) {
    if (enabledIds.contains(meta.id)) continue;
    if (!meta.isBound(user)) continue;
    items.add(
      BindingOAuthProviderItem(
        meta: meta,
        isBound: true,
        isEnabled: false,
      ),
    );
  }

  return items;
}
