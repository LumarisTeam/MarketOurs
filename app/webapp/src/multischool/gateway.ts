/**
 * 页面使用的校内路径与冻结的 /v2/s/{slug} 合同之间的唯一映射。
 * 没有登记的路径一律拒绝，因此不会有页面意外调用只服务西建大的旧接口。
 */
import type { CommentDto, FollowStatsDto, PagedResult, PostDto, PostTagDto, PublicUserProfileDto, TeacherCommentItem, UserDto } from "../types";
import type { Envelope, SendOptions } from "./client.ts";

export interface GatewayClient {
  json<T>(method: string, path: string, options?: SendOptions): Promise<Envelope<T>>;
}

export interface Page<T> { items: T[]; total: number; page: number; pageSize: number }
interface Author { id: string; name: string; avatar: string }
interface V2Tag { id: string; name: string; isActive: boolean }
export interface V2Post {
  id: string; title: string; content: string; images: string[]; author: Author; tagId: string | null; tagName: string | null;
  likes: number; dislikes: number; watch: number; isReview: boolean; createdAt: string; updatedAt: string;
  isLiked: boolean | null; isDisliked: boolean | null; rejectionReason: string | null;
}
export interface V2Comment {
  id: string; postId: string; parentCommentId: string | null; content: string; images: string[]; author: Author;
  likes: number; dislikes: number; isReview: boolean; createdAt: string; updatedAt: string;
  isLiked: boolean | null; isDisliked: boolean | null; rejectionReason: string | null;
}
interface V2Review {
  id: string; teacherName: string; courseName: string; author: Author | null; comment: string | null; star: number;
  isReview: boolean; createdAt: string; rejectionReason: string | null;
}
export interface V2Profile {
  id: string; name: string; avatar: string; info: string | null; role: string | null; joinedAt: string | null; postCount: number | null;
  followerCount: number | null; followingCount: number | null; isFollowing: boolean | null; isFollowedBy: boolean | null; isBlocked: boolean | null;
}

/** 界面沿用的角色名。平台权限从不由学校角色推出。 */
export const uiRole = (role: string | null | undefined) => (role === "SchoolAdmin" ? "Admin" : role === "Moderator" ? "Moderator" : "User");

export function toPage<S, T>(page: Page<S>, map: (item: S) => T): PagedResult<T> {
  const totalPages = Math.ceil(page.total / page.pageSize);
  return {
    items: page.items.map(map), totalCount: page.total, pageIndex: page.page, pageSize: page.pageSize, totalPages,
    hasPreviousPage: page.page > 1, hasNextPage: page.page < totalPages,
  };
}

export const toPost = (p: V2Post): PostDto => ({
  id: p.id, title: p.title, content: p.content, images: p.images ?? [], createdAt: utc(p.createdAt), updatedAt: utc(p.updatedAt),
  userId: p.author.id, author: p.author, tagId: p.tagId,
  tag: p.tagId ? { id: p.tagId, name: p.tagName ?? "", isActive: true, createdAt: "", updatedAt: "" } : null,
  likes: p.likes, dislikes: p.dislikes, isLiked: p.isLiked ?? false, isDisliked: p.isDisliked ?? false, watch: p.watch,
  isReview: p.isReview, aiReason: p.rejectionReason,
});

export const toComment = (c: V2Comment): CommentDto => ({
  id: c.id, content: c.content, images: c.images ?? [], likes: c.likes, dislikes: c.dislikes, isLiked: c.isLiked ?? false, isDisliked: c.isDisliked ?? false,
  isReview: c.isReview, createdAt: utc(c.createdAt), updatedAt: utc(c.updatedAt), userId: c.author.id, author: c.author, postId: c.postId,
  parentCommentId: c.parentCommentId, repliedComments: [], aiReason: c.rejectionReason,
});

const toReview = (r: V2Review): TeacherCommentItem => ({
  key: r.id, teacherName: r.teacherName, courseName: r.courseName, userId: r.author?.id ?? "", author: r.author, comment: r.comment, star: r.star,
  isReview: r.isReview, aiReason: r.rejectionReason, createdOn: utc(r.createdAt),
});

