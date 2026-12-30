// 会话隔离核心：真实源码对照本机内存接口（真实 HTTP），不依赖浏览器。
import assert from 'node:assert/strict';
import { after, before, beforeEach, test } from 'node:test';
import { ScopedClient } from '../src/multischool/client.ts';
import { CommandKeys } from '../src/multischool/commands.ts';
import { schoolRequest, toTree } from '../src/multischool/gateway.ts';
import { classifyImage, PrivateImages } from '../src/multischool/images.ts';
import { resolveLocation, safeInternalPath } from '../src/multischool/scope.ts';
import { draftKey, SessionStore } from '../src/multischool/sessions.ts';
import { MockApi } from './support/mock-api.mjs';

class MemoryStorage {
  map = new Map();
  get length() { return this.map.size; }
  key(i) { return [...this.map.keys()][i] ?? null; }
  getItem(k) { return this.map.get(k) ?? null; }
  setItem(k, v) { this.map.set(k, String(v)); }
  removeItem(k) { this.map.delete(k); }
}

let api, a, b, alice, bob, aliceMember, bobMember;
before(async () => { api = await new MockApi().start(); });
after(() => api.stop());
beforeEach(() => {
  for (const name of ['accounts', 'schools', 'members', 'sessions', 'posts', 'comments', 'files', 'tickets']) api[name].clear();
  Object.assign(api, { log: [], holds: [], accessLifetime: 1200, refreshStatus: 0, notifications: [] });
  a = api.school('xauat');
  b = api.school('beta');
  alice = api.account('alice@a.test', 'Passw0rd');
  bob = api.account('bob@b.test', 'Passw0rd');
  aliceMember = api.member(a, alice);
  bobMember = api.member(b, bob);
});

const locks = () => {
  const tails = new Map();
  return (name, action) => {
    const run = (tails.get(name) ?? Promise.resolve()).then(action, action);
    tails.set(name, run.catch(() => undefined));
    return run;
  };
};

function tab(scope, storage = new MemoryStorage(), lock = locks()) {
  const sessions = new SessionStore(storage);
  const state = { ended: 0 };
  const client = new ScopedClient({
    baseUrl: api.url, scope, sessions, lock, fetch: (...args) => fetch(...args), onSessionEnded: () => { state.ended++; client.invalidate(); },
    describe: (errorCode) => ({ errorCode, message: String(errorCode) }),
  });
  const call = (method, path, body, options) => schoolRequest(client, scope.slug, method, path, body, options);
  const login = async (account) => {
    const { data } = await call('POST', '/Auth/login', { account: account.login, password: 'Passw0rd', deviceType: 'Web' });
    client.invalidate();
    return sessions.start(scope, { access: data.tokens.accessToken, refresh: data.tokens.refreshToken }, data.memberId);
  };
  return { client, sessions, storage, state, call, login, scope };
}
const school = (slug) => ({ kind: 'school', slug });
const stale = { name: 'AbortError' };

test('V34 旧地址只解析到西建大，学校只由路径决定', () => {
  assert.equal(resolveLocation('/post/p1', '?x=1', '#c').redirect, '/s/xauat/post/p1?x=1#c');
  assert.equal(resolveLocation('/post/p1', '', '', 'beta').redirect, '/s/xauat/post/p1', '上次浏览的学校不得改变旧深链');
  assert.equal(resolveLocation('/', '', '', 'beta').redirect, '/s/beta/');
  assert.equal(resolveLocation('/', '', '', '../evil').redirect, '/s/xauat/');
  assert.deepEqual(resolveLocation('/s/beta/post/1'), { scope: school('beta'), basename: '/s/beta' });
  assert.equal(resolveLocation('/s/Bad_Slug/post/1').scope.kind, 'directory');
  assert.equal(resolveLocation('/platformer').scope.kind, 'school');
  assert.equal(resolveLocation('/platform/schools').scope.kind, 'platform');
  assert.equal(resolveLocation('/admin/logs').redirect, '/platform/logs');
});

test('V33 落地地址只接受本站相对路径', () => {
  for (const bad of ['https://evil.test', '//evil.test', '/\\evil.test', '', null]) assert.equal(safeInternalPath(bad), '/');
  assert.equal(safeInternalPath('/post/1?x=2'), '/post/1?x=2');
});

test('V34 旧会话移入西建大并在首次刷新时换发，旧键与资料缓存清除', async () => {
  const storage = new MemoryStorage();
  const tokens = api.issue('School', alice, 'Web', aliceMember);
  storage.setItem('accessToken', '');
  storage.setItem('refreshToken', tokens.refreshToken);
  storage.setItem('authUser', '{"email":"alice@a.test"}');
  const t = tab(school('xauat'), storage);
  t.sessions.migrateLegacy();
  assert.deepEqual(['accessToken', 'refreshToken', 'authUser'].map((k) => storage.getItem(k)), [null, null, null]);
  assert.equal((await t.call('GET', '/User/profile')).data.id, aliceMember.id);
  assert.equal(api.log[0].path, '/v2/s/xauat/Auth/refresh');
  assert.equal(tab(school('beta'), storage).client.session, null, '旧会话不得出现在其他学校');
});

