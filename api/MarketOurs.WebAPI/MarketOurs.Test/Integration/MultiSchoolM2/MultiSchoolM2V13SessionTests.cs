using MarketOurs.Test.Integration.MultiSchoolM1;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V13：刷新原子轮换、错校错设备、登出、冻结、停用、撤权与 Redis 中断。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V13SessionTests(Provider provider) : AccountTestBase(provider)
{
    private Task<Reply> RefreshAsync(string path, string refresh, string device = "Web") => Host.PostAsync(path, new { refreshToken = refresh, deviceType = device });
    private Task<Reply> MeAsync(string slug, Tokens tokens) => Host.GetAsync($"/v2/s/{slug}/Auth/me", tokens.Access);

    [Test]
    public async Task V13_ConcurrentRefresh_SucceedsOnce_AndWrongSchoolDeviceOrKindIsRefused()
    {
        for (var round = 0; round < 5; round++)
        {
            var session = await Host.SchoolSessionAsync(B, B1);
            var results = await RaceAsync(Enumerable.Range(0, 8).Select(_ => (Func<Task<Reply>>)(() => RefreshAsync($"/v2/s/{B}/Auth/refresh", session.Refresh))).ToArray());
            Assert.That(results.Count(r => r.Status == 200), Is.EqualTo(1));
            Assert.That(results.Count(r => r.Status == 401), Is.EqualTo(7));
            var next = results.Single(r => r.Status == 200).Pair;
            Assert.That((await MeAsync(B, next)).Status, Is.EqualTo(200));
            Assert.That((await RefreshAsync($"/v2/s/{B}/Auth/refresh", session.Refresh)).Status, Is.EqualTo(401));
            Assert.That((await RefreshAsync($"/v2/s/{B}/Auth/refresh", next.Refresh)).Status, Is.EqualTo(200));
        }

        var a = await Host.SchoolSessionAsync(A, A1, "Mobile");
        Assert.That((await RefreshAsync($"/v2/s/{B}/Auth/refresh", a.Refresh, "Mobile")).Status, Is.EqualTo(401), "other school");
        Assert.That((await RefreshAsync($"/v2/s/{A}/Auth/refresh", a.Refresh)).Status, Is.EqualTo(401), "other device");
        Assert.That((await RefreshAsync("/v2/account/refresh", a.Refresh, "Mobile")).Status, Is.EqualTo(401), "other kind");
        Assert.That((await RefreshAsync("/v2/platform/auth/refresh", a.Refresh, "Mobile")).Status, Is.EqualTo(401), "other kind");
        // 上述拒绝不消耗令牌；旧入口对 xauat 会话使用同一轮换。
        Assert.That((await RefreshAsync("/Auth/refresh", a.Refresh, "Mobile")).Status, Is.EqualTo(200));
        var b = await Host.SchoolSessionAsync(B, B1);
        Assert.That((await RefreshAsync("/Auth/refresh", b.Refresh)).Status, Is.EqualTo(401), "legacy route never refreshes school B");
    }

    [Test]
    public async Task V13_LegacyRefreshToken_ExchangesOnceForAnXauatSessionOnly()
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(TestAssemblySetup.RedisConnectionString!);
        var db = redis.GetDatabase();
        foreach (var (token, account) in new[] { ("old-a_Web", A1), ("old-b_Web", B1), ("old-nodevice", A1), ("old-left_Web", "legacy-xauat-u-left") })
            await db.StringSetAsync("refresh_token:" + token, account, TimeSpan.FromMinutes(5));
        Assert.That((await RefreshAsync("/Auth/refresh", "old-a_Web", "Mobile")).Status, Is.EqualTo(401), "device must match");
        Assert.That((await RefreshAsync("/Auth/refresh", "old-nodevice")).Status, Is.EqualTo(401), "unbound tokens require a new login");
        Assert.That((await RefreshAsync("/Auth/refresh", "old-b_Web")).Status, Is.EqualTo(403));
        Assert.That((await RefreshAsync("/Auth/refresh", "old-left_Web")).Status, Is.EqualTo(403));
        Assert.That((await RefreshAsync($"/v2/s/{A}/Auth/refresh", "old-a_Web")).Status, Is.EqualTo(401), "legacy tokens are not school sessions");
        var results = await RaceAsync(Enumerable.Range(0, 5).Select(_ => (Func<Task<Reply>>)(() => RefreshAsync("/Auth/refresh", "old-a_Web"))).ToArray());
        Assert.That(results.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 401, 401, 401, 401 }));
        Assert.That((await MeAsync(A, results.Single(r => r.Status == 200).Pair)).Str("schoolSlug"), Is.EqualTo(A));
    }

    [Test]
    public async Task V13_LogoutSuspensionDisableDemotionAndReset_InvalidateTheNextRequest()
    {
        var admin = await Host.SchoolSessionAsync(B, BAdmin);
        var platform = await Host.PlatformAsync();

        var logout = await Host.SchoolSessionAsync(B, B1);
        var parallel = await Host.SchoolSessionAsync(B, B1);
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/logout", null, logout.Access)).Status, Is.EqualTo(200));
        await AssertDeadAsync(B, logout, "logout");
        Assert.That((await MeAsync(B, parallel)).Status, Is.EqualTo(200), "logout revokes one session only");
        var legacy = (await Host.PostAsync("/Auth/login", new { account = AccountTestHost.Email(A1), password = AccountTestHost.Password })).Pair;
        Assert.That((await Host.PostAsync("/Auth/logout", null, legacy.Access)).Status, Is.EqualTo(200));
        await AssertDeadAsync(A, legacy, "legacy logout");

        // 校级冻结与恢复：旧会话都不复活。
        var member = $"/v2/s/{B}/admin/members/{B1Member}";
        Assert.That((await Host.PutAsync(member + "/status", new { suspended = true, reason = "synthetic" }, admin.Access)).Status, Is.EqualTo(200));
        await AssertDeadAsync(B, parallel, "suspended");
        Assert.That((await Host.LoginAsync(B, B1)).Status, Is.EqualTo(403));
        Assert.That((await Host.PutAsync(member + "/status", new { suspended = false, reason = "synthetic" }, admin.Access)).Status, Is.EqualTo(200));
        await AssertDeadAsync(B, parallel, "restored");

        // 角色撤销：原审核员令牌立即失效，重新登录后没有审核权限。
        var moderator = await Host.SchoolSessionAsync(B, "acct-pilot-b-mod");
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/pending", moderator.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.PutAsync($"/v2/s/{B}/admin/members/mbr-pilot-b-mod/role", new { role = "Member" }, admin.Access)).Status, Is.EqualTo(200));
        await AssertDeadAsync(B, moderator, "demoted");
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/pending", (await Host.SchoolSessionAsync(B, "acct-pilot-b-mod")).Access)).Status, Is.EqualTo(403));

        // 全局停用与恢复。
        var active = await Host.SchoolSessionAsync(B, B1);
        var account = await Host.AccountSessionAsync(B1);
        Assert.That((await Host.PutAsync($"/v2/platform/accounts/{B1}/status", new { isActive = false, reason = "synthetic" }, platform)).Status, Is.EqualTo(200));
        await AssertDeadAsync(B, active, "disabled");
        Assert.That((await Host.GetAsync("/v2/account", account)).Status, Is.EqualTo(401));
        Assert.That((await Host.LoginAsync(B, B1)).Status, Is.EqualTo(403));
        Assert.That((await Host.PutAsync($"/v2/platform/accounts/{B1}/status", new { isActive = true, reason = "synthetic" }, platform)).Status, Is.EqualTo(200));
        await AssertDeadAsync(B, active, "re-enabled");

        // 平台重置密码；旧入口修改密码。
        active = await Host.SchoolSessionAsync(B, B1);
        Assert.That((await Host.PutAsync($"/v2/platform/accounts/{B1}/password", new { newPassword = "Reset-Pass-9", reason = "synthetic" }, platform)).Status, Is.EqualTo(200));
        await AssertDeadAsync(B, active, "reset");
        var a2 = await Host.SchoolSessionAsync(A, A2);
        Assert.That((await Host.PutAsync("/User/password", new { oldPassword = AccountTestHost.Password, newPassword = "Changed-Pass-9" }, a2.Access)).Status, Is.EqualTo(200));
        await AssertDeadAsync(A, a2, "changed");

        // 平台角色撤销。
        await Host.Database.ExecuteAsync("UPDATE \"platform_roles\" SET \"RevokedAt\" = \"GrantedAt\"");
        Assert.That((await Host.GetAsync("/v2/platform/schools", platform)).Status, Is.EqualTo(401));
        Assert.That(await CountAsync("\"audit_events\" WHERE \"Action\" IN ('member.suspend', 'member.restore', 'member.role', 'account.disable', 'account.enable', 'account.reset-password')"), Is.EqualTo(6));
    }

    [Test]
    public async Task V13_RedisOutage_FailsClosed_AndNormalLoginWorksAfterRecovery()
    {
        var session = await Host.SchoolSessionAsync(B, B1);
        var platform = await Host.PlatformAsync();
        Host.Redis.Break();
        await Task.Delay(300);
        Assert.That((await MeAsync(B, session)).Status, Is.EqualTo(401), "an unconfirmed session grants nothing");
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Post", new { title = "outage", content = "x" }, session.Access)).Status, Is.EqualTo(401));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/fx-b-post-1", session.Access)).Status, Is.EqualTo(404));
        Assert.That((await Host.GetAsync("/v2/platform/schools", platform)).Status, Is.EqualTo(401));
        Assert.That((await RefreshAsync($"/v2/s/{B}/Auth/refresh", session.Refresh)).Status, Is.EqualTo(503));
        Assert.That((await Host.LoginAsync(B, B1)).Status, Is.EqualTo(503), "no session is issued without a store");
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/register", new { account = "x@synthetic.invalid", password = AccountTestHost.Password, name = "x", captchaToken = "synthetic-captcha" })).Status, Is.EqualTo(503));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-1", session.Access)).Status, Is.EqualTo(200), "public content stays readable as a guest");
        Assert.That(await CountAsync("\"posts\" WHERE \"Title\" = 'outage'"), Is.Zero);

        Host.Redis.Restore();
        Reply login;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        do
        {
            await Task.Delay(250);
            login = await Host.LoginAsync(B, B1);
        } while (login.Status == 503 && DateTime.UtcNow < deadline);
        Assert.That(login.Str("status"), Is.EqualTo("Authenticated"), login.Text);
        Assert.That((await MeAsync(B, login.Tokens)).Status, Is.EqualTo(200));
    }

    private async Task AssertDeadAsync(string slug, Tokens tokens, string why)
    {
        Assert.That((await MeAsync(slug, tokens)).Status, Is.EqualTo(401), why);
        Assert.That((await Host.PostAsync($"/v2/s/{slug}/Post", new { title = "dead", content = "x" }, tokens.Access)).Status, Is.EqualTo(401), why);
        Assert.That((await RefreshAsync($"/v2/s/{slug}/Auth/refresh", tokens.Refresh)).Status, Is.EqualTo(401), why);
        Assert.That(await CountAsync("\"posts\" WHERE \"Title\" = 'dead'"), Is.Zero, why);
    }
}