const toTag = (t: V2Tag): PostTagDto => ({ id: t.id, name: t.name, isActive: t.isActive, createdAt: "", updatedAt: "" });

/** 没有时区的时间按 UTC 处理。 */
export const utc = (value: string) => (value && !/(Z|[+-]\d\d:\d\d)$/.test(value) ? `${value}Z` : value);

/** 合同返回平铺列表；父评论不可见时，回复作为顶层显示。 */
export function toTree(list: V2Comment[], order: string): CommentDto[] {
  const all = list.map(toComment);
  const byId = new Map(all.map((c) => [c.id, c]));
  const roots: CommentDto[] = [];
  for (const comment of all) (byId.get(comment.parentCommentId ?? "")?.repliedComments ?? roots).push(comment);
  const sort = (items: CommentDto[]) => {
    items.sort((a, b) => (/^(hot|like)$/i.test(order) ? b.likes - a.likes : 0) || Date.parse(b.updatedAt) - Date.parse(a.updatedAt));
    for (const item of items) sort(item.repliedComments ?? []);
  };
  sort(roots);
  return roots;
}

export function toProfile(p: V2Profile): PublicUserProfileDto {
  const known = p.isFollowing != null;
  return {
    id: p.id, name: p.name, avatar: p.avatar, info: p.info ?? "", role: uiRole(p.role), createdAt: utc(p.joinedAt ?? ""),
    followerCount: p.followerCount ?? 0, followingCount: p.followingCount ?? 0,
    relationshipStatus: known ? {
      followerCount: p.followerCount ?? 0, followingCount: p.followingCount ?? 0, isFollowing: p.isFollowing === true,
      isFollowedBy: p.isFollowedBy === true, isBlocked: p.isBlocked === true, isBlockedBy: false,
    } satisfies FollowStatsDto : null,
  };
}

/** 校内身份不含邮箱、手机号或第三方标识。 */
export const toUser = (p: V2Profile, role: string): UserDto => ({
  id: p.id, name: p.name, avatar: p.avatar, info: p.info ?? "", role: uiRole(role), createdAt: utc(p.joinedAt ?? ""), lastLoginAt: "",
  email: "", phone: "", isActive: true, isEmailVerified: false, isPhoneVerified: false,
});

type Context = {
  method: string; path: string; query: URLSearchParams; args: string[]; body: Record<string, unknown>; raw: unknown; options: SendOptions;
  call: <T>(method: string, path: string, body?: unknown, extra?: SendOptions) => Promise<Envelope<T>>;
};
type Handler = (c: Context) => Promise<Envelope<unknown>>;

const map = async <S, T>(result: Promise<Envelope<S>>, change: (data: S) => T): Promise<Envelope<T>> => {
  const envelope = await result;
  return { ...envelope, data: envelope.data == null ? (envelope.data as unknown as T) : change(envelope.data) };
};

function paging(query: URLSearchParams, extra: Record<string, string | null | undefined> = {}) {
  const get = (name: string) => query.get(name) ?? query.get(name[0].toLowerCase() + name.slice(1));
  const params = new URLSearchParams({ page: get("PageIndex") ?? get("Page") ?? "1", pageSize: get("PageSize") ?? "20" });
  for (const [name, value] of Object.entries(extra)) if (value) params.set(name, value);
  return params.toString();
}

const posts = (c: Context, path: string, extra = {}) =>
  map(c.call<Page<V2Post>>("GET", `${path}?${paging(c.query, { tagId: c.query.get("TagId"), ...extra })}`), (p) => toPage(p, toPost));
const reviews = (c: Context, path: string, extra = {}) =>
  map(c.call<Page<V2Review>>("GET", `${path}?${paging(c.query, extra)}`), (p) => toPage(p, toReview));
const postBody = ({ body }: Context) => ({ title: body.title, content: body.content, tagId: body.tagId || null, images: body.images });
const reviewBody = ({ body }: Context) => ({ approved: body.isReview === true, reason: body.reviewNote || undefined });
const urls = (list: { url: string }[]) => list.map((item) => item.url);

