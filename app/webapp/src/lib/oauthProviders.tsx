import { useEffect, useState, type ReactNode } from "react";
import { GraduationCap } from "lucide-react";
import { authService } from "@/services/authService";
import type { UserDto } from "@/types";

export type OAuthProviderId = "Ours" | "Google" | "GitHub" | "Weixin";

export interface OAuthProviderMeta {
  id: OAuthProviderId;
  labelKey: string;
  icon: ReactNode;
  getBoundId: (user: UserDto | null | undefined) => string | undefined;
}

export interface BindingOAuthProviderItem {
  meta: OAuthProviderMeta;
  boundId?: string;
  isBound: boolean;
  isEnabled: boolean;
}

export const OAUTH_PROVIDER_CATALOG: readonly OAuthProviderMeta[] = [
  {
    id: "Ours",
    labelKey: "auth.oauth_ours",
    icon: <GraduationCap size={20} />,
    getBoundId: (user) => user?.oursId,
  },
  {
    id: "Google",
    labelKey: "auth.oauth_google",
    icon: (
      <svg viewBox="0 0 24 24" width="18" height="18" className="fill-current">
        <path
          d="M22.56 12.25c0-.78-.07-1.53-.2-2.25H12v4.26h5.92c-.26 1.37-1.04 2.53-2.21 3.31v2.77h3.57c2.08-1.92 3.28-4.74 3.28-8.09z"
          fill="#4285F4"
        />
        <path
          d="M12 23c2.97 0 5.46-.98 7.28-2.66l-3.57-2.77c-1 .67-2.28 1.06-3.71 1.06-2.86 0-5.29-1.93-6.16-4.53H2.18v2.84C3.99 20.53 7.7 23 12 23z"
          fill="#34A853"
        />
        <path
          d="M5.84 14.09c-.22-.66-.35-1.36-.35-2.09s.13-1.43.35-2.09V7.07H2.18C1.43 8.55 1 10.22 1 12s.43 3.45 1.18 4.93l3.66-2.84z"
          fill="#FBBC05"
        />
        <path
          d="M12 5.38c1.62 0 3.06.56 4.21 1.64l3.15-3.15C17.45 2.09 14.97 1 12 1 7.7 1 3.99 3.47 2.18 7.07l3.66 2.84c.87-2.6 3.3-4.53 6.16-4.53z"
          fill="#EA4335"
        />
      </svg>
    ),
    getBoundId: (user) => user?.googleId,
  },
  {
    id: "GitHub",
    labelKey: "auth.oauth_github",
    icon: (
      <svg xmlns="http://www.w3.org/2000/svg" width="20" height="20" viewBox="0 0 24 24">
        <path
          fill="none"
          stroke="currentColor"
          strokeLinecap="round"
          strokeLinejoin="round"
          strokeWidth="2"
          d="M9 19c-4.3 1.4-4.3-2.5-6-3m12 5v-3.5c0-1 .1-1.4-.5-2c2.8-.3 5.5-1.4 5.5-6a4.6 4.6 0 0 0-1.3-3.2a4.2 4.2 0 0 0-.1-3.2s-1.1-.3-3.5 1.3a12.3 12.3 0 0 0-6.2 0C6.5 2.8 5.4 3.1 5.4 3.1a4.2 4.2 0 0 0-.1 3.2A4.6 4.6 0 0 0 4 9.5c0 4.6 2.7 5.7 5.5 6c-.6.6-.6 1.2-.5 2V21"
        />
      </svg>
    ),
    getBoundId: (user) => user?.githubId,
  },
  {
    id: "Weixin",
    labelKey: "auth.oauth_weixin",
    icon: (
      <svg xmlns="http://www.w3.org/2000/svg" width="20" height="20" viewBox="0 0 24 24">
        <g
          fill="none"
          stroke="currentColor"
          strokeLinecap="round"
          strokeLinejoin="round"
          strokeWidth="2"
        >
          <path d="M16.5 10c3.038 0 5.5 2.015 5.5 4.5c0 1.397-.778 2.645-2 3.47V20l-1.964-1.178A6.7 6.7 0 0 1 16.5 19c-3.038 0-5.5-2.015-5.5-4.5s2.462-4.5 5.5-4.5" />
          <path d="M11.197 15.698c-.69.196-1.43.302-2.197.302a8 8 0 0 1-2.612-.432L4 17v-2.801C2.763 13.117 2 11.635 2 10c0-3.314 3.134-6 7-6c3.782 0 6.863 2.57 7 5.785v.233M10 8h.01M7 8h.01M15 14h.01M18 14h.01" />
        </g>
      </svg>
    ),
    getBoundId: (user) => user?.weixinId,
  },
];

