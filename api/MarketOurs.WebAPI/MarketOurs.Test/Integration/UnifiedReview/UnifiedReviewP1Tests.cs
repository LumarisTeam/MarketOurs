using System.Net;
using System.Text.Json;
using System.Web;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using MarketOurs.Test.Integration.MultiSchoolM3;
using MarketOurs.WebAPI.Schools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketOurs.Test.Integration.UnifiedReview;

/// <summary>统一审核修复：真实认证、数据库、Redis 与事件消费者；邮件、短信、推送为合成替身。</summary>
public abstract class UnifiedReviewBase(Provider provider) : BusinessTestBase(provider)
{
    protected const string PlatformAccount = "acct-platform-only-admin";
    protected const string Captcha = "synthetic-captcha";

    protected async Task ClearThrottleAsync()
    {
        foreach (var key in await RedisKeysAsync("mo:v2:flow-throttle:*")) await RedisDb.KeyDeleteAsync(key);
    }

    protected Task<Reply> LoginRawAsync(string path, string account) => Host.PostAsync(path, new { account, password = AccountTestHost.Password });

    protected async Task<Reply> CodeLoginAsync(string slug, string account, string? captcha = null)
    {
        await ClearThrottleAsync();
        var sent = await Host.PostAsync($"/v2/s/{slug}/Auth/send-login-code", new { account, captchaToken = captcha ?? Captcha });
        Assert.That(sent.Status, Is.EqualTo(200), sent.Text);
        return await Host.PostAsync($"/v2/s/{slug}/Auth/login-by-code", new { flowId = sent.Str("flowId"), account, code = Host.Delivery.LastCode(account) });
    }

    /// <summary>找回密码并改回原密码，返回重置结果。</summary>
    protected async Task<int> RecoverAsync(string account, string? captcha = null)
    {
        await ClearThrottleAsync();
        var sent = await Host.PostAsync("/v2/account/password/forgot", new { account, captchaToken = captcha ?? Captcha });
        Assert.That(sent.Status, Is.EqualTo(200), sent.Text);
        return (await Host.PostAsync("/v2/account/password/reset", new { flowId = sent.Str("flowId"), account, code = Host.Delivery.LastCode(account), newPassword = AccountTestHost.Password })).Status;
    }

    protected Task<List<string>> ContactsAsync() => Host.Database.QueryAsync("SELECT \"id\", \"Email\", \"Phone\", \"IsEmailVerified\", \"IsPhoneVerified\" FROM \"users\" ORDER BY \"id\"");
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF01ContactTests(Provider provider) : UnifiedReviewBase(provider)
{
    [Test]
    public async Task F01_LegacyProfile_CannotTakeAnyoneElsesContact_AndHoldersStayReachable()
    {
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Phone\" = '13900001111', \"IsPhoneVerified\" = (1 = 1) WHERE \"id\" = '{B1}'");
        var a1 = await TokenAsync(A, A1);
        var before = await ContactsAsync();
        foreach (var body in new object[]
                 {
                     new { email = AccountTestHost.Email(B1) }, new { email = " " + AccountTestHost.Email(PlatformAccount).ToUpperInvariant() }, new { phone = "13900001111" },
                     new { email = AccountTestHost.Email(A2).ToUpperInvariant() }, new { email = "free@synthetic.invalid" }, new { phone = "13900002222" }
                 })
        {
            var reply = await Host.PutAsync("/User/profile", body, a1);
            Assert.That(reply.Status, Is.EqualTo(409), JsonSerializer.Serialize(body) + reply.Text);
        }

        Assert.That(await ContactsAsync(), Is.EqualTo(before));
        Assert.That((await Host.PutAsync("/User/profile", new { name = "renamed", info = "i", email = AccountTestHost.Email(A1).ToUpperInvariant() }, a1)).Status, Is.EqualTo(200), "the same address in another case is not a change");
        Assert.That(await ContactsAsync(), Is.EqualTo(before));

        Assert.That((await LoginRawAsync($"/v2/s/{B}/Auth/login", AccountTestHost.Email(B1))).Str("status"), Is.EqualTo("Authenticated"));
        Assert.That((await LoginRawAsync("/v2/platform/auth/login", AccountTestHost.Email(PlatformAccount))).Status, Is.EqualTo(200));
        Assert.That((await CodeLoginAsync(B, AccountTestHost.Email(B1))).Str("status"), Is.EqualTo("Authenticated"));
        Assert.That(await RecoverAsync(AccountTestHost.Email(B1)), Is.EqualTo(200));
        Assert.That(await RecoverAsync(AccountTestHost.Email(PlatformAccount)), Is.EqualTo(200));
    }

