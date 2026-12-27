using System.Web;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V11：流程凭证绑定学校、场景与收件人；第三方状态不可篡改；身份冲突不合并；重置只改密码。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V11FlowBindingTests(Provider provider) : AccountTestBase(provider)
{
    private const string Contact = "flow@synthetic.invalid";
    private const string Done = "marketours%3A%2F%2Fdone";

    [Test]
    public async Task V11_CodesAndTickets_FailClosedAcrossSchoolSceneRecipientAndReuse()
    {
        var before = await IdentitySnapshotAsync();
        var started = await Host.PostAsync($"/v2/s/{B}/Auth/register", new { account = Contact, password = AccountTestHost.Password, name = "n", captchaToken = "synthetic-captcha" });
        var flow = started.Str("flowId");
        var code = Host.Delivery.LastCode(Contact);
        // 发送另一收件人的验证码，互换使用。
        await Host.PostAsync($"/v2/s/{B}/Auth/register", new { account = "other@synthetic.invalid", password = AccountTestHost.Password, name = "o", captchaToken = "synthetic-captcha" });
        var otherCode = Host.Delivery.LastCode("other@synthetic.invalid");
        foreach (var (why, path, body) in new (string, string, object)[]
                 {
                     ("other school", $"/v2/s/{A}/Auth/register/verify", new { flowId = flow, account = Contact, code }),
                     ("other scene", $"/v2/s/{B}/Auth/login-by-code", new { flowId = flow, account = Contact, code }),
                     ("other recipient", $"/v2/s/{B}/Auth/register/verify", new { flowId = flow, account = "other@synthetic.invalid", code }),
                     ("code of another recipient", $"/v2/s/{B}/Auth/register/verify", new { flowId = flow, account = Contact, code = otherCode == code ? "000000" : otherCode })
                 })
            Assert.That((await Host.PostAsync(path, body)).Status, Is.EqualTo(401), why);

        var verified = await Host.PostAsync($"/v2/s/{B}/Auth/register/verify", new { flowId = flow, account = Contact, code });
        Assert.That(verified.Status, Is.EqualTo(200), verified.Text);
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/register/verify", new { flowId = flow, account = Contact, code })).Status, Is.EqualTo(401), "used code");
        var ticket = verified.Str("ticket")!;
        // xauat 开放加入，但 B 校凭证不能在 A 校路径使用；流程 Id 也不能代替凭证。
        Assert.That((await Host.ConfirmAsync(A, ticket)).Status, Is.EqualTo(401));
        Assert.That((await Host.ConfirmAsync(B, flow!)).Status, Is.EqualTo(401));
        Assert.That(await IdentitySnapshotAsync(), Is.EqualTo(before));

        var invite = await Host.InviteAsync(B, BAdmin, 2);
        Assert.That((await Host.ConfirmAsync(B, ticket, invite)).Status, Is.EqualTo(200));
        var second = await Host.InviteAsync(B, BAdmin, 2);
        Assert.That((await Host.ConfirmAsync(B, ticket, second)).Status, Is.EqualTo(409), "a used ticket cannot be replayed with different proof");

        // 连续错误后流程作废，正确验证码也不再有效。
        started = await Host.PostAsync($"/v2/s/{B}/Auth/send-login-code", new { account = Contact, captchaToken = "synthetic-captcha" });
        code = Host.Delivery.LastCode(Contact);
        for (var i = 0; i < 5; i++)
            Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/login-by-code", new { flowId = started.Str("flowId"), account = Contact, code = "abcdef" })).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/login-by-code", new { flowId = started.Str("flowId"), account = Contact, code })).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/send-login-code", new { account = "x@synthetic.invalid" })).Status, Is.EqualTo(400), "captcha is mandatory");
    }

    [Test]
    public async Task V11_OAuthState_CannotChangeSchoolTargetOrReplay_AndNeverMergesByEmail()
    {
        // 篡改回调参数：学校、用途、回跳与设备都来自服务端状态。
        Host.Provider.User = new() { ["id"] = "tamper", ["name"] = "t" };
        var tampered = await Host.OAuthAsync($"/v2/s/{B}/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl={Done}",
            tamperCallback: url => url + (url.Contains('?') ? "&" : "?") + "school=xauat&slug=xauat&purpose=bind&returnUrl=marketours%3A%2F%2Fevil");
        var query = HttpUtility.ParseQueryString(tampered.Location.Query);
        Assert.That((tampered.Location.Host, query["school"]), Is.EqualTo(("done", B)), tampered.Location.ToString());
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = query["authCode"], codeVerifier = Verifier })).Status, Is.EqualTo(401), "the result belongs to school B");
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/exchange", new { code = query["authCode"], codeVerifier = Verifier })).Str("status"), Is.EqualTo("EnrollmentRequired"));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/exchange", new { code = query["authCode"], codeVerifier = Verifier })).Status, Is.EqualTo(401), "one-time result");

        // 重放整个回调（含原 Cookie）。
        var parts = tampered.LastCallback.Split('\n');
        using (var replay = new HttpRequestMessage(HttpMethod.Get, parts[0]))
        {
            replay.Headers.Add("Cookie", parts[1]);
            using var response = await Host.Http.SendAsync(replay);
            Assert.That((int)response.StatusCode, Is.EqualTo(401));
        }

        // 与已有账号同邮箱：新旧入口都拒绝，不绑定、不建号。
        var before = await IdentitySnapshotAsync();
        foreach (var verified in new[] { "true", "false" })
        {
            Host.Provider.User = new() { ["id"] = "impostor", ["email"] = AccountTestHost.Email(A1).ToUpperInvariant(), ["email_verified"] = verified };
            var done = await Host.OAuthAsync($"/v2/s/{A}/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl={Done}");
            var exchanged = await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = HttpUtility.ParseQueryString(done.Location.Query)["authCode"], codeVerifier = Verifier });
            Assert.That((exchanged.Status, exchanged.HasSession), Is.EqualTo((409, false)), exchanged.Text);
            var legacy = await Host.OAuthAsync($"/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl={Done}");
            Assert.That(legacy.Location.Query, Does.Not.Contain("accessToken"));
            var legacyResult = await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = HttpUtility.ParseQueryString(legacy.Location.Query)["authCode"], codeVerifier = Verifier });
            Assert.That((legacyResult.Status, legacyResult.HasSession), Is.EqualTo((409, false)), legacyResult.Text);
        }

        Assert.That(await IdentitySnapshotAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task V11_Binding_IsExplicit_FixedToTheRequestingAccount_AndUnbindKeepsALoginMethod()
    {
        var session = await Host.SchoolSessionAsync(A, A1);
        Host.Provider.User = new() { ["id"] = "bound-1", ["email"] = "whatever@synthetic.invalid" };
        var intent = await IntentAsync(session.Access);
        // 篡改回调不能改绑到其他账号。
        var bound = await Host.OAuthAsync(intent, tamperCallback: url => url + (url.Contains('?') ? "&" : "?") + "userId=" + A2 + "&accountId=" + A2);
        // 授权完成后仍须由发起会话提交校验值，才写入绑定。
        Assert.That(await CountAsync("\"external_identities\" WHERE \"Subject\" = 'bound-1'"), Is.Zero);
        Assert.That((await ConfirmBindingAsync(session.Access, bound.Location)).Status, Is.EqualTo(200));
        Assert.That(await Host.Database.QueryAsync("SELECT \"AccountId\" FROM \"external_identities\" WHERE \"Subject\" = 'bound-1'"), Is.EqualTo(new[] { A1 }));
        Assert.That((await Host.OAuthAsync(intent)).Location.ToString(), Does.StartWith("status:401"), "one-time intent");
        // 绑定后可用该身份登录原账号。
        var login = await Host.OAuthAsync($"/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl={Done}");
        Assert.That(login.Location.Query, Does.Not.Contain("accessToken"));
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = HttpUtility.ParseQueryString(login.Location.Query)["authCode"], codeVerifier = Verifier })).Str("memberId"), Is.EqualTo(A1));

        // 身份已属于他人：显式拒绝。
        var other = await Host.SchoolSessionAsync(A, A2);
        var conflict = await Host.OAuthAsync(await IntentAsync(other.Access));
        Assert.That((await ConfirmBindingAsync(other.Access, conflict.Location)).Status, Is.EqualTo(409));
        Assert.That(await CountAsync("\"external_identities\" WHERE \"Subject\" = 'bound-1' AND \"AccountId\" = '" + A1 + "'"), Is.EqualTo(1));

        // 发起后注销：回调时目标会话已失效。
        Host.Provider.User = new() { ["id"] = "late" };
        var late = await IntentAsync(other.Access);
        await Host.PostAsync($"/v2/s/{A}/Auth/logout", null, other.Access);
        Assert.That((await Host.OAuthAsync(late)).Location.Query, Does.Contain("errorCode=2000"));
        // 旧入口未登录不能发起绑定。
        Assert.That((await Host.OAuthAsync($"/Auth/external-login?provider=Ours&purpose=bind&returnUrl={Done}")).Location.ToString(), Does.StartWith("status:401"));
        Assert.That(await CountAsync("\"external_identities\" WHERE \"Subject\" = 'late'"), Is.Zero);

        // 解绑需要本次验证码；流程属于发起账号；只剩第三方登录的账号不能解绑。
        var sent = await Host.PostAsync("/v2/account/identities/unbind-code", null, session.Access);
        var code = Host.Delivery.LastCode(AccountTestHost.Email(A1));
        var admin = await Host.SchoolSessionAsync(A, AAdmin);
        Assert.That((await Host.PostAsync("/v2/account/identities/unbind", new { provider = "Ours", flowId = sent.Str("flowId"), code }, admin.Access)).Status, Is.EqualTo(401));
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"IsEmailVerified\" = (1 = 0) WHERE \"id\" = '{A1}'");
        Assert.That((await Host.PostAsync("/v2/account/identities/unbind", new { provider = "Ours", flowId = sent.Str("flowId"), code }, session.Access)).Status, Is.EqualTo(409));
        Assert.That(await CountAsync("\"external_identities\" WHERE \"Subject\" = 'bound-1'"), Is.EqualTo(1));
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"IsEmailVerified\" = (1 = 1) WHERE \"id\" = '{A1}'");
        await FlushThrottleAsync();
        sent = await Host.PostAsync("/v2/account/identities/unbind-code", null, session.Access);
        Assert.That((await Host.PostAsync("/v2/account/identities/unbind", new { provider = "Ours", flowId = sent.Str("flowId"), code = Host.Delivery.LastCode(AccountTestHost.Email(A1)) }, session.Access)).Status, Is.EqualTo(200));
        Assert.That(await CountAsync("\"external_identities\" WHERE \"Subject\" = 'bound-1'"), Is.Zero);
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{A1}' AND \"OursId\" IS NOT NULL"), Is.Zero);

        Task<Reply> ConfirmBindingAsync(string token, Uri location) => Host.PostAsync("/v2/account/identities/bind/confirm",
            new { code = HttpUtility.ParseQueryString(location.Query)["bindCode"], codeVerifier = Verifier }, token);

        async Task<string> IntentAsync(string token)
        {
            var reply = await Host.PostAsync("/v2/account/identities/bind", new { provider = "Ours", returnUrl = "marketours://done", codeChallenge = Challenge }, token);
            Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
            return reply.Json!["data"]!.GetValue<string>();
        }
    }

    [Test]
    public async Task V11_PasswordReset_IsSingleUse_RevokesSessions_AndKeepsTheSchool()
    {
        var old = await Host.SchoolSessionAsync(B, B1);
        var account = AccountTestHost.Email(B1);
        var started = await Host.PostAsync("/v2/account/password/forgot", new { account, captchaToken = "synthetic-captcha" });
        var unknown = await Host.PostAsync("/v2/account/password/forgot", new { account = "nobody@synthetic.invalid", captchaToken = "synthetic-captcha" });
        Assert.That((unknown.Status, unknown.Json!["message"]!.GetValue<string>()), Is.EqualTo((started.Status, started.Json!["message"]!.GetValue<string>())));
        var code = Host.Delivery.LastCode(account);
        var flow = started.Str("flowId");
        object Body(string? id, string target, string value) => new { flowId = id, account = target, code = value, newPassword = "Another-Pass-2" };
        Assert.That((await Host.PostAsync("/v2/account/password/reset", Body(flow, AccountTestHost.Email(BAdmin), code))).Status, Is.EqualTo(401), "other recipient");
        Assert.That((await Host.PostAsync("/v2/account/password/reset", Body(unknown.Str("flowId"), account, code))).Status, Is.EqualTo(401), "other flow");
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/login-by-code", new { flowId = flow, account, code })).Status, Is.EqualTo(401), "other scene");
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Auth/me", old.Access)).Status, Is.EqualTo(200));

        var results = await RaceAsync(Enumerable.Range(0, 4).Select(_ => (Func<Task<Reply>>)(() => Host.PostAsync("/v2/account/password/reset", Body(flow, account, code)))).ToArray());
        Assert.That(results.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 401, 401, 401 }));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Auth/me", old.Access)).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/refresh", new { refreshToken = old.Refresh })).Status, Is.EqualTo(401));
        Assert.That((await Host.LoginAsync(B, B1)).Status, Is.EqualTo(401), "old password");
        var login = await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account, password = "Another-Pass-2" });
        Assert.That((login.Str("status"), login.Str("memberId")), Is.EqualTo(("Authenticated", B1Member)), "the reset neither joins nor changes a school");

        // 停用账号不能借重置或邮箱验证自行恢复。
        var platform = await Host.PlatformAsync();
        Assert.That((await Host.PutAsync($"/v2/platform/accounts/{A2}/status", new { isActive = false, reason = "synthetic" }, platform)).Status, Is.EqualTo(200));
        await Host.PostAsync("/Auth/resend-verification", new { account = AccountTestHost.Email(A2) });
        await Host.SendAsync(HttpMethod.Get, "/Auth/verify-email?token=x&code=" + Host.Delivery.LastCode(AccountTestHost.Email(A2)));
        var reset = await Host.PostAsync("/v2/account/password/forgot", new { account = AccountTestHost.Email(A2), captchaToken = "synthetic-captcha" });
        await Host.PostAsync("/v2/account/password/reset", Body(reset.Str("flowId"), AccountTestHost.Email(A2), Host.Delivery.LastCode(AccountTestHost.Email(A2))));
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/login", new { account = AccountTestHost.Email(A2), password = "Another-Pass-2" })).Status, Is.EqualTo(403));
    }

    private async Task FlushThrottleAsync()
    {
        await using var redis = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(TestAssemblySetup.RedisConnectionString!);
        await foreach (var key in redis.GetServers()[0].KeysAsync(pattern: "mo:v2:flow-throttle:*")) await redis.GetDatabase().KeyDeleteAsync(key);
    }
}