const CATALOG_BY_ID = new Map<OAuthProviderId, OAuthProviderMeta>(
  OAUTH_PROVIDER_CATALOG.map((item) => [item.id, item]),
);

export function normalizeOAuthProviderId(raw: string | null | undefined): OAuthProviderId | null {
  if (!raw) return null;
  switch (raw.trim().toLowerCase()) {
    case "ours":
      return "Ours";
    case "google":
      return "Google";
    case "github":
      return "GitHub";
    case "weixin":
    case "wechat":
      return "Weixin";
    default:
      return null;
  }
}

export function findOAuthProviderMeta(raw: string | null | undefined): OAuthProviderMeta | null {
  const id = normalizeOAuthProviderId(raw);
  return id ? (CATALOG_BY_ID.get(id) ?? null) : null;
}

export function resolveEnabledOAuthProviders(
  backendProviders: readonly string[],
): OAuthProviderMeta[] {
  const seen = new Set<OAuthProviderId>();
  const result: OAuthProviderMeta[] = [];

  for (const raw of backendProviders) {
    const id = normalizeOAuthProviderId(raw);
    if (!id || seen.has(id)) continue;
    const meta = CATALOG_BY_ID.get(id);
    if (!meta) continue;
    seen.add(id);
    result.push(meta);
  }

  return result;
}

export function resolveBindingOAuthProviders(
  backendProviders: readonly string[],
  user: UserDto | null | undefined,
): BindingOAuthProviderItem[] {
  const enabledMetas = resolveEnabledOAuthProviders(backendProviders);
  const enabledSet = new Set<OAuthProviderId>(enabledMetas.map((m) => m.id));
  const items: BindingOAuthProviderItem[] = [];

  for (const meta of enabledMetas) {
    const boundId = meta.getBoundId(user)?.trim() || undefined;
    items.push({
      meta,
      boundId,
      isBound: Boolean(boundId),
      isEnabled: true,
    });
  }

  // 未启用平台不提供「立即绑定」，但若用户历史已绑定仍保留展示并支持解绑
  for (const meta of OAUTH_PROVIDER_CATALOG) {
    if (enabledSet.has(meta.id)) continue;
    const boundId = meta.getBoundId(user)?.trim() || undefined;
    if (!boundId) continue;
    items.push({
      meta,
      boundId,
      isBound: true,
      isEnabled: false,
    });
  }

  return items;
}

let cachedEnabledProviders: string[] | null = null;
let inflightProvidersRequest: Promise<string[]> | null = null;

async function loadEnabledProviders(): Promise<string[]> {
  if (cachedEnabledProviders !== null) {
    return cachedEnabledProviders;
  }
  if (!inflightProvidersRequest) {
    inflightProvidersRequest = authService
      .getExternalProviders()
      .then((res) => {
        const list = Array.isArray(res.data) ? res.data : [];
        cachedEnabledProviders = list;
        return list;
      })
      .catch(() => [])
      .finally(() => {
        inflightProvidersRequest = null;
      });
  }
  return inflightProvidersRequest;
}

export function useExternalOAuthProviders() {
  const [enabledIds, setEnabledIds] = useState<string[]>(() => cachedEnabledProviders ?? []);
  const [isLoaded, setIsLoaded] = useState<boolean>(() => cachedEnabledProviders !== null);

  useEffect(() => {
    let active = true;
    loadEnabledProviders().then((list) => {
      if (!active) return;
      setEnabledIds(list);
      setIsLoaded(true);
    });
    return () => {
      active = false;
    };
  }, []);

  return {
    enabledIds,
    enabledProviders: resolveEnabledOAuthProviders(enabledIds),
    isLoaded,
  };
}