    [Test]
    public async Task F01_UnverifiedSquatting_NeitherBlocksNorCapturesTheRealHolder()
    {
        // 历史遗留的未验证占用：直接写库模拟修复前的结果。
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Email\" = '{AccountTestHost.Email(B1).ToUpperInvariant()}', \"IsEmailVerified\" = (1 = 0) WHERE \"id\" = '{A1}'");
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Email\" = 'newcomer@synthetic.invalid', \"IsEmailVerified\" = (1 = 0) WHERE \"id\" = '{A2}'");
        Assert.That((await LoginRawAsync($"/v2/s/{B}/Auth/login", AccountTestHost.Email(B1))).Str("status"), Is.EqualTo("Authenticated"));
        Assert.That((await CodeLoginAsync(B, AccountTestHost.Email(B1))).Str("memberId"), Is.EqualTo(B1Member));
        Assert.That((await LoginRawAsync("/Auth/login", AccountTestHost.Email(B1))).Status, Is.Not.EqualTo(200), "the squatter cannot sign in with someone else's address");

        // 只有未验证持有人时不能区分历史本人与占用者：不进入其账号，也不另建账号；证明控制权后可认领，占用者失去访问。
        var users = await CountAsync("\"users\"");
        var squatter = await TokenOfAsync("newcomer@synthetic.invalid");
        Assert.That((await CodeLoginAsync(A, "newcomer@synthetic.invalid")).Status, Is.EqualTo(409));
        Assert.That(await RecoverAsync("newcomer@synthetic.invalid"), Is.EqualTo(200));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", squatter)).Status, Is.EqualTo(401));
        Assert.That((await CodeLoginAsync(A, "newcomer@synthetic.invalid")).Str("memberId"), Is.EqualTo(A2));
        Assert.That(await CountAsync("\"users\""), Is.EqualTo(users));
        Assert.That((await ChangeAsync(await TokenAsync(B, B1), "newcomer@synthetic.invalid")).Status, Is.EqualTo(409), "a verified holder keeps the address");
    }

    private async Task<string> TokenOfAsync(string email) => (await LoginRawAsync($"/v2/s/{A}/Auth/login", email)).Tokens.Access;

    private async Task<Reply> ChangeAsync(string token, string contact, string? code = null)
    {
        await ClearThrottleAsync();
        var sent = await Host.PostAsync("/v2/account/contact/send-code", new { contact }, token);
        Assert.That(sent.Status, Is.EqualTo(200), sent.Text);
        return await Host.PostAsync("/v2/account/contact", new { flowId = sent.Str("flowId"), contact, code = code ?? Host.Delivery.LastCode(contact) }, token);
    }

    [Test]
    public async Task F01_VerifiedChange_IsNormalized_AndOnlyOneConcurrentClaimWins()
    {
        var (a1, a2, b1) = (await TokenAsync(A, A1), await TokenAsync(A, A2), await TokenAsync(B, B1));
        Assert.That((await ChangeAsync(a1, "Moved@Synthetic.invalid", "000000")).Status, Is.EqualTo(401));
        Assert.That((await ChangeAsync(a1, "Moved@Synthetic.invalid")).Status, Is.EqualTo(200));
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{A1}' AND \"Email\" = 'moved@synthetic.invalid' AND \"IsEmailVerified\""), Is.EqualTo(1));
        Assert.That((await LoginRawAsync($"/v2/s/{A}/Auth/login", "MOVED@synthetic.invalid")).Str("status"), Is.EqualTo("Authenticated"));

        const string contested = "contested@synthetic.invalid";
        var flows = new List<(string Token, string Flow, string Code)>();
        foreach (var token in new[] { a1, a2, b1 })
        {
            await ClearThrottleAsync();
            var sent = await Host.PostAsync("/v2/account/contact/send-code", new { contact = contested }, token);
            flows.Add((token, sent.Str("flowId")!, Host.Delivery.LastCode(contested)));
        }

        var foreign = await Host.PostAsync("/v2/account/contact", new { flowId = flows[0].Flow, contact = contested, code = flows[0].Code }, b1);
        Assert.That(foreign.Status, Is.EqualTo(401), "a flow belongs to the account that started it");
        var race = await RaceAsync(flows.Select(f => (Func<Task<Reply>>)(() => Host.PostAsync("/v2/account/contact", new { flowId = f.Flow, contact = contested, code = f.Code }, f.Token))).ToArray());
        Assert.That(race.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 409, 409 }), string.Join("\n", race.Select(r => r.Text)));
        Assert.That(await CountAsync($"\"users\" WHERE lower(\"Email\") = '{contested}'"), Is.EqualTo(1));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF02PlatformCapabilityTests(Provider provider) : UnifiedReviewBase(provider)
{
    protected override void Configure(IServiceCollection services)
    {
        base.Configure(services);
        services.Replace(ServiceDescriptor.Singleton<ICaptchaService, CaptchaService>()); // 真实滑块服务
    }

    private async Task<string> SolveAsync()
    {
        var known = await RedisKeysAsync("*");
        var challenge = await Host.GetAsync("/v2/auth/captcha-challenge?scene=register&channel=email");
        Assert.That(challenge.Status, Is.EqualTo(200), challenge.Text);
        var token = challenge.Str("token")!;
        var key = (await RedisKeysAsync("*")).Except(known).Single(k => k.Contains(token));
        var x = int.Parse(System.Text.RegularExpressions.Regex.Match((await RedisDb.StringGetAsync(key)).ToString(), @"\d+").Value);
        var wrong = await Host.PostAsync("/v2/auth/verify-captcha", new { token = "unknown", x });
        Assert.That(wrong.Status, Is.EqualTo(400), wrong.Text);
        var solved = await Host.PostAsync("/v2/auth/verify-captcha", new { token, x });
        Assert.That(solved.Status, Is.EqualTo(200), solved.Text);
        return solved.Json!["data"]!.GetValue<string>();
    }

    private async Task FlowsWorkAsync(string tag)
    {
        Assert.That((await Host.GetAsync("/v2/auth/external-providers")).Status, Is.EqualTo(200));
        await ClearThrottleAsync();
        var account = $"new-{tag}@synthetic.invalid";
        var started = await Host.PostAsync($"/v2/s/{B}/Auth/register", new { account, password = AccountTestHost.Password, name = "n", captchaToken = await SolveAsync() });
        Assert.That(started.Status, Is.EqualTo(200), started.Text);
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Auth/register/verify", new { flowId = started.Str("flowId"), account, code = Host.Delivery.LastCode(account) })).Str("status"), Is.EqualTo("EnrollmentRequired"));
        Assert.That((await CodeLoginAsync(B, AccountTestHost.Email(B1), await SolveAsync())).Str("status"), Is.EqualTo("Authenticated"));
        Assert.That(await RecoverAsync(AccountTestHost.Email(PlatformAccount), await SolveAsync()), Is.EqualTo(200));
    }

    [Test]
    public async Task F02_SuspendedOrExhaustedXauat_DoesNotBlockOtherSchoolsOrRecovery()
    {
        var platform = await Host.PlatformAsync();
        Assert.That((await Host.GetAsync("/Auth/captcha-challenge")).Status, Is.EqualTo(200), "old clients keep their address");
        await ConfigureAsync(platform, AId, new System.Text.Json.Nodes.JsonObject { ["requestLimitPerMinute"] = 1 });
        if (DateTime.UtcNow.Second > 45) await Task.Delay(TimeSpan.FromSeconds(61 - DateTime.UtcNow.Second));
        for (var i = 0; i < 3; i++) await Host.GetAsync("/Post");
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post")).Status, Is.EqualTo(429));
        await FlowsWorkAsync("quota");

        platform = await Host.PlatformAsync();
        Assert.That((await TransitionAsync(platform, AId, "suspend")).Status, Is.EqualTo(200));
        await FlowsWorkAsync("suspended");
        Assert.That((await Host.GetAsync("/Post")).Status, Is.EqualTo(403));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post")).Status, Is.EqualTo(403));
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedReviewF03OAuthTests(Provider provider) : UnifiedReviewBase(provider)
{
    [Test]
    public async Task F03_OnlyExactConfiguredOrigins_AreAccepted_OnEveryEntrance()
    {
        var token = await TokenAsync(A, A1);
        foreach (var url in new[]
                 {
                     "https://attacker.zeabur.app/", "https://evil.xauat.site/", "https://evil.luckyfishes.site/", "https://lumalis.luckyfishes.site.evil.invalid/", "https://lumalis.luckyfishes.site@evil.invalid/",
                     "http://lumalis.luckyfishes.site/", "https://lumalis.luckyfishes.site:8443/", "http://localhost:9999/", "//evil.invalid", "/\\evil.invalid", "/\t/evil.invalid", "javascript:alert(1)"
                 })
        {
            var target = Uri.EscapeDataString(url);
            foreach (var entrance in new[] { $"/v2/s/{A}/Auth/external-login", "/Auth/external-login" })
                Assert.That((await Host.GetAsync($"{entrance}?provider=Ours&codeChallenge={Challenge}&returnUrl={target}")).Status, Is.EqualTo(400), entrance + " " + url);
            Assert.That((await Host.PostAsync("/v2/account/identities/bind", new { provider = "Ours", returnUrl = url, codeChallenge = Challenge }, token)).Status, Is.EqualTo(400), url);
        }

        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl={Uri.EscapeDataString("https://lumalis.luckyfishes.site/s/xauat/login-callback?next=%2F")}")).Status, Is.EqualTo(302));
        var configured = ExternalAuthFlow.AllowedOrigins("https://campus.example.invalid, https://*.zeabur.app, https://x.invalid/path, ftp://x.invalid");
        Assert.That(configured, Is.EquivalentTo(new[] { "https://campus.example.invalid" }));
        Assert.That(ExternalAuthFlow.IsAllowedReturnUrl("https://campus.example.invalid/a?b=c", configured), Is.True);
        Assert.That(ExternalAuthFlow.IsAllowedReturnUrl("https://lumalis.luckyfishes.site/", configured), Is.False, "an explicit list replaces the default");
    }

    [Test]
    public async Task F03_AnInterceptedCode_IsUselessWithoutTheInitiatorsVerifier()
    {
        Host.Provider.User = new() { ["id"] = "f03", ["name"] = "n", ["email"] = "f03@synthetic.invalid", ["email_verified"] = "true" };
        foreach (var entrance in new[] { $"/v2/s/{A}/Auth/external-login", "/Auth/external-login" })
        {
            foreach (var challenge in new[] { "", "&codeChallenge=short", "&codeChallenge=" + new string('*', 43) })
                Assert.That((await Host.GetAsync($"{entrance}?provider=Ours&returnUrl=marketours%3A%2F%2Foauth-callback{challenge}")).Status, Is.EqualTo(400), entrance + challenge);
            async Task<string> CodeAsync()
            {
                var done = await Host.OAuthAsync($"{entrance}?provider=Ours&codeChallenge={Challenge}&returnUrl=marketours%3A%2F%2Foauth-callback");
                Assert.That(done.Location.ToString(), Does.StartWith("marketours://oauth-callback").And.Not.Contain("Token").And.Not.Contain(Challenge));
                return HttpUtility.ParseQueryString(done.Location.Query)["authCode"]!;
            }

            var code = await CodeAsync();
            Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code })).Status, Is.EqualTo(400), "no verifier");
            Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code, codeVerifier = new string('x', 43) })).Status, Is.EqualTo(401));
            Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code, codeVerifier = Verifier })).Status, Is.EqualTo(401), "a wrong guess burns the code");
            Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = await CodeAsync(), codeVerifier = Verifier })).Str("status"), Is.EqualTo("EnrollmentRequired"));
        }
    }
}
