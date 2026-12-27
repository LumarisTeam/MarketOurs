import { scopeKey, type Scope } from "./scope.ts";
import { tokenExpiry, type SessionStore, type StoredSession } from "./sessions.ts";

export interface Envelope<T = unknown> {
  code: number;
  errorCode: number;
  errorName: string;
  message: string;
  detail: string | null;
  data: T;
  requestId: string | null;
  timestamp: string | null;
}

/** 服务端明确拒绝，或网络不可用（status 为 0）。 */
export class ApiError extends Error {
  readonly status: number;
  readonly errorCode: number;
  readonly errorName: string;
  readonly detail: string | null;
  readonly userMessage: string;
  readonly retryAfter: number | null;

  constructor(status: number, errorCode: number, errorName: string, message: string, detail: string | null = null, retryAfter: number | null = null) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.errorCode = errorCode;
    this.errorName = errorName;
    this.detail = detail;
    this.userMessage = message;
    this.retryAfter = retryAfter;
  }
}

/** 请求发出后学校或账号已经变化，结果不得使用。 */
export class StaleRequestError extends Error {
  constructor() {
    super("请求所属的学校或账号已变化");
    // 页面对主动取消的请求已有统一处理（不提示、不更新）。
    this.name = "AbortError";
  }
}

export interface SendOptions {
  body?: unknown;
  headers?: Record<string, string>;
  signal?: AbortSignal | null;
  /** false 用于登录、注册等匿名流程，不附带令牌。 */
  auth?: boolean;
  onProgress?: (fraction: number) => void;
}

export interface ClientDeps {
  baseUrl: string;
  scope: Scope;
  sessions: SessionStore;
  fetch: typeof fetch;
  /** 跨标签页互斥；刷新令牌只能成功使用一次。 */
  lock: <T>(name: string, action: () => Promise<T>) => Promise<T>;
  /** 会话确定失效并已清除。 */
  onSessionEnded: () => void;
  describe: (errorCode: number, status: number, hasValidationErrors: boolean) => { errorCode: number; message: string };
  now?: () => number;
}

const REFRESH_MARGIN = 30_000;

/**
 * 绑定到一个范围（一所学校、账号或平台）的客户端。只能读到自己范围的令牌，
 * 只向自己学校的地址发送请求；登录代次变化后，在途请求被取消，迟到的响应被丢弃。
 */
export class ScopedClient {
  readonly scope: Scope;
  private readonly deps: ClientDeps;
  private controller = new AbortController();
  private generation = 0;
  private refreshing: Promise<StoredSession | null> | null = null;

  constructor(deps: ClientDeps) {
    this.deps = deps;
    this.scope = deps.scope;
  }

  get session() {
    return this.deps.sessions.read(this.scope);
  }

  get currentGeneration() {
    return this.generation;
  }

  /** 登录、登出、换号或离开学校时调用。 */
  invalidate() {
    this.generation++;
    this.controller.abort();
    this.controller = new AbortController();
    this.refreshing = null;
  }

  async json<T>(method: string, path: string, options: SendOptions = {}): Promise<Envelope<T>> {
    const { response, assertCurrent } = await this.send(method, path, options);
    const data = await response.json().catch(() => null) as Envelope<T> | null;
    assertCurrent();
    if (!response.ok || !data) throw this.toError(response, data);
    return data;
  }

  async blob(path: string, signal?: AbortSignal | null): Promise<Blob> {
    const { response, assertCurrent } = await this.send("GET", path, { signal });
    if (!response.ok) throw this.toError(response, null);
    const data = await response.blob();
    assertCurrent();
    return data;
  }

  private async send(method: string, path: string, options: SendOptions): Promise<{ response: Response; assertCurrent: () => void }> {
    this.requireOwnPath(path);
    const generation = this.generation;
    const lifetime = this.controller.signal;
    let session = options.auth === false ? null : this.session;
    const epoch = session?.epoch;
    const assertCurrent = () => {
      if (generation !== this.generation) throw new StaleRequestError();
      // 另一标签页换号后，本页旧请求的结果同样作废。
      if (options.auth !== false && this.session?.epoch !== epoch) throw new StaleRequestError();
    };

    // 会话失效时，具体对象返回 404 而不是 401，因此必须在到期前主动刷新。
    if (session && this.expiring(session)) {
      session = await this.refresh(session);
      if (!session) {
        if (generation !== this.generation) throw new StaleRequestError();
        return this.send(method, path, options);
      }
      assertCurrent();
    }

    let response = await this.dispatch(method, path, options, session, lifetime, assertCurrent);
    if (session && (response.status === 401 || (response.status === 404 && !(await this.confirm(session, lifetime))))) {
      const renewed = await this.refresh(session);
      if (generation !== this.generation) throw new StaleRequestError();
      if (renewed) {
        assertCurrent();
        response = await this.dispatch(method, path, options, renewed, lifetime, assertCurrent);
      }
      else return { response, assertCurrent: () => { if (generation !== this.generation) throw new StaleRequestError(); } };
    }

    return { response, assertCurrent };
  }

  /** 404 可能意味着会话已被撤销；向本范围的身份接口确认一次。 */
  private async confirm(session: StoredSession, lifetime: AbortSignal): Promise<boolean> {
    if (this.scope.kind !== "school") return true;
    try {
      const response = await this.deps.fetch(`${this.deps.baseUrl}/v2/s/${this.scope.slug}/Auth/me`, {
        headers: { Authorization: `Bearer ${session.access}` }, cache: "no-store", signal: lifetime,
      });
      return response.status !== 401;
    } catch {
      return true;
    }
  }

