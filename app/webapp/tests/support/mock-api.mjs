// 按 docs/multi-school/m3-api-contract.md 实现的内存接口。只监听本机，全部为合成数据。
import { createServer } from 'node:http';
import { createHash, randomUUID, randomBytes } from 'node:crypto';

const id = () => randomBytes(16).toString('hex');
export const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
class Fail extends Error {
  constructor(status, errorCode, headers = {}) { super(`${status}/${errorCode}`); this.status = status; this.errorCode = errorCode; this.headers = headers; }
}
const fail = (status, code, headers) => { throw new Fail(status, code, headers); };
const now = () => new Date().toISOString();

export class MockApi {
  accounts = new Map(); schools = new Map(); members = new Map(); sessions = new Map(); posts = new Map(); comments = new Map(); reports = new Map();
  notifications = []; files = new Map(); tickets = new Map(); flows = new Map(); invitations = new Map(); transfers = new Map(); appeals = []; audit = [];
  operations = new Map(); idempotency = new Map(); reviews = new Map(); words = [];
  log = []; holds = []; accessLifetime = 1200; failInitialize = false; refreshStatus = 0; providers = [];

  async start() {
    this.server = createServer((req, res) => void this.handle(req, res));
    await new Promise((done) => this.server.listen(0, '127.0.0.1', done));
    this.url = `http://localhost:${this.server.address().port}`;
    return this;
  }
  stop() { this.server.closeAllConnections(); return new Promise((done) => this.server.close(done)); }

  // ---- 数据 ----
  school(slug, options = {}) {
    const school = {
      id: id(), slug, name: slug, description: '', region: '', logoUrl: null, status: 'Active', readPolicy: 'Public', joinPolicy: 'Open', verifiedDomains: [], campusNamespaces: [],
      memberLimit: null, features: { teacherReviews: true, postReviewRequired: false, hotList: true }, provisioningStatus: 'Ready', provisioningStep: null, provisioningError: null,
      templateId: 'campus-v1', templateVersion: 1, policyVersion: 1, version: 1, deliveryPaused: false, requestLimitPerMinute: null, uploadLimitPerDay: null, tags: [], ...options,
    };
    this.schools.set(slug, school);
    return school;
  }
  account(login, password, extra = {}) {
    const account = { id: id(), login, password, identities: [], platformRole: null, ...extra };
    this.accounts.set(login, account);
    return account;
  }
  member(school, account, role = 'Member', name = account.login.split('@')[0]) {
    const member = { id: id(), slug: school.slug, accountId: account.id, name, avatar: '', info: '', role, status: 'Active', joinSource: 'Open', joinedAt: now(), verifiedAt: now(), suspendedAt: null, suspensionReason: null, version: 1 };
    this.members.set(member.id, member);
    return member;
  }
  post(school, author, title, extra = {}) {
    const post = { id: id(), slug: school.slug, authorId: author.id, title, content: `${title} 正文`, images: [], tagId: null, likes: new Set(), dislikes: new Set(), watch: 0, isReview: true, createdAt: now(), updatedAt: now(), rejectionReason: null, ...extra };
    this.posts.set(post.id, post);
    return post;
  }
  file(school, member, postId = null) {
    const file = { id: id(), slug: school.slug, memberId: member.id, postId };
    this.files.set(file.id, file);
    return `/v2/s/${school.slug}/File/${file.id}`;
  }
  current(account) { return [...this.members.values()].find((m) => m.accountId === account.id && m.status !== 'Left'); }

  /** 扣住匹配的请求，返回放行函数。响应在扣住前就已算好，模拟迟到的旧结果。 */
  hold(pattern) {
    const gate = { pattern, waiting: 0 };
    gate.promise = new Promise((resolve) => { gate.release = () => { this.holds.splice(this.holds.indexOf(gate), 1); resolve(); }; });
    this.holds.push(gate);
    return gate;
  }

