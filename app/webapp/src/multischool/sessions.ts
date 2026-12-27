import { LEGACY_SLUG, scopeKey, type Scope } from "./scope.ts";

export interface StoredSession {
  access: string;
  refresh: string;
  /** 每次登录都不同；刷新令牌不改变它。用于丢弃换号前发出的请求。 */
  epoch: string;
  memberId?: string;
  /** 旧版本留下的令牌，首次刷新须走旧入口换发。 */
  legacy?: boolean;
}

export type KeyValueStore = Pick<Storage, "getItem" | "setItem" | "removeItem" | "key" | "length">;

const PREFIX = "mo:v2:session:";
const DRAFT_PREFIX = "mo:v2:draft:";
const BROWSE_KEY = "mo:v2:browse-school";
const LEGACY_KEYS = ["accessToken", "refreshToken", "authUser"];

export const sessionStorageKey = (scope: Scope) => PREFIX + scopeKey(scope);
export const draftKey = (slug: string, memberId: string, name: string) => `${DRAFT_PREFIX}${slug}:${memberId}:${name}`;

const newEpoch = () => globalThis.crypto.randomUUID();

/** 各学校、账号与平台会话分键保存；学校之间永远读不到彼此的令牌。 */
export class SessionStore {
  private readonly store: KeyValueStore;

  constructor(store: KeyValueStore) {
    this.store = store;
  }

  read(scope: Scope): StoredSession | null {
    const key = sessionStorageKey(scope);
    const raw = this.store.getItem(key);
    if (!raw) return null;
    try {
      const value = JSON.parse(raw) as StoredSession;
      if (value && typeof value.access === "string" && value.refresh && value.epoch) return value;
    } catch {
      // 损坏的记录按未登录处理。
    }
    this.store.removeItem(key);
    return null;
  }

  /** 登录：总是产生新的会话代次。 */
  start(scope: Scope, tokens: { access: string; refresh: string }, memberId?: string): StoredSession {
    const session: StoredSession = { ...tokens, epoch: newEpoch(), memberId };
    this.store.setItem(sessionStorageKey(scope), JSON.stringify(session));
    return session;
  }

  /** 仅当仍是同一次登录时才写回；期间换号或登出则放弃。 */
  update(scope: Scope, epoch: string, change: Partial<Omit<StoredSession, "epoch">>): StoredSession | null {
    const current = this.read(scope);
    if (!current || current.epoch !== epoch) return null;
    const next = { ...current, ...change };
    this.store.setItem(sessionStorageKey(scope), JSON.stringify(next));
    return next;
  }

  clear(scope: Scope, epoch?: string) {
    if (epoch && this.read(scope)?.epoch !== epoch) return;
    this.store.removeItem(sessionStorageKey(scope));
  }

  /** 已登录的学校，用于“回到我的学校”。 */
  schools(): string[] {
    return this.keys(`${PREFIX}school:`).map((key) => key.slice(`${PREFIX}school:`.length));
  }

  clearDrafts(slug: string, memberId?: string) {
    for (const key of this.keys(`${DRAFT_PREFIX}${slug}:${memberId ? `${memberId}:` : ""}`)) this.store.removeItem(key);
  }

  get browsing() {
    return this.store.getItem(BROWSE_KEY);
  }

  set browsing(slug: string | null) {
    if (slug) this.store.setItem(BROWSE_KEY, slug);
    else this.store.removeItem(BROWSE_KEY);
  }

  /** 旧版只有西建大会话。令牌移入西建大分区，旧键连同缓存的账号资料一并删除。 */
  migrateLegacy() {
    const access = this.store.getItem("accessToken");
    const refresh = this.store.getItem("refreshToken");
    const scope: Scope = { kind: "school", slug: LEGACY_SLUG };
    if (refresh && !this.read(scope)) {
      const session: StoredSession = { access: access ?? "", refresh, epoch: newEpoch(), legacy: true };
      this.store.setItem(sessionStorageKey(scope), JSON.stringify(session));
    }
    for (const key of LEGACY_KEYS) this.store.removeItem(key);
  }

  private keys(prefix: string) {
    const found: string[] = [];
    for (let i = 0; i < this.store.length; i++) {
      const key = this.store.key(i);
      if (key?.startsWith(prefix)) found.push(key);
    }
    return found;
  }
}

/** 访问令牌的到期时间（毫秒）；无法解析时返回 0。只用于提前刷新，不作为授权依据。 */
export function tokenExpiry(token: string): number {
  try {
    const part = token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
    const exp = (JSON.parse(atob(part)) as { exp?: number }).exp;
    return typeof exp === "number" ? exp * 1000 : 0;
  } catch {
    return 0;
  }
}
