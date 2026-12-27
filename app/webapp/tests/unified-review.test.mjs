// 统一审核修复 F02、F03、F06、F10：真实 Chrome 运行生产构建，接口为本机合成服务。
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { after, before, beforeEach, afterEach, describe, test } from 'node:test';
import { buildSite, openBrowser, unavailable } from './support/browser.mjs';
import { MockApi } from './support/mock-api.mjs';

const SECRET = 'synthetic-pass-1';

describe('统一审核修复', { skip: unavailable, timeout: 150_000 }, () => {
  let api, site, browser, context;
  before(async () => { api = await new MockApi().start(); site = await buildSite(api.url); browser = await openBrowser(); });
  after(async () => { await browser?.close(); await site?.stop(); await api?.stop(); });
  beforeEach(async () => {
    const { url, server } = api;
    Object.assign(api, new MockApi(), { url, server });
    api.school('xauat', { name: '西建大' });
    context = await browser.profile();
  });
  afterEach(async () => { await context.close(); assert.deepEqual([...browser.external], []); });
  const open = async (path) => { const page = await context.newPage(); await page.goto(site.url + path); return page; };

  test('F02 F03 平台能力使用无学校地址；登录带校验摘要，兑换须由发起的标签页完成', async () => {
    api.providers = ['Ours'];
    api.account('alice@a.test', SECRET);
    api.member(api.schools.get('xauat'), api.accounts.get('alice@a.test'));
    const page = await open('/s/xauat/login');
    let started;
    await page.route('**/Auth/external-login?**', async (route) => { started = new URL(route.request().url()); await route.fulfill({ status: 200, contentType: 'text/html', body: 'synthetic provider' }); });
    await page.getByRole('checkbox').click().catch(() => {});
    await page.locator('button[title][aria-label].h-11').first().click();
    await page.getByText('synthetic provider').waitFor();
    const challenge = started.searchParams.get('codeChallenge');
    assert.match(challenge, /^[\w-]{43}$/);
    assert.ok(api.log.some((r) => r.path === '/v2/auth/external-providers'));
    assert.ok(!api.log.some((r) => /^\/Auth\//.test(r.path)), '不再使用绑定西建大的旧地址');
    const verifier = await page.evaluate(() => sessionStorage.getItem('mo:v2:oauth-verifier:xauat')).catch(() => null);
    if (verifier) assert.equal(createHash('sha256').update(verifier).digest('base64url'), challenge);
    api.flows.set('stolen', { kind: 'oauth', slug: 'xauat', login: 'alice@a.test', challenge });
    const other = await open('/s/xauat/login-callback?school=xauat&authCode=stolen');
    await other.getByRole('alert').waitFor();
    assert.ok(!api.log.some((r) => r.path.endsWith('/Auth/exchange')), '其他标签页没有校验值，不发出兑换');
    await page.goto(`${site.url}/s/xauat/login-callback?next=%2Fprofile&school=xauat&authCode=stolen`);
    await page.getByRole('heading', { name: 'alice' }).waitFor();
    assert.equal(api.log.filter((r) => r.path.endsWith('/Auth/exchange') && r.status === 200).length, 1);
  });

  for (const joinPolicy of ['Open', 'VerifiedDomain', 'CampusSSO', 'Invite'])
    test(`F06 ${joinPolicy} 学校的入校页都能填写邀请码`, async () => {
      api.school('beta', { name: '乙校', status: 'Pilot', readPolicy: 'MembersOnly', joinPolicy });
      api.account('new@b.test', SECRET);
      const page = await open('/s/beta/login');
      await page.getByLabel('账号', { exact: true }).fill('new@b.test');
      await page.getByLabel('密码', { exact: true }).fill(SECRET);
      await page.getByRole('checkbox').click();
      await page.getByRole('button', { name: '登录', exact: true }).click();
      await page.getByLabel('邀请码').fill('synthetic-invite');
      const request = page.waitForRequest((r) => r.url().endsWith('/memberships/confirm') && r.method() === 'POST');
      await page.getByRole('button', { name: /加入/ }).click();
      assert.equal((await request).postDataJSON().inviteCode, 'synthetic-invite');
    });

  test('F10 配额为空时只改简介即可保存，配额保持为空；0 与正数按合同提交', async () => {
    api.account('root@p.test', SECRET, { platformRole: 'PlatformAdmin' });
    const beta = api.school('beta', { name: '乙校' });
    const page = await open('/platform/login');
    await page.getByLabel('账号').fill('root@p.test');
    await page.getByLabel('密码', { exact: true }).fill(SECRET);
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.getByRole('button', { name: '新建学校' }).waitFor();
    await page.goto(`${site.url}/platform/schools/${beta.id}`);
    const save = async () => {
      const request = page.waitForRequest((r) => r.method() === 'PATCH');
      await page.getByRole('button', { name: '保存设置' }).click();
      const body = (await request).postDataJSON();
      await page.waitForResponse((r) => r.request().method() === 'PATCH').catch(() => {});
      return body;
    };
    await page.getByLabel('简介').fill('只改简介');
    const first = await save();
    assert.deepEqual([first.description, first.memberLimit, first.requestLimitPerMinute, first.uploadLimitPerDay], ['只改简介', null, null, null]);
    await page.waitForTimeout(500);
    assert.deepEqual([beta.description, beta.memberLimit, beta.requestLimitPerMinute, beta.uploadLimitPerDay], ['只改简介', null, null, null]);
    await page.getByLabel('成员上限').fill('5');
    await page.getByLabel('每分钟请求上限').fill('0');
    const second = await save();
    assert.deepEqual([second.memberLimit, second.requestLimitPerMinute, second.uploadLimitPerDay], [5, 0, null]);
  });
});