test('V32 一校的客户端读不到也发不出他校令牌', async () => {
  const storage = new MemoryStorage();
  await tab(school('xauat'), storage).login(alice);
  const visitor = tab(school('beta'), storage);
  api.post(b, bobMember, '乙校帖子');
  api.log.length = 0;
  assert.equal((await visitor.call('GET', '/Post?PageIndex=1&PageSize=10')).data.items[0].title, '乙校帖子');
  assert.equal(api.log[0].auth, false);
  await assert.rejects(visitor.client.json('GET', '/v2/s/xauat/Post'), /跨范围/);
  await assert.rejects(visitor.client.json('GET', '/v2/platform/schools'), /跨范围/);
  const account = tab({ kind: 'account' }, storage);
  await assert.rejects(account.client.json('GET', '/v2/s/xauat/Post'), /跨范围/);
  assert.equal(account.client.session, null);
  assert.equal(api.log.length, 1);
});

test('V32 换号后迟到的旧响应被丢弃，不影响新账号', async () => {
  const carol = api.account('carol@a.test', 'Passw0rd');
  const carolMember = api.member(a, carol);
  const t = tab(school('xauat'));
  await t.login(alice);
  const gate = api.hold(/GET \/v2\/s\/xauat\/Post$/);
  const late = t.call('GET', '/Post');
  const rejected = assert.rejects(late, stale);
  while (!gate.waiting) await new Promise((r) => setTimeout(r, 5));
  await t.login(carol);
  gate.release();
  await rejected;
  assert.equal((await t.call('GET', '/User/profile')).data.id, carolMember.id);
});

test('V32 另一标签页换号后，本页在途请求的结果同样作废', async () => {
  const storage = new MemoryStorage(), lock = locks();
  const one = tab(school('xauat'), storage, lock), two = tab(school('xauat'), storage, lock);
  await one.login(alice);
  const gate = api.hold(/GET \/v2\/s\/xauat\/Post$/);
  const rejected = assert.rejects(one.call('GET', '/Post'), stale);
  while (!gate.waiting) await new Promise((r) => setTimeout(r, 5));
  two.sessions.clear(two.scope);
  gate.release();
  await rejected;
});

test('V32 并发刷新在同一页与跨标签页都只发生一次，且设备与学校不变', async () => {
  const storage = new MemoryStorage(), lock = locks();
  const one = tab(school('xauat'), storage, lock), two = tab(school('xauat'), storage, lock);
  api.accessLifetime = 5;
  const first = await one.login(alice);
  api.accessLifetime = 1200;
  api.log.length = 0;
  await Promise.all([one, two].flatMap((t) => [t.call('GET', '/Post'), t.call('GET', '/PostTag'), t.call('GET', '/User/profile')]));
  const refreshes = api.log.filter((r) => r.path.endsWith('/refresh'));
  assert.deepEqual(refreshes.map((r) => r.path), ['/v2/s/xauat/Auth/refresh']);
  assert.equal(one.client.session.epoch, first.epoch, '刷新不改变登录代次');
  assert.equal(api.log.filter((r) => r.status >= 400).length, 0);
});

test('V32 刷新遇到故障或断网时保留会话，被明确拒绝时才清除', async () => {
  const t = tab(school('xauat'));
  api.accessLifetime = 5;
  await t.login(alice);
  api.accessLifetime = 1200;
  api.refreshStatus = 503;
  await assert.rejects(t.call('GET', '/User/profile'), { status: 503 });
  assert.ok(t.client.session);
  assert.equal(t.state.ended, 0);
  api.refreshStatus = 0;
  for (const s of api.sessions.values()) s.revoked = true;
  await t.call('GET', '/Post').catch(() => undefined);
  assert.equal(t.client.session, null);
  assert.equal(t.state.ended, 1);
});

test('V32 会话被撤销后对象返回 404 时确认身份，不把失效误报为内容不存在', async () => {
  const t = tab(school('xauat'));
  const post = api.post(a, aliceMember, '待审', { isReview: false });
  await t.login(alice);
  assert.equal((await t.call('GET', `/Post/${post.id}`)).data.title, '待审');
  await assert.rejects(t.call('GET', '/Post/none'), { status: 404 });
  assert.ok(t.client.session, '普通 404 不影响会话');
  api.revokeMember(aliceMember.id);
  await assert.rejects(t.call('GET', `/Post/${post.id}`), (e) => e.status === 404 || e.name === 'AbortError');
  assert.equal(t.client.session, null);
});

