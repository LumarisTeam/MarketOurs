// 真实 Chrome 运行生产构建，接口为本机合成服务。覆盖 V14、V15、V17、V31、V32、V34 的页面行为。
import assert from 'node:assert/strict';
import { mkdir, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { after, afterEach, before, beforeEach, describe, test } from 'node:test';
import { buildSite, openBrowser, unavailable } from './support/browser.mjs';
import { MockApi } from './support/mock-api.mjs';

const evidence = process.env.MULTI_SCHOOL_EVIDENCE;
const PASSWORD = 'Passw0rd';
/** 学校首页，末尾斜线可有可无。 */
const home = (slug) => new RegExp(`/s/${slug}/?$`);
const until = async (check, message = '等待超时') => {
  for (let i = 0; i < 400; i++) { if (await check()) return; await new Promise((r) => setTimeout(r, 25)); }
  assert.fail(message);
};

describe('多学校网页端', { skip: unavailable, timeout: 200_000 }, () => {
  let api, site, browser, context, xauat, beta, alice, aliceMember, bob, bobMember;

  before(async () => { api = await new MockApi().start(); site = await buildSite(api.url); browser = await openBrowser(); });
  after(async () => { await browser?.close(); await site?.stop(); await api?.stop(); });

  beforeEach(async () => {
    const { url, server } = api;
    Object.assign(api, new MockApi(), { url, server });
    xauat = api.school('xauat', { name: '西建大' });
    beta = api.school('beta', { name: '乙校', features: { teacherReviews: false, postReviewRequired: true, hotList: false } });
    alice = api.account('alice@a.test', PASSWORD);
    aliceMember = api.member(xauat, alice);
    bob = api.account('bob@b.test', PASSWORD);
    bobMember = api.member(beta, bob, 'SchoolAdmin');
    site.oldWorker = false;
    context = await browser.profile();
  });
  afterEach(async (t) => {
    if (evidence) {
      await mkdir(evidence, { recursive: true });
      await writeFile(join(evidence, `${t.name.replace(/[^\p{L}\d]+/gu, '-')}.requests.json`), JSON.stringify(api.log, null, 1));
    }
    for (const gate of [...api.holds]) gate.release();
    await context.close();
    assert.deepEqual([...browser.external], [], '不得访问本机以外的地址');
  });

  const open = async (path) => {
    const page = await context.newPage();
    page.on('pageerror', (error) => { throw error; });
    await page.goto(site.url + path);
    return page;
  };
  const shot = async (page, name) => { if (evidence) { await page.waitForTimeout(900); await mkdir(evidence, { recursive: true }); await page.screenshot({ path: join(evidence, `${name}.png`), fullPage: true }); } };
  const signIn = async (page, slug, account) => {
    await page.goto(`${site.url}/s/${slug}/login`);
    await page.getByLabel('账号', { exact: true }).fill(account.login);
    await page.getByLabel('密码', { exact: true }).fill(PASSWORD);
    await page.getByRole('checkbox').click();
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.waitForURL(home(slug));
  };
  const solveCaptcha = async (page) => {
    const knob = page.locator('.cursor-grab');
    const box = await knob.boundingBox();
    await page.mouse.move(box.x + 20, box.y + 20);
    await page.mouse.down();
    await page.mouse.move(box.x + 120, box.y + 20, { steps: 4 });
    await page.mouse.up();
    await knob.waitFor({ state: 'detached' });
  };
  const confirm = async (page, name, reason) => {
    const dialog = page.getByRole('dialog');
    if (reason) await dialog.getByRole('textbox').last().fill(reason);
    await dialog.getByRole('button', { name, exact: true }).click();
    await dialog.waitFor({ state: 'detached' });
  };
  const stored = (page) => page.evaluate(() => Object.fromEntries(Object.entries(localStorage)));

  test('V22 登录态改密和更换联系方式', async () => {
    const page = await open('/s/xauat/');
    await signIn(page, 'xauat', alice);
    await page.goto(site.url + '/s/xauat/account');
    await page.getByLabel('原密码', { exact: true }).fill(PASSWORD);
    await page.getByLabel('新密码', { exact: true }).fill('ChangedPass1');
    await page.getByLabel('确认新密码').fill('ChangedPass1');
    await page.getByRole('button', { name: '修改密码', exact: true }).click();
    await until(() => alice.password === 'ChangedPass1');
    const contact = page.getByLabel('新的邮箱或手机号');
    await contact.fill('new@a.test');
    await page.getByRole('button', { name: '发送验证码', exact: true }).click();
    const code = page.getByLabel('验证码', { exact: true });
    await code.waitFor();
    await contact.fill('other@a.test');
    await code.waitFor({ state: 'detached' });
    await page.getByRole('button', { name: '发送验证码', exact: true }).click();
    await code.fill('123456');
    await page.getByRole('button', { name: '确认修改', exact: true }).click();
    await page.getByText('ot****@a.test', { exact: true }).waitFor();
  });

  test('V31 注册入校、发帖、评论、举报、审核与通知回流', async () => {
    beta.joinPolicy = 'Invite';
    api.invite(beta, 'Member', 'join-code');
    const page = await open('/s/beta/register');
    await page.getByLabel('昵称').or(page.getByLabel('显示名称')).fill('小新');
    await page.getByLabel('账号', { exact: true }).fill('new@b.test');
    await page.getByLabel('密码', { exact: true }).fill(PASSWORD);
    await page.getByRole('checkbox').click();
    await page.getByRole('button', { name: '注册', exact: true }).click();
    await solveCaptcha(page);
    await page.getByLabel('验证码').fill('123456');
    await page.locator('form button[type=submit]').click();
    await page.getByLabel('邀请码').fill('wrong');
    await page.getByRole('button', { name: '确认加入' }).click();
    await page.getByRole('alert').waitFor();
    await page.getByLabel('邀请码').fill('join-code');
    await page.getByRole('button', { name: '确认加入' }).click();
    await page.waitForURL(home('beta'));
    assert.equal(await page.getByTestId('school-name').textContent(), '乙校');

    await page.goto(`${site.url}/s/beta/post/create`);
    await page.locator('#title').fill('出售台灯');
    await page.locator('#content').fill('九成新');
    await page.locator('input[type=file]').setInputFiles({ name: 'a.png', mimeType: 'image/png', buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64') });
    await page.getByRole('button', { name: '立即发布' }).click();
    await page.waitForURL(home('beta'));
    const post = [...api.posts.values()][0];
    assert.equal(post.isReview, false);
    assert.equal(post.images.length, 1);
    assert.equal(await page.getByText('出售台灯').count(), 0, '待审内容不进入信息流');

    // 管理员使用独立浏览器配置，互不共享会话。
    const staff = await browser.profile();
    try {
      const desk = await staff.newPage();
      await signIn(desk, 'beta', bob);
      await desk.goto(`${site.url}/s/beta/admin/posts`);
      await shot(desk, 'v31-moderation');
      await desk.locator(`[data-item="${post.id}"] img[src^="blob:"]`).waitFor();
      await desk.getByRole('button', { name: '通过', exact: true }).click();
      await confirm(desk, '确认');
      await until(() => post.isReview);

      await desk.goto(`${site.url}/s/beta/post/${post.id}`);
      await desk.getByPlaceholder('写下你的评论...').fill('还在吗');
      await desk.getByRole('button', { name: '立即发布' }).click();
      await until(() => api.comments.size === 1);

      const comment = [...api.comments.values()][0];
      await page.goto(`${site.url}/s/beta/post/${post.id}`);
      await page.getByText('还在吗').waitFor();
      await page.getByRole('button', { name: '举报', exact: true }).click();
      await page.getByRole('dialog').getByRole('button', { name: '提交举报' }).click();
      await until(() => api.reports.size === 1);
      assert.equal([...api.reports.values()][0].targetId, comment.id);

      await desk.goto(`${site.url}/s/beta/admin/reports`);
      await desk.getByText('还在吗').waitFor();
      await desk.getByRole('button', { name: '处理', exact: true }).click();
      await confirm(desk, '确认', '已核实');
      await until(() => [...api.reports.values()][0].status === 1);
    } finally { await staff.close(); }

    await page.goto(`${site.url}/s/beta/notifications`);
    await page.getByText(/出售台灯/).first().waitFor();
    await page.getByText(/还在吗/).first().waitFor();
    await shot(page, 'v31-notifications');
    await page.getByRole('link', { name: /查看/ }).first().click();
    await page.waitForURL(`${site.url}/s/beta/post/${post.id}`);
    assert.ok(api.log.filter((r) => r.auth).every((r) => r.tokenSchool === 'beta' && r.path.startsWith('/v2/')));
  });

  test('V32 两校标签页互不影响，迟到的甲校响应不覆盖乙校', async () => {
    api.post(xauat, aliceMember, '甲校帖子');
    api.post(beta, bobMember, '乙校帖子');
    const one = await open('/s/xauat/login');
    await signIn(one, 'xauat', alice);
    await one.getByText('甲校帖子').first().waitFor();

    api.log.length = 0;
    const two = await open('/s/beta/');
    await two.getByText('乙校帖子').first().waitFor();
    assert.equal(await two.getByTestId('visitor-banner').count(), 1);
    assert.ok(api.log.filter((r) => r.path.startsWith('/v2/s/beta/')).every((r) => !r.auth), '浏览外校不携带原校令牌');
    await shot(two, 'v32-visitor');

    const gate = api.hold(/GET \/v2\/s\/xauat\/Post$/);
    await one.goto(`${site.url}/s/xauat/`);
    await until(() => gate.waiting);
    await one.goto(`${site.url}/s/beta/`);
    await one.getByText('乙校帖子').first().waitFor();
    gate.release();
    await one.waitForTimeout(300);
    assert.equal(await one.getByText('甲校帖子').count(), 0);

    await signIn(two, 'beta', bob);
    const keys = Object.keys(await stored(two)).filter((k) => k.startsWith('mo:v2:session:')).sort();
    assert.deepEqual(keys, ['mo:v2:session:school:beta', 'mo:v2:session:school:xauat']);
    await one.goto(`${site.url}/s/xauat/profile`);
    await one.getByRole('heading', { name: 'alice' }).waitFor();
    assert.ok(api.log.filter((r) => r.auth).every((r) => r.path.startsWith(`/v2/s/${r.tokenSchool}/`)));
  });

  test('V32 换号与登出在各标签页同时生效，草稿与资料不留给下一账号', async () => {
    const carol = api.account('carol@a.test', PASSWORD);
    api.member(xauat, carol);
    const one = await open('/s/xauat/login');
    await signIn(one, 'xauat', alice);
    const two = await open('/s/xauat/post/create');
    await two.locator('#title').fill('只属于 alice 的草稿');
    await two.reload();
    await until(async () => (await two.locator('#title').inputValue()) === '只属于 alice 的草稿', '草稿应在刷新后保留');

    const gate = api.hold(/GET \/v2\/s\/xauat\/Post$/);
    await one.goto(`${site.url}/s/xauat/profile`);
    await one.getByRole('button', { name: '退出登录' }).click();
    await two.waitForURL(/\/login/);
    await until(() => [...api.sessions.values()].every((s) => s.revoked), '服务端会话应被撤销');
    assert.deepEqual(Object.keys(await stored(one)).filter((k) => /session|draft/.test(k)), []);
    gate.release();

    await signIn(one, 'xauat', carol);
    await one.goto(`${site.url}/s/xauat/post/create`);
    assert.equal(await one.locator('#title').inputValue(), '');
    await two.goto(`${site.url}/s/xauat/profile`);
    await two.getByRole('heading', { name: 'carol' }).waitFor();
    assert.equal(await two.getByText('alice').count(), 0);
  });

  test('V32 令牌到期时两个标签页只刷新一次', async () => {
    const one = await open('/s/xauat/login');
    await signIn(one, 'xauat', alice);
    const two = await open('/s/xauat/');
    await two.getByRole('link', { name: '发布' }).first().waitFor();
    // 令两个页面持有同一个已到期的访问令牌。
    api.accessLifetime = 1;
    const session = [...api.sessions.values()][0];
    const expired = api.tokens(session).accessToken;
    await one.evaluate((access) => { const key = 'mo:v2:session:school:xauat'; localStorage.setItem(key, JSON.stringify({ ...JSON.parse(localStorage.getItem(key)), access })); }, expired);
    await one.waitForTimeout(1100);
    api.accessLifetime = 1200;
    api.log.length = 0;
    await Promise.all([one.goto(`${site.url}/s/xauat/profile`), two.goto(`${site.url}/s/xauat/notifications`)]);
    await one.getByRole('heading', { name: 'alice' }).waitFor();
    await two.getByRole('heading', { name: '通知中心' }).first().waitFor();
    assert.equal(api.log.filter((r) => r.path.endsWith('/Auth/refresh')).length, 1);
    assert.match(two.url(), /notifications/);
  });

  test('V32 旧 Service Worker 升级清除旧缓存，离线只有外壳，登出后不展示受限数据', async () => {
    site.oldWorker = true;
    const page = await open('/s/xauat/');
    await until(() => page.evaluate(() => navigator.serviceWorker.controller !== null), '旧版应接管页面');
    await page.evaluate(async (url) => {
      await (await caches.open('api-cache')).put(`${url}/api/private`, new Response('旧账号数据'));
      await (await caches.open('image-cache')).put(`${url}/private.png`, new Response('x'));
    }, site.url);
    site.oldWorker = false;
    await page.evaluate(async () => { await (await navigator.serviceWorker.getRegistration()).update(); });
    await until(async () => (await page.evaluate(() => caches.keys())).every((name) => !['api-cache', 'image-cache'].includes(name)), '旧缓存应被删除');

    const own = api.post(xauat, aliceMember, '私有图片');
    own.images = [api.file(xauat, aliceMember, own.id)];
    await signIn(page, 'xauat', alice);
    await page.goto(`${site.url}/s/xauat/post/${own.id}`);
    await page.locator('img[src^="blob:"]').first().waitFor();
    const cached = await page.evaluate(async () => (await Promise.all((await caches.keys()).map(async (n) => (await (await caches.open(n)).keys()).map((r) => r.url)))).flat());
    assert.ok(cached.length > 5, '外壳应已预缓存');
    assert.ok(cached.every((url) => url.startsWith(site.url) && !/\/v2\/|uploads/.test(url)), '缓存中不得有接口或附件');

    await page.goto(`${site.url}/s/xauat/profile`);
    await page.getByRole('heading', { name: 'alice' }).waitFor();
    await context.setOffline(true);
    await page.getByRole('button', { name: '退出登录' }).click();
    await page.waitForURL(/\/login/);
    await page.goto(`${site.url}/s/xauat/post/${own.id}`);
    await page.getByText('网络连接异常').first().waitFor();
    assert.equal(await page.getByText('私有图片').count(), 0);
    assert.equal(await page.getByText('alice').count(), 0);
    await shot(page, 'v32-offline');
    await context.setOffline(false);
    await page.getByText('私有图片').first().waitFor();
  });

  test('V32 断网刷新页面不丢失会话，恢复后继续', async () => {
    const page = await open('/s/xauat/login');
    await signIn(page, 'xauat', alice);
    await until(() => page.evaluate(() => navigator.serviceWorker.controller !== null));
    await context.setOffline(true);
    await page.goto(`${site.url}/s/xauat/profile`);
    await page.getByText('网络连接异常').first().waitFor();
    assert.ok((await stored(page))['mo:v2:session:school:xauat']);
    await context.setOffline(false);
    await page.getByRole('heading', { name: 'alice' }).waitFor();
  });

  test('V32 私有图片凭授权读取，外校与离开页面后不可用', async () => {
    beta.readPolicy = 'MembersOnly';
    const post = api.post(beta, bobMember, '成员可见');
    post.images = [api.file(beta, bobMember, post.id)];
    const page = await open('/s/beta/login');
    await signIn(page, 'beta', bob);
    await page.goto(`${site.url}/s/beta/post/${post.id}`);
    const image = page.locator('img[src^="blob:"]').first();
    await image.waitFor();
    const blob = await image.getAttribute('src');
    assert.ok(api.log.filter((r) => r.path === post.images[0]).every((r) => r.auth && r.tokenSchool === 'beta'));
    assert.equal(await page.locator('img[src*="/v2/"]').count(), 0, '附件地址不得直接出现在页面');
    await page.getByTestId('school-name').waitFor();
    await page.locator('header a[href$="/s/beta/"], header a[href$="/s/beta"]').first().click();
    await page.waitForURL(home('beta'));
    await until(() => page.evaluate((url) => fetch(url).then(() => false, () => true), blob), '离开页面后 Blob 应已释放');

    const visitor = await browser.profile();
    try {
      const guest = await visitor.newPage();
      await guest.goto(`${site.url}/s/beta/post/${post.id}`);
      await guest.waitForURL(/\/s\/beta\/login\?next=/);
      assert.equal(await guest.getByText('成员可见').count(), 0);
    } finally { await visitor.close(); }
  });

  test('V34 旧链接、旧会话与旧后台地址', async () => {
    const old = api.post(xauat, aliceMember, '旧帖子');
    const other = api.post(beta, bobMember, '乙校内容');
    const tokens = api.issue('School', alice, 'Web', aliceMember);
    const page = await open('/schools');
    await page.evaluate(([access, refresh]) => { localStorage.setItem('accessToken', access); localStorage.setItem('refreshToken', refresh); localStorage.setItem('authUser', '{"name":"旧资料"}'); }, [tokens.accessToken, tokens.refreshToken]);
    await page.goto(`${site.url}/post/${old.id}?from=share`);
    assert.equal(page.url(), `${site.url}/s/xauat/post/${old.id}?from=share`);
    await page.getByText('旧帖子').first().waitFor();
    await page.goto(`${site.url}/profile`);
    await page.getByRole('heading', { name: 'alice' }).waitFor();
    const left = Object.keys(await stored(page));
    assert.ok(['accessToken', 'refreshToken', 'authUser'].every((k) => !left.includes(k)), '旧键应已清除');

    await page.goto(`${site.url}/post/${other.id}`);
    await page.getByText('文章未找到').first().waitFor();
    assert.equal(await page.getByText('乙校内容').count(), 0, '旧链接不得读取他校');
    await page.goto(`${site.url}/admin/logs`);
    await page.waitForURL(`${site.url}/platform/login`);
  });

  test('V34 第三方登录只用一次性兑换码，学校不符或地址携带令牌时拒绝', async () => {
    const code = 'oauth-code';
    api.flows.set(code, { kind: 'oauth', slug: 'xauat', login: alice.login });
    const page = await open(`/s/beta/login-callback?school=xauat&authCode=${code}`);
    await page.getByRole('alert').waitFor();
    const tokens = api.issue('School', alice, 'Web', aliceMember);
    await page.goto(`${site.url}/login-callback?accessToken=${tokens.accessToken}&refreshToken=${tokens.refreshToken}`);
    await page.getByRole('alert').waitFor();
    assert.equal((await stored(page))['mo:v2:session:school:xauat'], undefined, '不接受地址中的令牌');
    assert.ok(!api.log.some((r) => r.path.endsWith('/Auth/exchange')));
    await page.evaluate(() => sessionStorage.setItem('mo:v2:oauth-verifier:xauat', 'v'.repeat(43)));
    await page.goto(`${site.url}/s/xauat/login-callback?next=%2Fprofile&school=xauat&authCode=${code}`);
    await page.getByRole('heading', { name: 'alice' }).waitFor();
    assert.equal(page.url(), `${site.url}/s/xauat/profile`);
    assert.equal(api.log.filter((r) => r.path.endsWith('/Auth/exchange')).length, 1);
  });

  test('V14 学校角色只看到授权菜单，且不获得平台权限', async () => {
    const mod = api.account('mod@a.test', PASSWORD);
    api.member(xauat, mod, 'Moderator');
    const page = await open('/s/xauat/login');
    await signIn(page, 'xauat', alice);
    await page.goto(`${site.url}/s/xauat/admin/users`);
    await page.getByText('权限不足').waitFor();
    assert.ok(!api.log.some((r) => r.path.includes('/admin/')));
    await page.goto(`${site.url}/s/xauat/profile`);
    await page.getByRole('button', { name: '退出登录' }).click();
    await page.waitForURL(/\/login/);

    await signIn(page, 'xauat', mod);
    await page.goto(`${site.url}/s/xauat/admin/posts`);
    await page.getByRole('link', { name: '举报中心' }).waitFor();
    for (const hidden of ['成员管理', '入校邀请', '标签管理']) assert.equal(await page.getByRole('link', { name: hidden }).count(), 0);
    await page.goto(`${site.url}/s/xauat/admin/users`);
    await page.getByText('权限不足').waitFor();

    await page.goto(`${site.url}/platform`);
    await page.waitForURL(`${site.url}/platform/login`);
    await page.getByLabel('账号').fill(mod.login);
    await page.getByLabel('密码', { exact: true }).fill(PASSWORD);
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.getByRole('alert').waitFor();
    assert.equal((await stored(page))['mo:v2:session:platform'], undefined);
    assert.ok(!api.log.some((r) => r.path.startsWith('/v2/platform') && r.auth), '学校令牌不得发往平台');
  });

  test('V14 平台审计员只能看到审计', async () => {
    api.account('audit@p.test', PASSWORD, { platformRole: 'PlatformAuditor' });
    const page = await open('/platform/login');
    await page.getByLabel('账号').fill('audit@p.test');
    await page.getByLabel('密码', { exact: true }).fill(PASSWORD);
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.waitForURL(`${site.url}/platform/audit`);
    assert.equal(await page.getByLabel('平台菜单').getByRole('link').count(), 1);
  });

  test('V15 V17 平台开校、初始化重试、首任管理员接任、版本冲突与移交', async () => {
    api.account('root@p.test', PASSWORD, { platformRole: 'PlatformAdmin' });
    const page = await open('/platform/login');
    await page.getByLabel('账号').fill('root@p.test');
    await page.getByLabel('密码', { exact: true }).fill(PASSWORD);
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.getByRole('button', { name: '新建学校' }).click();
    await page.getByLabel('学校名称').fill('丙校');
    await page.getByLabel('地址标识').fill('beta');
    await page.getByRole('button', { name: '创建', exact: true }).click();
    await page.getByRole('alert').waitFor();
    await page.getByLabel('地址标识').fill('gamma');
    await page.getByRole('button', { name: '创建', exact: true }).click();
    await page.waitForURL(/\/platform\/schools\/[0-9a-f]+$/);
    const gamma = api.schools.get('gamma');
    assert.equal(gamma.status, 'Draft');
    await page.getByText('初始化未完成').first().waitFor();

    api.failInitialize = true;
    await page.getByRole('button', { name: '开始初始化' }).click();
    await page.getByText('写入默认标签失败').waitFor();
    await shot(page, 'v15-failed');
    await page.getByRole('button', { name: '重试初始化' }).click();
    await page.getByText('已初始化').waitFor();

    await page.getByLabel('管理员邮箱').fill('head@g.test');
    await page.getByRole('button', { name: '发送邀请' }).click();
    await until(() => api.lastAdminCode);
    assert.equal(await page.getByText(api.lastAdminCode).count(), 0, '平台页面不显示邀请码');

    // 前提未满足时不能开放。
    await page.getByRole('button', { name: '开始试点' }).click();
    await page.getByRole('dialog').getByRole('textbox').fill('验收-1');
    await page.getByRole('dialog').getByRole('button', { name: '确认', exact: true }).click();
    await page.getByRole('dialog').getByRole('alert').waitFor();
    assert.equal(gamma.status, 'Draft');
    await page.getByRole('dialog').getByRole('button', { name: '取消' }).click();

    const guest = await browser.profile();
    try {
      const head = await guest.newPage();
      await head.goto(`${site.url}/s/gamma/login`);
      await head.getByText('学校不存在或尚未开放').waitFor();
      await head.goto(`${site.url}/s/gamma/admin-invitation`);
      await head.getByLabel('邀请码').fill(api.lastAdminCode);
      await head.getByLabel('邮箱').fill('head@g.test');
      await head.getByRole('button', { name: '发送验证码' }).click();
      await head.getByLabel('验证码').fill('123456');
      await head.locator('form').getByRole('textbox').nth(3).fill('首任管理员');
      await head.locator('input[type=password]').fill(PASSWORD);
      await head.getByRole('button', { name: '接受邀请' }).click();
      await head.getByText('已成为校管理员').waitFor();
      assert.deepEqual(Object.keys(await stored(head)).filter((k) => k.includes('session')), []);

      // 他人先修改了学校：本页版本过期，返回冲突且不自动重放。
      await page.reload();
      await page.getByText('发布条件均已满足').waitFor();
      gamma.version++;
      await page.getByRole('button', { name: '开始试点' }).click();
      await page.getByRole('dialog').getByRole('textbox').fill('验收-2');
      await page.getByRole('dialog').getByRole('button', { name: '确认', exact: true }).click();
      await page.getByText('数据已被他人更新').first().waitFor();
      assert.equal(gamma.status, 'Draft');
      await page.reload();
      await page.getByRole('button', { name: '开始试点' }).click();
      await confirm(page, '确认', '验收-3');
      await until(() => gamma.status === 'Pilot');
      await page.getByRole('button', { name: '正式开放' }).click();
      await confirm(page, '确认', '验收-4');
      await until(() => gamma.status === 'Active');
      await shot(page, 'v15-active');
      const writes = api.log.filter((r) => r.path.startsWith('/v2/platform/schools') && ['POST', 'PATCH'].includes(r.method));
      assert.ok(writes.every((r) => r.idempotencyKey));

      await signIn(head, 'gamma', { login: 'head@g.test' });
      await head.goto(`${site.url}/s/gamma/admin/users`);
      await head.getByRole('button', { name: '调整角色' }).click();
      await head.getByRole('dialog').getByLabel('角色').selectOption('Member');
      await head.getByRole('dialog').getByRole('button', { name: '确认', exact: true }).click();
      await head.getByText('不能移除最后一位管理员').waitFor();
      await shot(head, 'v17-last-admin');
    } finally { await guest.close(); }
    assert.ok(!api.log.some((r) => r.tokenSchool === 'Platform' && r.path.startsWith('/v2/s/')), '平台会话不读取校内内容');
  });

  test('V17 转校：申请、平台审批、重新登录新学校', async () => {
    api.account('root@p.test', PASSWORD, { platformRole: 'PlatformAdmin' });
    const page = await open('/s/beta/login');
    await page.getByLabel('账号', { exact: true }).fill(alice.login);
    await page.getByLabel('密码', { exact: true }).fill(PASSWORD);
    await page.getByRole('checkbox').click();
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.getByText('你已加入其他学校').waitFor();
    assert.deepEqual(Object.keys(await stored(page)).filter((k) => k.includes('session')), []);
    await page.getByRole('link', { name: '申请转校' }).click();
    await page.waitForURL(`${site.url}/account/login`);
    await page.getByLabel('账号').fill(alice.login);
    await page.getByLabel('密码', { exact: true }).fill(PASSWORD);
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.getByLabel('目标学校').selectOption('beta');
    await page.getByLabel('原因').first().fill('转专业');
    await page.getByRole('checkbox', { name: /批准后将离开原校/ }).check();
    await page.getByRole('button', { name: '申请转校' }).click();
    await page.getByText('待处理').first().waitFor();

    const desk = await browser.profile();
    try {
      const root = await desk.newPage();
      await root.goto(`${site.url}/platform/login`);
      await root.getByLabel('账号').fill('root@p.test');
      await root.getByLabel('密码', { exact: true }).fill(PASSWORD);
      await root.getByRole('button', { name: '登录', exact: true }).click();
      await root.getByRole('link', { name: '转校审批' }).click();
      await root.getByText('西建大 → 乙校').waitFor();
      await shot(root, 'v17-transfer');
      await root.getByRole('button', { name: '批准', exact: true }).click();
      await confirm(root, '确认', '材料齐全');
      await until(() => [...api.transfers.values()][0].status === 'Approved');
    } finally { await desk.close(); }

    await page.reload();
    await page.waitForURL(`${site.url}/account/login`);
    await signIn(page, 'beta', alice);
    assert.equal(api.current(alice).slug, 'beta');
  });

  test('V17 学校暂停时只能进入账号中心，功能关闭时不显示入口', async () => {
    const page = await open('/s/beta/');
    await page.getByTestId('school-name').waitFor();
    assert.equal(await page.getByRole('link', { name: '热榜' }).count(), 0);
    await page.goto(`${site.url}/s/beta/hot`);
    await page.getByText('该学校未开启此功能').waitFor();
    assert.ok(!api.log.some((r) => r.path.endsWith('/Post/hot')));
    beta.status = 'Suspended';
    await page.goto(`${site.url}/s/beta/`);
    await page.getByText('学校已暂停服务').waitFor();
    await page.getByRole('link', { name: '账号中心' }).click();
    await page.waitForURL(`${site.url}/account/login`);
  });
});
