/**
 * 页面地址到会话范围的唯一解析处。学校只由路径中的 slug 决定；四种范围的令牌互不通用。
 */
export type Scope =
  | { kind: "school"; slug: string }
  | { kind: "account" }
  | { kind: "platform" }
  | { kind: "directory" };

export interface ResolvedLocation {
  scope: Scope;
  /** 路由前缀；页面内的绝对路径都相对于它。 */
  basename: string;
  /** 旧地址需要改写到的新地址。 */
  redirect?: string;
}

export const LEGACY_SLUG = "xauat";
const SLUG = /^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])$/;

export const isValidSlug = (value: string) => SLUG.test(value);
export const schoolPath = (slug: string, path = "/") => `/s/${slug}${path.startsWith("/") ? path : `/${path}`}`;
export const scopeKey = (scope: Scope) => (scope.kind === "school" ? `school:${scope.slug}` : scope.kind);

export function resolveLocation(pathname: string, search = "", hash = "", preferredSlug?: string | null): ResolvedLocation {
  const school = /^\/s\/([^/]+)(?:\/|$)/.exec(pathname);
  if (school) {
    const slug = school[1];
    if (isValidSlug(slug)) return { scope: { kind: "school", slug }, basename: `/s/${slug}` };
    return { scope: { kind: "directory" }, basename: "/schools", redirect: "/schools" };
  }

  for (const kind of ["platform", "account"] as const) {
    if (pathname === `/${kind}` || pathname.startsWith(`/${kind}/`)) return { scope: { kind }, basename: `/${kind}` };
  }
  if (pathname === "/schools" || pathname.startsWith("/schools/")) return { scope: { kind: "directory" }, basename: "/schools" };

  // 全局日志与黑名单不再属于任何学校的后台。
  const platformPage = /^\/admin\/(logs|blacklist)\/?$/.exec(pathname);
  if (platformPage) return { scope: { kind: "platform" }, basename: "/platform", redirect: `/platform/${platformPage[1]}` };

  // 旧的无校链接只对应西建大，从不按 ID 查找其他学校；只有首页会回到上次浏览的学校。
  const slug = pathname === "/" && preferredSlug && isValidSlug(preferredSlug) ? preferredSlug : LEGACY_SLUG;
  return { scope: { kind: "school", slug }, basename: `/s/${slug}`, redirect: `${schoolPath(slug, pathname)}${search}${hash}` };
}

/** 推送与分享落地只接受本站的相对地址。 */
export function safeInternalPath(value: string | null | undefined, fallback = "/"): string {
  if (!value || !value.startsWith("/") || value.startsWith("//") || value.includes("\\")) return fallback;
  return value;
}