const routes: [string, RegExp, Handler][] = [
  ["GET", /^\/Post$/, (c) => (c.query.get("Pending") ? posts(c, "/Post/pending", { tagId: null }) : c.query.get("Keyword") ? posts(c, "/Post/search", { keyword: c.query.get("Keyword") }) : posts(c, "/Post"))],
  ["GET", /^\/Post\/search$/, (c) => posts(c, "/Post/search", { keyword: c.query.get("Keyword") })],
  ["GET", /^\/Post\/mine$/, (c) => posts(c, "/Post/mine")],
  ["GET", /^\/Post\/hot$/, (c) => map(c.call<V2Post[]>("GET", `/Post/hot?count=${c.query.get("count") ?? 10}`), (list) => list.map(toPost))],
  ["GET", /^\/Post\/user\/([^/]+)$/, (c) => posts(c, `/members/${c.args[0]}/posts`)],
  ["POST", /^\/Post$/, (c) => map(c.call<V2Post>("POST", "/Post", postBody(c)), toPost)],
  ["GET", /^\/Post\/([^/]+)$/, (c) => map(c.call<V2Post>("GET", `/Post/${c.args[0]}`), toPost)],
  ["PUT", /^\/Post\/([^/]+)$/, (c) => map(c.call<V2Post>("PUT", `/Post/${c.args[0]}`, postBody(c)), toPost)],
  ["DELETE", /^\/(Post|Comment|TeacherComment)\/([^/]+)$/, (c) => c.call("DELETE", `/${c.args[0]}/${c.args[1]}`)],
  ["POST", /^\/(Post|Comment)\/([^/]+)\/(like|dislike)$/, (c) => c.call("POST", `/${c.args[0]}/${c.args[1]}/${c.args[2]}`)],
  ["GET", /^\/Post\/([^/]+)\/comments\/([^/]*)$/, (c) => map(c.call<V2Comment[]>("GET", `/Post/${c.args[0]}/comments`), (list) => toTree(list, c.args[1]))],
  ["PUT", /^\/Post\/([^/]+)\/review$/, (c) => map(c.call<V2Post>("PUT", `/Post/${c.args[0]}/review`, reviewBody(c)), toPost)],
  ["POST", /^\/Post\/([^/]+)\/tag$/, (c) => map(c.call<V2Post>("PUT", `/Post/${c.args[0]}/tag`, { tagId: c.body.tagId ?? null }), toPost)],

  // 合同没有“全部评论”列表，管理端只处理待审队列。
  ["GET", /^\/Comment$/, (c) => map(c.call<Page<V2Comment>>("GET", `/Comment/pending?${paging(c.query)}`), (p) => toPage(p, toComment))],
  ["GET", /^\/Comment\/([^/]+)$/, (c) => map(c.call<V2Comment>("GET", `/Comment/${c.args[0]}`), toComment)],
  ["POST", /^\/Comment(?:\/([^/]+)\/reply)?$/, (c) => map(c.call<V2Comment>("POST", "/Comment", {
    postId: c.body.postId, parentCommentId: c.args[0] ?? c.body.parentCommentId ?? null, content: c.body.content, images: c.body.images,
  }), toComment)],
  ["PUT", /^\/Comment\/([^/]+)$/, (c) => map(c.call<V2Comment>("PUT", `/Comment/${c.args[0]}`, { content: c.body.content, images: c.body.images }), toComment)],
  ["PUT", /^\/Comment\/([^/]+)\/review$/, (c) => map(c.call<V2Comment>("PUT", `/Comment/${c.args[0]}/review`, reviewBody(c)), toComment)],

  ["GET", /^\/PostTag$/, (c) => map(c.call<V2Tag[]>("GET", "/PostTag"), (list) => list.map(toTag))],
  ["GET", /^\/PostTag\/admin$/, (c) => map(c.call<V2Tag[]>("GET", "/PostTag/all"), (list) => list.map(toTag))],
  ["GET", /^\/PostTag\/([^/]+)$/, (c) => map(c.call<V2Tag[]>("GET", "/PostTag"), (list) => {
    const found = list.find((tag) => tag.id === c.args[0]);
    return found ? toTag(found) : null;
  })],
  ["POST", /^\/PostTag$/, (c) => map(c.call<V2Tag>("POST", "/PostTag", { name: c.body.name, isActive: true }), toTag)],
  ["PUT", /^\/PostTag\/([^/]+)$/, (c) => map(c.call<V2Tag>("PUT", `/PostTag/${c.args[0]}`, { name: c.body.name, isActive: c.body.isActive }), toTag)],

  ["POST", /^\/Report$/, (c) => c.call("POST", "/Report", c.raw)],
  ["GET", /^\/Report$/, (c) => map(c.call<Page<unknown>>("GET", `/Report?${paging(c.query, { status: c.query.get("status"), targetType: c.query.get("targetType") })}`), (p) => toPage(p, (r) => r))],
  ["PUT", /^\/Report\/([^/]+)\/status$/, (c) => c.call("PUT", `/Report/${c.args[0]}/status`, c.raw)],

  ["GET", /^\/Notification$/, (c) => map(c.call<Page<{ createdAt: string }>>("GET", `/Notification?${paging(c.query)}`), (p) => toPage(p, (n) => ({ ...n, createdAt: utc(n.createdAt) })))],
  ["GET", /^\/Notification\/(unread-count|settings)$/, (c) => c.call("GET", `/Notification/${c.args[0]}`)],
  ["POST", /^\/Notification\/read-all$/, (c) => c.call("POST", "/Notification/read-all")],
  ["POST", /^\/Notification\/([^/]+)\/read$/, (c) => c.call("POST", "/Notification/read", { ids: [c.args[0]] })],
  ["PUT", /^\/Notification\/settings$/, (c) => c.call("PUT", "/Notification/settings", c.raw)],

  ["GET", /^\/TeacherComment\/mine$/, (c) => map(c.call<V2Review[]>("GET", "/TeacherComment/mine"), (list) => list.map(toReview))],
  ["GET", /^\/TeacherComment\/user\/([^/]+)$/, (c) => map(c.call<V2Review[]>("GET", `/TeacherComment/member/${c.args[0]}`), (list) => list.map(toReview))],
  ["GET", /^\/TeacherComment\/search$/, (c) => reviews(c, "/TeacherComment/search", { keyword: c.query.get("keyword") })],
  ["GET", /^\/TeacherComment\/courses$/, (c) => map(c.call<Page<{ latestCommentOn: string | null }>>("GET", `/TeacherComment/courses?${paging(c.query, { keyword: c.query.get("keyword") })}`),
    (p) => toPage(p, (course) => ({ ...course, latestCommentOn: course.latestCommentOn && utc(course.latestCommentOn) })))],
  ["GET", /^\/TeacherComment\/course\/summary$/, (c) => c.call("GET", `/TeacherComment/course/summary?${c.query}`)],
  ["GET", /^\/TeacherComment\/course\/comments$/, (c) => reviews(c, "/TeacherComment/course/comments", { courseName: c.query.get("courseName") })],
  ["GET", /^\/TeacherComment\/summary$/, (c) => c.call("GET", `/TeacherComment/teacher/summary?${c.query}`)],
  ["GET", /^\/TeacherComment\/admin\/list$/, (c) => reviews(c, "/TeacherComment/pending")],
  ["PUT", /^\/TeacherComment\/admin\/review\/([^/]+)$/, (c) => map(c.call<V2Review>("PUT", `/TeacherComment/${c.args[0]}/review`, reviewBody(c)), toReview)],
  ["POST", /^\/TeacherComment$/, (c) => map(c.call<V2Review>("POST", "/TeacherComment", c.raw), toReview)],
  ["PUT", /^\/TeacherComment\/([^/]+)$/, (c) => map(c.call<V2Review>("PUT", `/TeacherComment/${c.args[0]}`, c.raw), toReview)],

  ["GET", /^\/Follow\/users\/([^/]+)\/(followers|following)$/, (c) => map(c.call<Page<Author>>("GET", `/members/${c.args[0]}/${c.args[1]}?${paging(c.query)}`), (p) => toPage(p, (a) => a))],
  ["POST", /^\/Follow\/users\/([^/]+)$/, (c) => c.call("POST", `/members/${c.args[0]}/follow`)],
  ["GET", /^\/Follow\/block$/, (c) => map(c.call<Page<Author>>("GET", `/members/me/blocks?${paging(c.query)}`), (p) => toPage(p, (a) => a))],
  ["POST", /^\/Follow\/block\/([^/]+)$/, (c) => c.call("PUT", `/members/${c.args[0]}/block`)],
  ["DELETE", /^\/Follow\/block\/([^/]+)$/, (c) => c.call("DELETE", `/members/${c.args[0]}/block`)],

  ["GET", /^\/User\/public\/([^/]+)$/, (c) => map(c.call<V2Profile>("GET", `/members/${c.args[0]}`), toProfile)],
  ["GET", /^\/User\/profile$/, async (c) => {
    const me = await c.call<{ memberId: string; role: string }>("GET", "/Auth/me");
    return map(c.call<V2Profile>("GET", `/members/${me.data.memberId}`), (p) => toUser(p, me.data.role));
  }],
  ["PUT", /^\/User\/profile$/, (c) => map(c.call<V2Profile>("PUT", "/members/me", { name: c.body.name, info: c.body.info ?? "", avatar: c.body.avatar ?? null }), (p) => toUser(p, p.role ?? "Member"))],

  // 凭证放在请求头，绑定学校与成员且只能使用一次。
  ["POST", /^\/File\/upload\/key$/, (c) => map(c.call<{ ticket: string; expiresIn: number }>("POST", "/File/upload/ticket"), (t) => ({ key: t.ticket, expiresIn: t.expiresIn }))],
  ["POST", /^\/File\/upload\/presign$/, (c) => c.call("POST", "/File/upload/presign", c.raw, { headers: { "X-Upload-Ticket": c.query.get("key") ?? "" } })],
  ["POST", /^\/File\/upload\/confirm$/, (c) => map(c.call<{ url: string }[]>("POST", "/File/upload/confirm", c.raw), urls)],
  ["POST", /^\/File\/upload\/stream$/, (c) => map(c.call<{ url: string }[]>("POST", "/File/upload", c.raw, { headers: { "X-Upload-Ticket": c.query.get("key") ?? "" }, onProgress: c.options.onProgress }), urls)],
  ["POST", /^\/File\/upload\/image$/, async (c) => {
    const ticket = await c.call<{ ticket: string }>("POST", "/File/upload/ticket");
    return map(c.call<{ url: string }[]>("POST", "/File/upload", c.raw, { headers: { "X-Upload-Ticket": ticket.data.ticket } }), (list) => urls(list)[0]);
  }],

  ["*", /^\/(?:info|admin\/|invitations|Auth\/|memberships\/|admin-invitations\/)/, (c) => c.call(c.method, c.path + (c.query.size ? `?${c.query}` : ""), c.raw)],
];