  // ---- 会话 ----
  issue(kind, account, deviceType, member) {
    const session = { id: id(), kind, accountId: account.id, slug: member?.slug, memberId: member?.id, deviceType, refresh: id(), revoked: false };
    this.sessions.set(session.id, session);
    return this.tokens(session);
  }
  tokens(session) {
    const part = (value) => Buffer.from(JSON.stringify(value)).toString('base64url');
    session.serial = (session.serial ?? 0) + 1;
    return { accessToken: `${part({ alg: 'none' })}.${part({ sid: session.id, n: session.serial, exp: Math.floor(Date.now() / 1000) + this.accessLifetime })}.synthetic`, refreshToken: session.refresh };
  }
  sessionOf(req) {
    const token = /^Bearer (.+)$/.exec(req.headers.authorization ?? '')?.[1];
    if (!token) return null;
    try {
      const claims = JSON.parse(Buffer.from(token.split('.')[1], 'base64url').toString());
      const session = this.sessions.get(claims.sid);
      return session && !session.revoked && claims.exp * 1000 > Date.now() ? session : null;
    } catch { return null; }
  }
  refresh(body, kind, slug) {
    if (this.refreshStatus) fail(this.refreshStatus, 8002);
    const session = [...this.sessions.values()].find((s) => !s.revoked && s.refresh === body.refreshToken);
    if (!session || session.kind !== kind || session.slug !== slug || session.deviceType !== body.deviceType) fail(401, 2004);
    session.refresh = id();
    return this.tokens(session);
  }
  revokeMember(memberId) { for (const s of this.sessions.values()) if (s.memberId === memberId) s.revoked = true; }
  outcome(school, account, deviceType, proven = false) {
    const member = this.current(account);
    if (member?.slug === school.slug) {
      if (member.status === 'Suspended') fail(403, 5103);
      return { status: 'Authenticated', tokens: this.issue('School', account, deviceType, member), memberId: member.id, ticket: null, joinPolicy: null, currentSchool: null };
    }
    if (member) return { status: 'BoundElsewhere', tokens: null, ticket: null, currentSchool: { slug: member.slug, name: this.schools.get(member.slug).name } };
    const ticket = id();
    this.flows.set(ticket, { kind: 'enroll', slug: school.slug, accountId: account.id, proven });
    return { status: 'EnrollmentRequired', tokens: null, ticket, joinPolicy: school.joinPolicy, currentSchool: null };
  }
  flow(kind, data) { const flowId = id(); this.flows.set(flowId, { kind, ...data }); return { flowId }; }
  takeFlow(kind, body, slug) {
    const flow = this.flows.get(body.flowId);
    if (!flow || flow.kind !== kind || flow.slug !== slug || (body.account && flow.login !== body.account) || body.code !== '123456') fail(400, 2008);
    this.flows.delete(body.flowId);
    return flow;
  }

  // ---- HTTP ----
  async handle(req, res) {
    const url = new URL(req.url, this.url);
    const cors = {
      'Access-Control-Allow-Origin': req.headers.origin ?? '*', 'Access-Control-Allow-Headers': 'Authorization, Content-Type, Idempotency-Key, X-Upload-Ticket',
      'Access-Control-Allow-Methods': 'GET, POST, PUT, PATCH, DELETE', 'Access-Control-Expose-Headers': 'Retry-After',
    };
    if (req.method === 'OPTIONS') { res.writeHead(204, cors).end(); return; }
    const chunks = [];
    for await (const chunk of req) chunks.push(chunk);
    const raw = Buffer.concat(chunks);
    const session = this.sessionOf(req);
    const entry = { method: req.method, path: url.pathname, search: url.search, auth: !!req.headers.authorization, tokenSchool: req.headers.authorization ? this.ownerOf(req) : null, idempotencyKey: req.headers['idempotency-key'] ?? null };
    this.log.push(entry);
    let status = 200, headers = {}, body;
    try {
      const json = req.headers['content-type']?.startsWith('application/json') && raw.length ? JSON.parse(raw.toString()) : {};
      const result = this.route(req.method, url, json, session, req, raw);
      if (Buffer.isBuffer(result)) { headers = { 'Content-Type': 'image/png', 'Cache-Control': 'private, no-store', Vary: 'Authorization' }; body = result; }
      else body = this.envelope(200, 0, result ?? null);
    } catch (error) {
      if (!(error instanceof Fail)) console.error(error);
      status = error.status ?? 500;
      headers = error.headers ?? {};
      body = this.envelope(status, error.errorCode ?? 8000, null);
    }
    entry.status = status;
    for (const gate of this.holds.filter((g) => g.pattern.test(`${req.method} ${url.pathname}`))) { gate.waiting++; await gate.promise; }
    res.writeHead(status, { ...cors, 'Content-Type': 'application/json', ...headers }).end(body);
  }
  /** 令牌所属范围，不论是否过期，用于检查是否误发给他校。 */
  ownerOf(req) {
    try {
      const session = this.sessions.get(JSON.parse(Buffer.from(req.headers.authorization.split('.')[1], 'base64url').toString()).sid);
      return session?.slug ?? session?.kind ?? 'unknown';
    } catch { return 'unknown'; }
  }
  envelope(code, errorCode, data) {
    return JSON.stringify({ code, errorCode, errorName: '', message: '', detail: null, data, requestId: randomUUID(), timestamp: now() });
  }

  route(method, url, body, session, req, raw) {
    const path = url.pathname, query = url.searchParams, on = `${method} ${path}`;
    if (on === 'GET /v2/auth/captcha-challenge') return { token: id(), backgroundImage: PNG.toString('base64'), puzzleImage: PNG.toString('base64'), puzzleWidth: 50, puzzleHeight: 50, puzzleY: 40, width: 300, height: 160 };
    if (on === 'POST /v2/auth/verify-captcha') return 'captcha-proof';
    if (on === 'GET /v2/auth/external-providers') return this.providers;
    if (on === 'GET /v2/schools') return [...this.schools.values()].filter((s) => s.status === 'Active').map(this.publicSchool);
    if (path.startsWith('/v2/account')) return this.accountRoute(on.replace('/v2/account', ''), body, session);
    if (path.startsWith('/v2/platform')) return this.platformRoute(method, path.replace('/v2/platform', ''), query, body, session, req);
    const match = /^\/v2\/s\/([^/]+)(\/.*)$/.exec(path);
    if (!match) fail(404, 1101);
    return this.schoolRoute(method, match[1], match[2], query, body, session, req, raw);
  }
  publicSchool = ({ slug, name, description, region, logoUrl, joinPolicy, readPolicy }) => ({ slug, name, description, region, logoUrl, joinPolicy, readPolicy });
  login(body) {
    const account = this.accounts.get(body.account);
    if (!account || account.password !== body.password) fail(401, 2005);
    return account;
  }