  private async dispatch(method: string, path: string, options: SendOptions, session: StoredSession | null, lifetime: AbortSignal, assertCurrent: () => void): Promise<Response> {
    const headers = new Headers(options.headers);
    if (session) headers.set("Authorization", `Bearer ${session.access}`);
    const isForm = typeof FormData !== "undefined" && options.body instanceof FormData;
    if (options.body !== undefined && !isForm) headers.set("Content-Type", "application/json");
    const signal = options.signal ? AbortSignal.any([options.signal, lifetime]) : lifetime;
    const body = options.body === undefined ? undefined : isForm ? options.body as FormData : JSON.stringify(options.body);
    const url = `${this.deps.baseUrl}${path}`;
    try {
      const response = options.onProgress && isForm && typeof XMLHttpRequest !== "undefined"
        ? await sendWithProgress(url, body as FormData, headers, signal, options.onProgress)
        : await this.deps.fetch(url, { method, headers, body, signal, cache: "no-store" });
      assertCurrent();
      return response;
    } catch (error) {
      if (error instanceof StaleRequestError) throw error;
      if (options.signal?.aborted) throw error;
      if (lifetime.aborted) throw new StaleRequestError();
      throw new ApiError(0, 8004, "NetworkError", this.deps.describe(8004, 0, false).message);
    }
  }

  private expiring(session: StoredSession) {
    if (!session.access) return true;
    const expiry = tokenExpiry(session.access);
    return expiry > 0 && expiry - REFRESH_MARGIN <= (this.deps.now ?? Date.now)();
  }

  /** 同一标签页合并、跨标签页互斥。返回空表示会话已确定失效并清除；网络故障抛出且保留会话。 */
  private refresh(stale: StoredSession): Promise<StoredSession | null> {
    if (!this.refreshing) {
      const generation = this.generation;
      const attempt = this.deps.lock(`mo-refresh:${scopeKey(this.scope)}`, () => this.renew(stale, generation)).finally(() => {
        if (this.refreshing === attempt) this.refreshing = null;
      });
      this.refreshing = attempt;
    }
    return this.refreshing;
  }

  private async renew(stale: StoredSession, generation: number): Promise<StoredSession | null> {
    const current = this.session;
    if (!current || current.epoch !== stale.epoch) return null;
    // 等待锁期间，另一标签页已经完成轮换。
    if (current.refresh !== stale.refresh) return current;
    let response: Response;
    try {
      response = await this.deps.fetch(this.deps.baseUrl + this.refreshPath(current), {
        method: "POST", headers: { "Content-Type": "application/json" }, cache: "no-store",
        body: JSON.stringify({ refreshToken: current.refresh, deviceType: "Web" }),
      });
    } catch {
      throw new ApiError(0, 8004, "NetworkError", this.deps.describe(8004, 0, false).message);
    }

    const data = await response.json().catch(() => null) as Envelope<{ accessToken?: string; refreshToken?: string }> | null;
    if (response.ok && data?.data?.accessToken && data.data.refreshToken)
      return this.deps.sessions.update(this.scope, current.epoch, { access: data.data.accessToken, refresh: data.data.refreshToken, legacy: undefined });
    // 限流与服务故障不代表会话失效。
    if (response.status === 429 || response.status >= 500) throw this.toError(response, data);
    this.deps.sessions.clear(this.scope, current.epoch);
    if (generation === this.generation) this.deps.onSessionEnded();
    return null;
  }

  private refreshPath(session: StoredSession) {
    if (session.legacy) return "/Auth/refresh";
    return this.scope.kind === "school" ? `/v2/s/${this.scope.slug}/Auth/refresh` : this.scope.kind === "platform" ? "/v2/platform/auth/refresh" : "/v2/account/refresh";
  }

  /** 一所学校的客户端不能把请求（及令牌）发往另一所学校或平台。 */
  private requireOwnPath(path: string) {
    const target = /^\/v2\/s\/([^/]+)\//.exec(path);
    if (target ? this.scope.kind !== "school" || target[1] !== this.scope.slug : path.startsWith("/v2/platform/") && this.scope.kind !== "platform")
      throw new Error(`拒绝跨范围请求: ${path.split("?")[0]}`);
  }

  private toError(response: Response, data: Envelope | null) {
    const described = this.deps.describe(data?.errorCode ?? 0, response.status, Boolean((data as { errors?: unknown } | null)?.errors));
    const retry = Number(response.headers.get("Retry-After"));
    return new ApiError(response.status, described.errorCode, data?.errorName ?? "", described.message, data?.detail ?? null, retry > 0 ? retry : null);
  }
}

function sendWithProgress(url: string, body: FormData, headers: Headers, signal: AbortSignal, onProgress: (fraction: number) => void): Promise<Response> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    const abort = () => xhr.abort();
    xhr.open("POST", url);
    headers.forEach((value, name) => xhr.setRequestHeader(name, value));
    xhr.upload.addEventListener("progress", (event) => {
      if (event.lengthComputable) onProgress(event.loaded / event.total);
    });
    xhr.onload = () => resolve(new Response(xhr.responseText, { status: xhr.status, headers: { "Retry-After": xhr.getResponseHeader("Retry-After") ?? "" } }));
    xhr.onerror = () => reject(new TypeError("network"));
    xhr.onabort = () => reject(new DOMException("aborted", "AbortError"));
    xhr.onloadend = () => signal.removeEventListener("abort", abort);
    if (signal.aborted) return reject(new DOMException("aborted", "AbortError"));
    signal.addEventListener("abort", abort);
    xhr.send(body);
  });
}