/** 滑块验证与第三方登录列表是匿名的平台能力，不带令牌。 */
export const ANONYMOUS_SHARED = /^\/Auth\/(captcha-challenge|verify-captcha|external-providers)$/;
const ANONYMOUS_AUTH = /^\/(?:info$|Auth\/(?!me$|logout$)|memberships\/|admin-invitations\/)/;

export async function schoolRequest<T>(client: GatewayClient, slug: string, method: string, target: string, raw: unknown, options: SendOptions = {}): Promise<Envelope<T>> {
  const [path, search = ""] = target.split("?");
  method = method.toUpperCase();
  if (ANONYMOUS_SHARED.test(path)) return client.json<T>(method, target, { ...options, body: raw, auth: false });
  const query = new URLSearchParams(search);
  for (const [verb, pattern, handler] of routes) {
    const match = verb === "*" || verb === method ? pattern.exec(path) : null;
    if (!match) continue;
    return handler({
      method, path, query, raw, options, args: match.slice(1).filter((a) => a !== undefined),
      body: (raw && typeof raw === "object" ? raw : {}) as Record<string, unknown>,
      call: (verb2, path2, body, extra) => client.json(verb2, `/v2/s/${slug}${path2}`, { signal: options.signal, body, ...(ANONYMOUS_AUTH.test(path2) ? { auth: false } : {}), ...extra }),
    }) as Promise<Envelope<T>>;
  }
  throw new Error(`该操作在学校范围内不可用: ${method} ${path}`);
}