  schoolRoute(method, slug, path, query, body, session, req, raw) {
    const school = this.schools.get(slug), on = `${method} ${path}`;
    if (!school || school.status === 'Archived' || (school.status === 'Draft' && !path.startsWith('/admin-invitations/'))) fail(404, 5100);
    if (school.status === 'Suspended') fail(403, 5101);
    let m;
    const own = session?.kind === 'School' && session.slug === slug ? this.members.get(session.memberId) : null;
    const me = own?.status === 'Active' ? own : null;
    const need = () => me ?? (session ? fail(403, 5102) : fail(401, 2000));
    const moderator = () => (['Moderator', 'SchoolAdmin'].includes(need().role) ? me : fail(403, 2100));
    const admin = () => (need().role === 'SchoolAdmin' ? me : fail(403, 2100));
    const isModerator = me && me.role !== 'Member';
    const readable = () => { if (school.readPolicy !== 'Public') need(); };
    const readableObject = () => { if (school.readPolicy !== 'Public' && !me) fail(404, 1101); };
    const paged = (items) => { const page = Number(query.get('page') ?? 1), pageSize = Number(query.get('pageSize') ?? 20); return { items: items.slice((page - 1) * pageSize, page * pageSize), total: items.length, page, pageSize }; };
    const mine = (map) => [...map.values()].filter((item) => item.slug === slug);
    const card = (memberId) => { const a = this.members.get(memberId); return { id: a.id, name: a.name, avatar: a.avatar }; };
    const viewPost = (p) => ({ id: p.id, title: p.title, content: p.content, images: p.images, author: card(p.authorId), tagId: p.tagId, tagName: school.tags.find((t) => t.id === p.tagId)?.name ?? null, likes: p.likes.size, dislikes: p.dislikes.size, watch: p.watch, isReview: p.isReview, createdAt: p.createdAt, updatedAt: p.updatedAt, isLiked: me ? p.likes.has(me.id) : null, isDisliked: me ? p.dislikes.has(me.id) : null, rejectionReason: me && (isModerator || p.authorId === me.id) ? p.rejectionReason : null });
    const viewComment = (c) => ({ id: c.id, postId: c.postId, parentCommentId: c.parentCommentId, content: c.content, images: c.images, author: card(c.authorId), likes: c.likes.size, dislikes: c.dislikes.size, isReview: c.isReview, createdAt: c.createdAt, updatedAt: c.updatedAt, isLiked: me ? c.likes.has(me.id) : null, isDisliked: me ? c.dislikes.has(me.id) : null, rejectionReason: null });
    const visible = (item) => item && item.slug === slug && (item.isReview || (me && (isModerator || item.authorId === me.id)));
    const find = (map, key) => { readableObject(); const item = map.get(key); return visible(item) ? item : fail(404, 4000); };
    const attach = (images, postId, keep = []) => (images ?? keep).map((image) => {
      if (keep.includes(image)) return image;
      const file = this.files.get(image.split('/').pop());
      if (!file || file.slug !== slug || file.memberId !== me.id || file.postId) fail(400, 1001);
      file.postId = postId;
      return `/v2/s/${slug}/File/${file.id}`;
    });
    const notify = (memberId, type, targetId, params) => { if (memberId !== me?.id || type === 4) this.notifications.push({ id: id(), userId: memberId, slug, title: '', content: '', type, targetId, params, isRead: false, createdAt: now() }); };

    if (on === 'GET /info') return { ...this.publicSchool(school), status: school.status, features: school.features };
    if (on === 'POST /Auth/login') return this.outcome(school, this.login(body), body.deviceType);
    if (on === 'POST /Auth/register') { if (body.captchaToken !== 'captcha-proof') fail(400, 2008); return this.flow('register', { slug, login: body.account, password: body.password, name: body.name }); }
    if (on === 'POST /Auth/register/verify') { const flow = this.takeFlow('register', body, slug); const account = this.accounts.get(flow.login) ?? this.account(flow.login, flow.password, { name: flow.name }); return this.outcome(school, account, body.deviceType, true); }
    if (on === 'POST /Auth/send-login-code') { if (body.captchaToken !== 'captcha-proof') fail(400, 2008); return this.flow('login', { slug, login: body.account }); }
    if (on === 'POST /Auth/login-by-code') return this.outcome(school, this.accounts.get(this.takeFlow('login', body, slug).login), body.deviceType, true);
    if (on === 'POST /Auth/exchange') { const flow = this.flows.get(body.code); if (!body.codeVerifier) fail(400, 1001); if (flow?.kind !== 'oauth' || flow.slug !== slug || (flow.challenge && createHash('sha256').update(body.codeVerifier).digest('base64url') !== flow.challenge)) fail(401, 2006); this.flows.delete(body.code); return this.outcome(school, this.accounts.get(flow.login), body.deviceType, true); }
    if (on === 'POST /Auth/refresh') return this.refresh(body, 'School', slug);
    if (on === 'POST /Auth/logout') { need(); session.revoked = true; return null; }
    if (on === 'GET /Auth/me') { need(); return { schoolSlug: slug, memberId: me.id, role: me.role }; }
    if (on === 'POST /memberships/confirm') {
      const flow = this.flows.get(body.ticket);
      if (flow?.kind !== 'enroll' || flow.slug !== slug) fail(400, 2008);
      if (school.joinPolicy === 'Closed') fail(403, 5105);
      if (school.joinPolicy === 'Invite') { const invite = this.invitations.get(body.inviteCode); if (!invite || invite.slug !== slug || invite.purpose !== 'Member' || invite.revokedAt || invite.usedCount >= invite.maxUses) fail(403, 5106); invite.usedCount++; }
      this.flows.delete(body.ticket);
      const account = [...this.accounts.values()].find((a) => a.id === flow.accountId);
      this.member(school, account, 'Member', account.name);
      return this.outcome(school, account, body.deviceType);
    }
    if (on === 'POST /admin-invitations/send-code') return this.flow('admin', { slug, login: body.email, inviteCode: body.inviteCode });
    if (on === 'POST /admin-invitations/accept') {
      const invite = this.invitations.get(body.inviteCode);
      if (!invite || invite.slug !== slug || invite.purpose !== 'SchoolAdmin' || invite.recipient !== body.email || invite.usedCount) fail(403, 5106);
      this.takeFlow('admin', { ...body, account: body.email }, slug);
      const account = this.accounts.get(body.email) ?? this.account(body.email, body.password ?? fail(400, 1003), { name: body.name });
      if (this.current(account)) fail(409, 5104);
      invite.usedCount++;
      return { memberId: this.member(school, account, 'SchoolAdmin', body.name).id, role: 'SchoolAdmin', schoolStatus: school.status };
    }

    // 内容
    const byTime = (a, b) => b.createdAt.localeCompare(a.createdAt);
    if (on === 'GET /Post') { readable(); return paged(mine(this.posts).filter((p) => p.isReview && (!query.get('tagId') || p.tagId === query.get('tagId'))).sort(byTime).map(viewPost)); }
    if (on === 'GET /Post/search') { readable(); return paged(mine(this.posts).filter((p) => p.isReview && query.get('keyword') && p.title.includes(query.get('keyword'))).map(viewPost)); }
    if (on === 'GET /Post/hot') { if (!school.features.hotList) fail(404, 5111); readable(); return mine(this.posts).filter((p) => p.isReview).map(viewPost); }
    if (on === 'GET /Post/pending') { moderator(); return paged(mine(this.posts).filter((p) => !p.isReview).map(viewPost)); }
    if (on === 'GET /Post/mine') { need(); return paged(mine(this.posts).filter((p) => p.authorId === me.id).map(viewPost)); }
    if (on === 'POST /Post') {
      need();
      if (!body.title || body.title.length > 128 || (body.images?.length ?? 0) > 9) fail(400, 1003);
      const post = this.post(school, me, body.title, { content: body.content, tagId: body.tagId ?? null, isReview: !school.features.postReviewRequired });
      post.images = attach(body.images, post.id);
      return viewPost(post);
    }
    if ((m = /^\/(Post|Comment)\/([^/]+)\/(like|dislike)$/.exec(path)) && method === 'POST') {
      need();
      const item = find(m[1] === 'Post' ? this.posts : this.comments, m[2]);
      const [a, b] = m[3] === 'like' ? [item.likes, item.dislikes] : [item.dislikes, item.likes];
      if (!a.delete(me.id)) { a.add(me.id); b.delete(me.id); }
      return { isLiked: item.likes.has(me.id), isDisliked: item.dislikes.has(me.id), likeCount: item.likes.size, dislikeCount: item.dislikes.size };
    }
    if ((m = /^\/(Post|Comment)\/([^/]+)\/review$/.exec(path)) && method === 'PUT') {
      moderator();
      const item = find(m[1] === 'Post' ? this.posts : this.comments, m[2]);
      item.isReview = body.approved;
      item.rejectionReason = body.approved ? null : body.reason;
      notify(item.authorId, 4, m[1] === 'Post' ? item.id : item.postId, { $type: 'review', entityType: m[1].toLowerCase(), name: item.title ?? item.content, approved: body.approved, reason: body.reason ?? null });
      if (body.approved && m[1] === 'Comment') this.announce(item, notify);
      return m[1] === 'Post' ? viewPost(item) : viewComment(item);
    }
    if ((m = /^\/Post\/([^/]+)\/tag$/.exec(path)) && method === 'PUT') { moderator(); const post = find(this.posts, m[1]); post.tagId = body.tagId; return viewPost(post); }
    if ((m = /^\/Post\/([^/]+)\/comments$/.exec(path))) { const post = find(this.posts, m[1]); return mine(this.comments).filter((c) => c.postId === post.id && visible(c)).map(viewComment); }
    if ((m = /^\/Post\/([^/]+)$/.exec(path))) {
      const post = find(this.posts, m[1]);
      if (method === 'GET') { if (post.isReview) post.watch++; return viewPost(post); }
      need();
      if (method === 'DELETE') { if (post.authorId !== me.id && !isModerator) fail(403, 2102); this.posts.delete(post.id); return null; }
      if (post.authorId !== me.id) fail(403, 2101);
      Object.assign(post, { title: body.title, content: body.content, tagId: body.tagId ?? null, images: attach(body.images, post.id, post.images), updatedAt: now(), isReview: !school.features.postReviewRequired });
      return viewPost(post);
    }
    if (on === 'GET /Comment/pending') { moderator(); return paged(mine(this.comments).filter((c) => !c.isReview).map(viewComment)); }
    if (on === 'POST /Comment') {
      need();
      const post = find(this.posts, body.postId);
      const comment = { id: id(), slug, postId: post.id, parentCommentId: body.parentCommentId ?? null, authorId: me.id, content: body.content, images: [], likes: new Set(), dislikes: new Set(), isReview: !this.reviewComments, createdAt: now(), updatedAt: now() };
      comment.images = attach(body.images, post.id);
      this.comments.set(comment.id, comment);
      if (comment.isReview) this.announce(comment, notify);
      return viewComment(comment);
    }
    if ((m = /^\/Comment\/([^/]+)$/.exec(path))) {
      const comment = find(this.comments, m[1]);
      if (method === 'GET') return viewComment(comment);
      need();
      if (method === 'DELETE') { if (comment.authorId !== me.id && !isModerator) fail(403, 2104); this.comments.delete(comment.id); return null; }
      if (comment.authorId !== me.id) fail(403, 2103);
      Object.assign(comment, { content: body.content, images: attach(body.images, comment.postId, comment.images), updatedAt: now() });
      return viewComment(comment);
    }

    // 成员、通知、举报、评价
    if (on === 'PUT /members/me') { need(); if (body.name != null) me.name = body.name; if (body.info != null) me.info = body.info; if (body.avatar === '') me.avatar = ''; else if (body.avatar) [me.avatar] = attach([body.avatar], `avatar:${me.id}`); return this.profile(me, me); }
    if (on === 'GET /members/me/blocks') { need(); return paged([]); }
    if ((m = /^\/members\/([^/]+)(?:\/(posts|followers|following))?$/.exec(path)) && method === 'GET') {
      readableObject();
      const member = this.members.get(m[1]);
      if (member?.slug !== slug) fail(404, 3000);
      if (!m[2]) return this.profile(member, me);
      if (m[2] !== 'posts') { need(); return paged([]); }
      return paged(mine(this.posts).filter((p) => p.isReview && p.authorId === member.id).map(viewPost));
    }
    if (on === 'GET /PostTag') { readable(); return school.tags.filter((t) => t.isActive); }
    if (on === 'GET /PostTag/all') { moderator(); return school.tags; }
    if (on === 'POST /PostTag') { admin(); const tag = { id: id(), name: body.name, isActive: body.isActive }; school.tags.push(tag); return tag; }
    if (on === 'GET /Notification') { need(); return paged(this.notifications.filter((n) => n.userId === me.id).reverse()); }
    if (on === 'GET /Notification/unread-count') { need(); return this.notifications.filter((n) => n.userId === me.id && !n.isRead).length; }
    if (on === 'POST /Notification/read') { need(); const own = this.notifications.filter((n) => n.userId === me.id && body.ids.includes(n.id)); if (own.length !== body.ids.length) fail(404, 4300); own.forEach((n) => { n.isRead = true; }); return own.length; }
    if (on === 'POST /Notification/read-all') { need(); this.notifications.filter((n) => n.userId === me.id).forEach((n) => { n.isRead = true; }); return 1; }
    if (on === 'GET /Notification/settings') { need(); return { enableEmailNotifications: true, enableHotListPush: true, enableCommentReplyPush: true }; }
    if (on === 'POST /Report') {
      need();
      const target = body.targetType === 0 ? find(this.posts, body.targetId) : body.targetType === 1 ? find(this.comments, body.targetId) : this.members.get(body.targetId);
      if ((target.authorId ?? target.id) === me.id) fail(400, 4202);
      if (mine(this.reports).some((r) => r.targetId === body.targetId && r.reporterUserId === me.id)) fail(409, 4201);
      const report = { id: id(), slug, ...body, targetSummary: target.title ?? target.content ?? target.name, reporterUserId: me.id, reporterName: me.name, status: 0, resolutionNote: null, createdAt: now() };
      this.reports.set(report.id, report);
      return report;
    }
    if (on === 'GET /Report') { moderator(); return paged(mine(this.reports).filter((r) => query.get('status') === null || r.status === Number(query.get('status')))); }
    if ((m = /^\/Report\/([^/]+)\/status$/.exec(path)) && method === 'PUT') { moderator(); const report = this.reports.get(m[1]); if (report?.slug !== slug) fail(404, 4200); if (report.status) fail(400, 1103); Object.assign(report, body); return report; }
    if (path.startsWith('/TeacherComment')) {
      if (!school.features.teacherReviews) fail(404, 5111);
      if (slug !== 'xauat') need();
      if (on === 'GET /TeacherComment/pending') { moderator(); return paged([]); }
      if (/^\/TeacherComment\/(mine|member)/.test(path)) return [];
      return paged([]);
    }
    if (on === 'GET /admin/statistics') { admin(); const all = mine(this.members); return { activeMembers: all.filter((x) => x.status === 'Active').length, suspendedMembers: all.filter((x) => x.status === 'Suspended').length, posts: mine(this.posts).length, pendingPosts: mine(this.posts).filter((p) => !p.isReview).length, pendingComments: 0, pendingReports: mine(this.reports).filter((r) => !r.status).length }; }
    if (on === 'GET /admin/members') { admin(); return mine(this.members).map(({ accountId: _, slug: __, info: ___, ...rest }) => rest); }
    if ((m = /^\/admin\/members\/([^/]+)\/(role|status)$/.exec(path)) && method === 'PUT') {
      admin();
      const target = this.members.get(m[1]);
      if (target?.slug !== slug) fail(404, 3000);
      const admins = mine(this.members).filter((x) => x.role === 'SchoolAdmin' && x.status === 'Active');
      if (admins.length === 1 && admins[0] === target && (m[2] === 'role' ? body.role !== 'SchoolAdmin' : body.suspended)) fail(409, 5109);
      if (m[2] === 'role') target.role = body.role;
      else Object.assign(target, { status: body.suspended ? 'Suspended' : 'Active', suspensionReason: body.suspended ? body.reason : null });
      if (m[2] === 'role' || body.suspended) this.revokeMember(target.id);
      return target;
    }
    if (on === 'GET /admin/sensitive-words') { moderator(); return []; }
    if (on === 'GET /invitations') { admin(); return mine(this.invitations).filter((i) => i.purpose === 'Member').map(this.invitationView); }
    if (on === 'POST /invitations') { admin(); const code = id(); return { code, invitation: this.invitationView(this.invite(school, 'Member', code, body.recipient ?? null, body.maxUses)) }; }

    // 文件
    if (on === 'POST /File/upload/ticket') { need(); const ticket = id(); this.tickets.set(ticket, me.id); return { ticket, expiresIn: 600, maxFiles: 9 }; }
    if (on === 'POST /File/upload') {
      need();
      const ticket = req.headers['x-upload-ticket'];
      if (this.tickets.get(ticket) !== me.id || query.size) fail(403, 1105);
      const count = raw.toString('latin1').split('name="file"').length - 1;
      if (!count) fail(400, 6001);
      this.tickets.delete(ticket);
      return Array.from({ length: count }, () => { const file = this.file(school, me); return { id: file.split('/').pop(), url: file, thumbnailUrl: `${file}?variant=thumbnail`, contentType: 'image/webp', size: PNG.length, expiresAt: now() }; });
    }
    if ((m = /^\/File\/([^/]+)$/.exec(path)) && method === 'GET') {
      const file = this.files.get(m[1]);
      if (file?.slug !== slug || (school.readPolicy !== 'Public' && !me)) fail(404, 6000);
      return PNG;
    }
    fail(404, 1101);
  }
  profile(member, viewer) {
    const base = { id: member.id, name: member.name, avatar: member.avatar };
    if (!viewer) return base;
    return { ...base, info: member.info, role: member.role, joinedAt: member.joinedAt, postCount: 0, followerCount: 0, followingCount: 0, ...(viewer.id === member.id ? {} : { isFollowing: false, isFollowedBy: false, isBlocked: false }) };
  }
  announce(comment, notify) {
    const post = this.posts.get(comment.postId), parent = this.comments.get(comment.parentCommentId);
    const params = { commenterName: this.members.get(comment.authorId).name, bodySnippet: comment.content.slice(0, 40) };
    if (parent) { if (parent.authorId !== comment.authorId) notify(parent.authorId, 0, post.id, { $type: 'commentReply', ...params }); }
    else if (post.authorId !== comment.authorId) notify(post.authorId, 1, post.id, { $type: 'postReply', ...params });
  }
  invite(school, purpose, code, recipient, maxUses = 1) {
    const invitation = { id: id(), slug: school.slug, code, purpose, recipient, maxUses, usedCount: 0, createdAt: now(), expiresAt: new Date(Date.now() + 86_400_000).toISOString(), revokedAt: null };
    this.invitations.set(code, invitation);
    return invitation;
  }
  invitationView = ({ id: key, purpose, recipient, maxUses, usedCount, createdAt, expiresAt, revokedAt }) => ({ id: key, purpose, hasRecipient: !!recipient, maxUses, usedCount, createdAt, expiresAt, revokedAt });

