/** 浏览器中的唯一会话运行时：一次页面加载只属于一个范围，切换学校总是重新加载页面。 */
import { getErrorMessage, inferErrorCodeFromStatus } from "../services/errorCodes";
import { ScopedClient } from "./client";
import { PrivateImages } from "./images";
import { resolveLocation, type Scope } from "./scope";
import { SessionStore, sessionStorageKey } from "./sessions";

export const BASE_URL = String(import.meta.env.VITE_API_URL || "http://localhost:5053").replace(/\/$/, "");
export const sessions = new SessionStore(localStorage);
sessions.migrateLegacy();

const target = resolveLocation(location.pathname, location.search, location.hash, sessions.browsing);
if (target.redirect) history.replaceState(null, "", target.redirect);

export const scope: Scope = target.scope;
export const basename = target.basename;
export const schoolSlug = scope.kind === "school" ? scope.slug : null;

type Listener = () => void;
const listeners = new Set<Listener>();
let version = 0;
let knownEpoch = sessions.read(scope)?.epoch;

/** 会话变化（登录、登出、失效）时递增；私有图片等按此重新取得。 */
export const sessionVersion = () => version;
export function onSessionChange(listener: Listener) {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}

function changed() {
  knownEpoch = sessions.read(scope)?.epoch;
  version++;
  for (const listener of [...listeners]) listener();
}

function discard(memberId?: string) {
  client.invalidate();
  images.clear();
  if (schoolSlug && memberId) sessions.clearDrafts(schoolSlug, memberId);
  // 旧版离线缓存可能含有身份相关响应。
  void globalThis.caches?.keys().then((names) => names.filter((n) => n === "api-cache" || n === "image-cache").forEach((n) => void caches.delete(n))).catch(() => undefined);
}

export const client = new ScopedClient({
  baseUrl: BASE_URL,
  scope,
  sessions,
  fetch: (...args) => fetch(...args),
  lock: (name, action) => (navigator.locks ? navigator.locks.request(name, action) as ReturnType<typeof action> : action()),
  onSessionEnded: () => {
    discard();
    changed();
  },
  describe: (errorCode, status, hasErrors) => {
    const code = errorCode || inferErrorCodeFromStatus(status, hasErrors) || 0;
    return { errorCode: code, message: getErrorMessage(code) };
  },
});

export const images = new PrivateImages((path) => client.blob(path));

export function startSession(tokens: { accessToken: string; refreshToken: string }, memberId?: string | null) {
  discard(sessions.read(scope)?.memberId);
  sessions.start(scope, { access: tokens.accessToken, refresh: tokens.refreshToken }, memberId ?? undefined);
  changed();
}

export function rememberMember(memberId: string) {
  const session = sessions.read(scope);
  if (session && session.memberId !== memberId) sessions.update(scope, session.epoch, { memberId });
}

/** 先清除本机数据，再尽力通知服务端；离线时本机同样立即退出。 */
export function endSession() {
  const session = sessions.read(scope);
  if (!session) return;
  sessions.clear(scope);
  discard(session.memberId);
  changed();
  const path = scope.kind === "school" ? `/v2/s/${scope.slug}/Auth/logout` : scope.kind === "platform" ? "/v2/platform/auth/logout" : "/v2/account/logout";
  void fetch(BASE_URL + path, { method: "POST", headers: { Authorization: `Bearer ${session.access}` }, keepalive: true, cache: "no-store" }).catch(() => undefined);
}

export const draftOwner = () => (schoolSlug ? sessions.read(scope)?.memberId : undefined);

/** 首页回到上次成功打开的学校。 */
export function rememberBrowsing(available: boolean) {
  sessions.browsing = available ? schoolSlug : null;
}

/** 另一标签页登录、换号或登出，或从往返缓存恢复旧页面：放弃本页的全部状态。 */
function syncWithOtherTabs() {
  const epoch = sessions.read(scope)?.epoch;
  if (epoch === knownEpoch) return;
  knownEpoch = epoch;
  client.invalidate();
  images.clear();
  location.reload();
}

window.addEventListener("storage", (event) => {
  if (event.key === null || event.key === sessionStorageKey(scope)) syncWithOtherTabs();
});
window.addEventListener("pageshow", (event) => {
  if (event.persisted) syncWithOtherTabs();
});