test('V34 请求与响应按合同转换，未登记的旧路径被拒绝', async () => {
  const t = tab(school('beta'));
  await t.login(bob);
  api.log.length = 0;
  const key = (await t.call('POST', '/File/upload/key')).data.key;
  const form = new FormData();
  form.append('file', new Blob([new Uint8Array([1])], { type: 'image/png' }), 'a.png');
  const images = (await t.call('POST', `/File/upload/stream?key=${key}`, form)).data;
  assert.match(images[0], /^\/v2\/s\/beta\/File\//);
  assert.ok(api.log.every((r) => !r.search), '凭证不得进入地址');
  const post = (await t.call('POST', '/Post', { title: '标题', content: '内容', images, uploadKey: key, userId: 'ignored', tagId: '' })).data;
  assert.equal(post.userId, bobMember.id);
  const root = (await t.call('POST', '/Comment', { postId: post.id, content: '一' })).data;
  await t.call('POST', `/Comment/${root.id}/reply`, { postId: post.id, content: '二' });
  const tree = (await t.call('GET', `/Post/${post.id}/comments/recent`)).data;
  assert.equal(tree.length, 1);
  assert.equal(tree[0].repliedComments[0].content, '二');
  const page = (await t.call('GET', '/Post?PageIndex=1&PageSize=1')).data;
  assert.deepEqual([page.totalCount, page.pageIndex, page.hasNextPage], [1, 1, false]);
  await t.call('PUT', '/User/profile', { info: '保留简介' });
  assert.equal((await t.call('PUT', '/User/profile', { name: '新昵称' })).data.info, '保留简介');
  for (const path of ['/Auth/captcha-challenge', '/Auth/external-providers', '/Auth/verify-captcha', '/User/search', '/Admin/overview', '/Logs', '/IpBlacklist/stats', '/clean', '/User/push-token'])
    await assert.rejects(async () => t.call('GET', path), /不可用/);
  assert.ok(api.log.every((r) => r.path.startsWith('/v2/s/beta/')));
});

test('回复的父评论不可见时仍显示为顶层', () => {
  const base = { postId: 'p', images: [], author: { id: 'm', name: 'n', avatar: '' }, likes: 0, dislikes: 0, isReview: true, createdAt: '2026-01-01T00:00:00', updatedAt: '2026-01-01T00:00:00' };
  assert.equal(toTree([{ ...base, id: 'c', parentCommentId: 'gone', content: 'x' }], 'recent').length, 1);
});

test('V32 草稿按学校与成员分键，登出只清除本人草稿', () => {
  const storage = new MemoryStorage(), sessions = new SessionStore(storage);
  storage.setItem(draftKey('xauat', 'm1', 'post-title'), 'A');
  storage.setItem(draftKey('beta', 'm1', 'post-title'), 'B');
  storage.setItem(draftKey('xauat', 'm2', 'post-title'), 'C');
  sessions.clearDrafts('xauat', 'm1');
  assert.deepEqual([...storage.map.values()], ['B', 'C']);
});

test('V32 私有图片只属于当前学校，且从不直接作为地址', () => {
  const at = (src, slug) => classifyImage(src, slug, 'https://api.test');
  assert.equal(at('/v2/s/xauat/File/abc', 'xauat').kind, 'private');
  assert.equal(at('https://api.test/v2/s/xauat/File/abc?variant=thumbnail', 'xauat').path, '/v2/s/xauat/File/abc?variant=thumbnail');
  assert.equal(at('/v2/s/xauat/File/abc', 'beta').kind, 'blocked');
  assert.equal(at('/v2/s/xauat/../../account', 'xauat').kind, 'blocked');
  assert.equal(at('/uploads/a.png', 'xauat').url, 'https://api.test/uploads/a.png');
  assert.equal(at('https://cdn.test/a.png', 'beta').url, 'https://cdn.test/a.png');
  assert.equal(at('javascript:alert(1)', 'beta').kind, 'blocked');
  assert.equal(at(`https://api.dicebear.com/7.x/avataaars/svg?seed=${'a'.repeat(32)}`, 'beta').kind, 'blocked', '成员 ID 不发送给第三方');
});

test('V32 图片 Blob 在最后一个使用者离开或登出时释放，迟到的结果不再创建地址', async () => {
  const revoked = [];
  let finish;
  const images = new PrivateImages((path) => (path === 'late' ? new Promise((r) => { finish = r; }) : Promise.resolve(new Blob([path]))), (blob) => `blob:${blob.size}`, (url) => revoked.push(url));
  const one = images.acquire('ab'), two = images.acquire('ab');
  assert.equal(await one.url, await two.url);
  one.release();
  one.release();
  assert.equal(revoked.length, 0);
  two.release();
  assert.deepEqual(revoked, ['blob:2']);
  const late = images.acquire('late');
  images.clear();
  finish(new Blob(['xyz']));
  await assert.rejects(late.url);
  assert.deepEqual(revoked, ['blob:2', 'blob:3']);
  assert.equal(images.size, 0);
});

test('V15 平台命令在结果不明时沿用幂等键，有明确结果后更换', async () => {
  let n = 0;
  const keys = new CommandKeys(() => `k${++n}`), used = [];
  const attempt = (payload, error) => keys.run('create', payload, async (key) => { used.push(key); if (error) throw error; return key; }).catch(() => undefined);
  await attempt({ a: 1 }, { status: 0 });
  await attempt({ a: 1 }, { status: 503 });
  await attempt({ a: 2 }, { status: 409 });
  await attempt({ a: 1 });
  await attempt({ a: 1 });
  await attempt({ a: 2 });
  assert.deepEqual(used, ['k1', 'k1', 'k2', 'k1', 'k3', 'k4']);
});