  accountRoute(on, body, session) {
    if (on === 'POST /login') return this.issue('Account', this.login(body), body.deviceType);
    if (on === 'POST /refresh') return this.refresh(body, 'Account', undefined);
    if (on === 'POST /password/forgot') return this.flow('reset', { login: body.account });
    if (on === 'POST /password/reset') { const flow = this.takeFlow('reset', body, undefined); const account = this.accounts.get(flow.login); account.password = body.newPassword; for (const s of this.sessions.values()) if (s.accountId === account.id) s.revoked = true; return null; }
    if (!session || session.kind === 'Platform') fail(401, 2000);
    const account = [...this.accounts.values()].find((a) => a.id === session.accountId), member = this.current(account);
    if (on === 'POST /logout') { session.revoked = true; return null; }
    if (on === 'PUT /password') {
      if (body.oldPassword !== account.password) fail(400, 3005);
      const next = String(body.newPassword ?? '');
      if (!/^(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9]).{6,128}$/.test(next)) fail(400, 1003);
      account.password = next;
      for (const other of this.sessions.values()) if (other.accountId === account.id && other !== session) other.revoked = true;
      return null;
    }
    if (on === 'POST /contact/send-code') return this.flow('contact', { login: body.contact });
    if (on === 'POST /contact') {
      this.takeFlow('contact', { ...body, account: body.contact }, undefined);
      if (body.contact.includes('@')) account.email = body.contact;
      else account.phone = body.contact;
      return null;
    }
    if (on === 'GET ') {
      const login = account.email ?? account.login;
      const at = login.indexOf('@');
      const maskedEmail = at > 0 ? `${login.slice(0, Math.min(2, at - 1))}****${login.slice(at)}` : null;
      return {
        currentSchool: member ? { slug: member.slug, name: this.schools.get(member.slug).name } : null,
        memberStatus: member?.status ?? null,
        identities: account.identities,
        maskedEmail,
        maskedPhone: account.phone ? account.phone.slice(0, 3) + '****' + account.phone.slice(-4) : null,
      };
    }
    if (on === 'POST /identities/bind') {
      if (!/^[\w-]{43}$/.test(body.codeChallenge ?? '')) fail(400, 1001);
      const intent = id();
      this.flows.set(intent, { kind: 'bind', accountId: account.id, sessionId: session.id, provider: body.provider, returnUrl: body.returnUrl, challenge: body.codeChallenge });
      return `/v2/auth/external-bind?intent=${intent}`;
    }
    if (on === 'POST /identities/bind/confirm') {
      const flow = this.flows.get(body.code);
      if (flow?.kind !== 'bind-result' || flow.sessionId !== session.id) fail(400, 2006);
      this.flows.delete(body.code);
      if (createHash('sha256').update(body.codeVerifier ?? '').digest('base64url') !== flow.challenge) fail(400, 2006);
      account.identities.push(flow.provider);
      return null;
    }
    if (on === 'GET /transfers') return [...this.transfers.values()].filter((t) => t.accountId === account.id);
    if (on === 'GET /appeals') return this.appeals.filter((a) => a.accountId === account.id);
    if (on === 'POST /appeals') { const appeal = { id: id(), accountId: account.id, schoolId: this.schools.get(body.schoolSlug).id, memberId: member?.id, ...body, status: 'Pending', decisionReason: null, createdAt: now() }; this.appeals.push(appeal); return appeal; }
    if (on === 'POST /transfers') {
      if (!body.confirmed || !member) fail(400, 1003);
      const target = this.schools.get(body.targetSlug);
      if (!target) fail(404, 5100);
      const transfer = { id: id(), accountId: account.id, sourceSchoolId: this.schools.get(member.slug).id, sourceMemberId: member.id, sourceSuspended: member.status === 'Suspended', targetSchoolId: target.id, targetMemberId: null, status: 'Pending', reason: body.reason, decisionReason: null, createdAt: now(), expiresAt: null, decidedAt: null };
      this.transfers.set(transfer.id, transfer);
      return transfer;
    }
    const cancel = /^POST \/transfers\/([^/]+)\/cancel$/.exec(on);
    if (cancel) { const t = this.transfers.get(cancel[1]); if (t.status !== 'Pending') fail(409, 5108); t.status = 'Cancelled'; return t; }
    fail(404, 1101);
  }

  platformView(s) {
    const members = [...this.members.values()].filter((m) => m.slug === s.slug && m.status === 'Active');
    const missingRequirements = [...(s.provisioningStatus === 'Ready' ? [] : ['初始化未完成']), ...(members.some((m) => m.role === 'SchoolAdmin') ? [] : ['缺少校管理员'])];
    const { tags: _, ...rest } = s;
    return { ...rest, memberCount: members.length, postCount: 0, adminCount: members.filter((m) => m.role === 'SchoolAdmin').length, missingRequirements };
  }
  platformRoute(method, path, query, body, session, req) {
    const on = `${method} ${path}`;
    if (on === 'POST /auth/login') { const account = this.login(body); if (!account.platformRole) fail(403, 2100); return this.issue('Platform', account, body.deviceType); }
    if (on === 'POST /auth/refresh') return this.refresh(body, 'Platform', undefined);
    if (session?.kind !== 'Platform') fail(session ? 403 : 401, session ? 2100 : 2000);
    const role = [...this.accounts.values()].find((a) => a.id === session.accountId).platformRole;
    if (on === 'POST /auth/logout') { session.revoked = true; return null; }
    if (on === 'GET /audit') return this.audit;
    if (role !== 'PlatformAdmin') fail(403, 2100);
    if (path === '/logs') return { data: [], totalCount: 0, pageIndex: 1, pageSize: 10, totalPages: 0 };
    if (path === '/logs/statistics') return { totalCount: 0, levelCounts: {} };
    if (path === '/logs/distribution') return [];
    if (method === 'POST' && path === '/logs/cleanup') return {};
    if (path === '/ip-blacklist/stats') return { totalIps: 0, totalCidrRanges: 0, cacheHits: 0, cacheMisses: 0, blacklistHits: 0, lastRefreshTime: now() };
    if (/^\/ip-blacklist\/(add|remove|refresh)$/.test(path)) return 'ok';
    if (path.startsWith('/ip-blacklist/check/')) return { ip: path.split('/').pop(), isBlacklisted: false, checkTime: now() };
    if (path === '/cache/clean') return 'cache cleared';
    const key = req.headers['idempotency-key'];
    const command = (action) => {
      if (!key) fail(400, 1003);
      const signature = `${on}:${JSON.stringify(body)}`, done = this.idempotency.get(key);
      if (done) return done.signature === signature ? done.result : fail(409, 5107);
      const result = action();
      this.idempotency.set(key, { signature, result });
      this.audit.unshift({ id: id(), operationId: key, schoolId: null, actorAccountId: session.accountId, actorMemberId: null, action: on.replace(/[0-9a-f]{32}/, '{id}'), targetType: 'School', targetId: result?.id ?? '', beforeState: null, afterState: null, result: 'Succeeded', reason: body.reason ?? null, requestId: id(), createdAt: now() });
      return result;
    };
    if (on === 'GET /schools') return [...this.schools.values()].filter((s) => !query.get('status') || s.status === query.get('status')).map((s) => this.platformView(s)).slice(0, Number(query.get('pageSize') ?? 20));
    if (on === 'POST /schools') return command(() => { if (this.schools.has(body.slug)) fail(409, 5107); return this.platformView(this.school(body.slug, { name: body.name, readPolicy: body.readPolicy, joinPolicy: body.joinPolicy, status: 'Draft', provisioningStatus: 'Pending', features: { teacherReviews: false, postReviewRequired: true, hotList: false } })); });
    if (on === 'GET /transfers') return [...this.transfers.values()].filter((t) => !query.get('status') || t.status === query.get('status'));
    if (on === 'GET /appeals') return this.appeals.filter((a) => !query.get('status') || a.status === query.get('status'));
    let m = /^\/transfers\/([^/]+)\/(approve|reject)$/.exec(path);
    if (m) {
      const t = this.transfers.get(m[1]);
      if (t?.status !== 'Pending') fail(409, 5108);
      if (m[2] === 'approve' && t.sourceSuspended && !body.reviewedSanction) fail(409, 5110);
      Object.assign(t, { status: m[2] === 'approve' ? 'Approved' : 'Rejected', decisionReason: body.reason });
      if (m[2] === 'approve') {
        const source = this.members.get(t.sourceMemberId), target = [...this.schools.values()].find((s) => s.id === t.targetSchoolId), account = [...this.accounts.values()].find((a) => a.id === t.accountId);
        source.status = 'Left';
        for (const s of this.sessions.values()) if (s.accountId === account.id) s.revoked = true;
        t.targetMemberId = this.member(target, account, 'Member', source.name).id;
      }
      return t;
    }
    m = /^\/schools\/([^/]+)(?:\/(.+))?$/.exec(path);
    const school = m && [...this.schools.values()].find((s) => s.id === m[1]);
    if (!school) fail(404, 5100);
    if (!m[2] && method === 'GET') return this.platformView(school);
    const versioned = (change) => command(() => { if (body.expectedVersion !== school.version) fail(409, 5107); change(); school.version++; return this.platformView(school); });
    if (!m[2]) return versioned(() => { const { expectedVersion: _, teacherReviewEnabled, postReviewRequired, hotListEnabled, ...rest } = body; Object.assign(school, rest, { features: { teacherReviews: teacherReviewEnabled, postReviewRequired, hotList: hotListEnabled } }); });
    if (m[2] === 'status-report') return { operations: { schoolId: school.id, slug: school.slug, status: school.status, deliveryPaused: school.deliveryPaused, membersJoinedLastDay: 0, postsLastDay: 0, pendingReviews: 0, events: {}, oldestPendingEventAt: null, failedByType: {} }, alerts: [] };
    if (m[2] === 'audit') return this.audit;
    if (m[2] === 'initialize') return command(() => {
      if (body.expectedVersion !== school.version) fail(409, 5107);
      const failed = this.failInitialize;
      this.failInitialize = false;
      school.version++;
      Object.assign(school, failed ? { provisioningStatus: 'Failed', provisioningStep: 'tags', provisioningError: '写入默认标签失败' } : { provisioningStatus: 'Ready', provisioningStep: null, provisioningError: null, tags: [{ id: id(), name: '闲置', isActive: true }] });
      return { operationId: id(), schoolId: school.id, templateId: body.template, templateVersion: 1, status: school.provisioningStatus, step: null, error: null, createdAt: now(), updatedAt: now() };
    });
    if (m[2] === 'admin-invitations') return command(() => { this.lastAdminCode = id(); return this.invitationView(this.invite(school, 'SchoolAdmin', this.lastAdminCode, body.email)); });
    if (m[2] === 'delivery/pause' || m[2] === 'delivery/resume') return versioned(() => { school.deliveryPaused = m[2].endsWith('pause'); });
    const next = { pilot: ['Draft', 'Pilot'], activate: ['Pilot', 'Active'], suspend: ['Pilot|Active', 'Suspended'], resume: ['Suspended', 'Active'], archive: ['Suspended', 'Archived'] }[m[2]];
    if (next) return versioned(() => { if (!next[0].split('|').includes(school.status)) fail(409, 5108); if (['pilot', 'activate'].includes(m[2]) && this.platformView(school).missingRequirements.length) fail(409, 5110); school.status = next[1]; if (m[2] === 'suspend') for (const s of this.sessions.values()) if (s.slug === school.slug) s.revoked = true; });
    fail(404, 1101);
  }
}
