// 差异复审修复 R05、R01：真实 Chrome 运行生产构建，接口为本机合成服务。
import assert from 'node:assert/strict';
import { after, afterEach, before, beforeEach, describe, test } from 'node:test';
import { buildSite, openBrowser, unavailable } from './support/browser.mjs';
import { MockApi } from './support/mock-api.mjs';

const SECRET = 'synthetic-pass-1';

describe('差异复审修复', { skip: unavailable, timeout: 150_000 }, () => {
  let api, site, browser, contexts, alice;
  before(async () => { api = await new MockApi().start(); site = await buildSite(api.url); browser = await openBrowser(); });
  after(async () => { await browser?.close(); await site?.stop(); await api?.stop(); });
  beforeEach(() => {
    const { url, server } = api;
    Object.assign(api, new MockApi(), { url, server });
    api.providers = ['Ours'];
    alice = api.account('alice@a.test', SECRET);
    api.member(api.school('xauat', { name: '西建大' }), alice);
    api.member(api.schools.get('xauat'), api.account('bob@b.test', SECRET));
    contexts = [];
  });
  afterEach(async () => { for (const context of contexts) await context.close(); assert.deepEqual([...browser.external], []); });

  const signIn = async (login) => {
    const context = await browser.profile();
    contexts.push(context);
    const page = await context.newPage();
    await page.goto(`${site.url}/s/xauat/login`);
    await page.getByLabel('账号', { exact: true }).fill(login);
    await page.getByLabel('密码', { exact: true }).fill(SECRET);
    await page.getByRole('checkbox').click();
    await page.getByRole('button', { name: '登录', exact: true }).click();
    await page.waitForURL(/\/s\/xauat\/?$/);
    await page.goto(`${site.url}/s/xauat/account`);
    return page;
  };
  /** 开始绑定并停在合成的提供方页面，返回服务端记录的授权请求。 */
  const start = async (page) => {
    await page.route('**/v2/auth/external-bind?**', (route) => route.fulfill({ status: 200, contentType: 'text/html', body: 'synthetic provider' }));
    await page.getByRole('button', { name: '立即绑定' }).click();
    await page.getByText('synthetic provider').waitFor();
    const [intent, flow] = [...api.flows].find(([, value]) => value.kind === 'bind');
    api.flows.delete(intent);
    const code = `result-${intent}`;
    api.flows.set(code, { ...flow, kind: 'bind-result' });
    return { flow, back: `${flow.returnUrl}?bindCode=${code}&provider=Ours` };
  };
  const confirms = () => api.log.filter((r) => r.path === '/v2/account/identities/bind/confirm');

  test('R05 只有发起绑定的标签页能确认，确认后才显示成功', async () => {
    const page = await signIn('alice@a.test');
    const { flow, back } = await start(page);
    assert.equal(flow.returnUrl, `${site.url}/s/xauat/account`);
    // 他人的浏览器完成授权：没有校验值，不发出请求。
    const other = await signIn('bob@b.test');
    await other.goto(back);
    await other.getByText('OAuth 授权码无效').waitFor();
    assert.equal(confirms().length, 0);
    assert.deepEqual(alice.identities, []);
    await page.goto(back);
    await page.getByText('绑定成功').waitFor();
    assert.deepEqual(alice.identities, ['Ours']);
    assert.deepEqual(confirms().map((r) => r.status), [200]);
    assert.equal(page.url(), `${site.url}/s/xauat/account`, '一次性代码不留在地址栏');
    assert.equal(await page.evaluate(() => Object.keys(sessionStorage).filter((k) => k.includes('oauth-verifier')).length), 0);
    await page.goto(back);
    await page.getByText('OAuth 授权码无效').waitFor();
    assert.equal(confirms().length, 1, '重放回跳不再提交');
  });

  test('R05 服务端拒绝时显示错误，不显示绑定成功', async () => {
    const page = await signIn('alice@a.test');
    const { flow, back } = await start(page);
    flow.challenge = 'x'.repeat(43);
    for (const value of api.flows.values()) if (value.kind === 'bind-result') value.challenge = 'x'.repeat(43);
    await page.goto(back);
    await page.getByText('OAuth 授权码无效').waitFor();
    assert.deepEqual([confirms().length, alice.identities.length, await page.getByText('绑定成功').count()], [1, 0, 0]);
    // 旧格式的回跳参数不再被当作成功。
    await page.goto(`${site.url}/s/xauat/account?bound=Ours`);
    await page.getByRole('button', { name: '立即绑定' }).waitFor();
    assert.equal(await page.getByText('绑定成功').count(), 0);
  });
});
