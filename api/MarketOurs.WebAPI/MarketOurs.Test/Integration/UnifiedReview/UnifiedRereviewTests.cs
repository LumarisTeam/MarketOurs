using System.Web;
using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using MarketOurs.Test.Integration.MultiSchoolM5M6;
using Microsoft.Extensions.DependencyInjection;
using LegacyPost = MarketOurs.Test.MultiSchool.LegacyV24.PostModel;
using LegacyUser = MarketOurs.Test.MultiSchool.LegacyV24.UserModel;

namespace MarketOurs.Test.Integration.UnifiedReview;

/// <summary>
/// R01：旧版应用写入的账号默认未验证联系方式。先在旧结构中按旧版行为写入，再经真实迁移命令升级，宿主不改动验证标记。
/// </summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedRereviewR01UnverifiedHistoryTests(Provider provider) : RolloutTestBase(provider)
{
    private const string Mail = "history@campus.localhost";
    private const string Phone = "13900007777";
    private const string Captcha = "synthetic-captcha";
    private const string Claimed = "claimed-pass-1";

    protected override bool VerifyContacts => false;

    protected override async Task<SchoolDatabase?> CreateDatabaseAsync() => await UpgradeAsync(Provider, async database =>
    {
        await using var legacy = database.Legacy();
        void Add(string id, string email, string phone = "", bool emailVerified = false, bool phoneVerified = false, string? ours = null) => legacy.Users.Add(new LegacyUser
        {
            Id = id, Name = id, Password = "x", Email = email, Phone = phone, IsEmailVerified = emailVerified, IsPhoneVerified = phoneVerified, OursId = ours, Role = "User"
        });
        Add("h-mail", "History@Campus.localhost", ours: "ours-history");
        Add("h-phone", "", Phone);
        Add("h-ticket", "ticket@campus.localhost");
        Add("h-twin-1", "twin@campus.localhost");
        Add("h-twin-2", "TWIN@campus.localhost");
        Add("h-owner", "owned@campus.localhost", emailVerified: true);
        Add("h-squat", "OWNED@campus.localhost");
        Add("h-mixed", "mixed@campus.localhost", "13900008888", phoneVerified: true);
        legacy.Posts.Add(new LegacyPost { Id = "h-post", Title = "history", Content = "c", UserId = "h-mail", IsReview = true });
        await legacy.SaveChangesAsync();
    });

    private async Task ClearThrottleAsync()
    {
        foreach (var key in await RedisKeysAsync("mo:v2:flow-throttle:*")) await RedisDb.KeyDeleteAsync(key);
    }

    private Task<Reply> SignInAsync(string account, string secret = AccountTestHost.Password, string path = "/v2/s/xauat/Auth/login") => Host.PostAsync(path, new { account, password = secret });

    private async Task<Reply> CodeAsync(string account)
    {
        await ClearThrottleAsync();
        var sent = await Host.PostAsync("/v2/s/xauat/Auth/send-login-code", new { account, captchaToken = Captcha });
        return await Host.PostAsync("/v2/s/xauat/Auth/login-by-code", new { flowId = sent.Str("flowId"), account, code = Host.Delivery.LastCode(account) });
    }

    private async Task<Reply> OAuthAsync(Dictionary<string, string> user)
    {
        Host.Provider.User = user;
        var done = await Host.OAuthAsync($"/v2/s/{A}/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl=marketours%3A%2F%2Fdone");
        return await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = HttpUtility.ParseQueryString(done.Location.Query)["authCode"], codeVerifier = Verifier });
    }

    private async Task<(string Flow, string Code)> ForgotAsync(string account)
    {
        await ClearThrottleAsync();
        var sent = await Host.PostAsync("/v2/account/password/forgot", new { account, captchaToken = Captcha });
        Assert.That(sent.Status, Is.EqualTo(200), sent.Text);
        return (sent.Str("flowId")!, Host.Delivery.LastCode(account));
    }

    private Task<Reply> ResetAsync((string Flow, string Code) proof, string account, string secret = Claimed) =>
        Host.PostAsync("/v2/account/password/reset", new { flowId = proof.Flow, account, code = proof.Code, newPassword = secret });

    [Test]
    public async Task R01_NoEntranceCreatesADuplicate_AndTheOriginalPasswordKeepsWorking()
    {
        var before = (await IdentitySnapshotAsync()).Where(r => !r.StartsWith("invite")).ToList();
        var results = new List<(string Name, Reply Reply)>();
        foreach (var contact in new[] { Mail, Phone })
        {
            results.Add(("v2 code " + contact, await CodeAsync(contact)));
            await ClearThrottleAsync();
            var started = await Host.PostAsync("/v2/s/xauat/Auth/register", new { account = contact, password = Claimed, name = "n", captchaToken = Captcha });
            results.Add(("v2 register " + contact, await Host.PostAsync("/v2/s/xauat/Auth/register/verify", new { flowId = started.Str("flowId"), account = contact, code = Host.Delivery.LastCode(contact) })));
        }

        foreach (var verified in new[] { "true", "false" })
            results.Add(("oauth " + verified, await OAuthAsync(new() { ["id"] = "newcomer", ["email"] = Mail, ["email_verified"] = verified })));

        var pilot = (await CreateDraftAsync()) with { Principal = Mail };
        Assert.That((await InitializeAsync(pilot)).Str("status"), Is.EqualTo("Ready"));
        results.Add(("admin invitation", await AcceptAsync(pilot, await InvitePrincipalAsync(pilot), Mail)));
        TestContext.Out.WriteLine(string.Join("\n", results.Select(r => $"{r.Name}: {r.Reply.Status} {r.Reply.Json?["errorCode"]}")));
        Assert.That(results.Where(r => r.Reply.Status != 409).Select(r => $"{r.Name}: {r.Reply.Status}"), Is.Empty);
        Assert.That((await IdentitySnapshotAsync()).Where(r => !r.StartsWith("invite")), Is.EqualTo(before), "nothing is created, merged or marked verified");
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0"), Is.Zero);

        foreach (var (contact, member) in new[] { (Mail, "h-mail"), (Phone, "h-phone") })
        {
            Assert.That((await SignInAsync(contact)).Str("memberId"), Is.EqualTo(member));
            Assert.That((await SignInAsync(contact, path: "/Auth/login")).Status, Is.EqualTo(404), "legacy login route is removed");
        }

        // 注册流程开始后才出现未验证账号时，验证步骤同样拒绝。
        await ClearThrottleAsync();
        var late = await Host.PostAsync("/v2/s/xauat/Auth/register", new { account = "late@campus.localhost", password = Claimed, name = "late", captchaToken = Captcha });
        Assert.That(late.Status, Is.EqualTo(200), late.Text);
        await Host.Database.ExecuteAsync("UPDATE \"users\" SET \"Email\" = 'late@campus.localhost' WHERE \"id\" = 'h-ticket'");
        Assert.That((await Host.PostAsync("/v2/s/xauat/Auth/register/verify", new { flowId = late.Str("flowId"), account = "late@campus.localhost", code = Host.Delivery.LastCode("late@campus.localhost") })).Status, Is.EqualTo(409));
    }

    [Test]
    public async Task R01_Claim_KeepsTheAccount_AndEndsEveryEarlierAccess()
    {
        var old = (await SignInAsync(Mail)).Tokens;
        Assert.That((await Host.PutAsync($"/v2/s/{A}/Notification/device", new { provider = "jpush", token = "old-phone" }, old.Access)).Status, Is.EqualTo(200));
        await RedisDb.StringSetAsync("refresh_token:pre-upgrade_Web", "h-mail", TimeSpan.FromMinutes(5));
        // 未入校账号在认领前以旧密码取得的入校凭证。
        await Host.Database.ExecuteAsync("UPDATE \"school_members\" SET \"Status\" = 'Left' WHERE \"Id\" = 'h-ticket'");
        var ticket = (await SignInAsync("ticket@campus.localhost")).Str("ticket")!;
        Assert.That((await ResetAsync(await ForgotAsync("ticket@campus.localhost"), "ticket@campus.localhost")).Status, Is.EqualTo(200));
        Assert.That((await Host.ConfirmAsync(A, ticket)).Status, Is.EqualTo(401), "a ticket issued to the old password is void");

        var users = await CountAsync("\"users\"");
        var claimed = await ResetAsync(await ForgotAsync("HISTORY@campus.localhost"), Mail);
        Assert.That(claimed.Status, Is.EqualTo(200), claimed.Text);
        Assert.That(await Host.Database.QueryAsync("SELECT \"id\", \"Email\", \"OursId\" FROM \"users\" WHERE \"IsEmailVerified\" AND lower(\"Email\") = 'history@campus.localhost'"), Is.EqualTo(new[] { $"h-mail | {Mail} | <null>" }));
        Assert.That(await CountAsync("\"users\""), Is.EqualTo(users));
        Assert.That(await Host.Database.QueryAsync("SELECT \"UserId\", \"SchoolId\" FROM \"posts\" WHERE \"Id\" = 'h-post'"), Is.EqualTo(new[] { "h-mail | " + XauatSchool.Id }));
        Assert.That(await CountAsync("\"external_identities\" WHERE \"AccountId\" = 'h-mail'"), Is.Zero);
        Assert.That(await CountAsync("\"device_bindings\" WHERE \"AccountId\" = 'h-mail'"), Is.Zero);
        Assert.That(await CountAsync("\"audit_events\" WHERE \"Action\" = 'account.claim-contact' AND \"TargetId\" = 'h-mail'"), Is.EqualTo(1));

        foreach (var path in new[] { "/v2/s/xauat/Auth/login", "/v2/account/login" })
            Assert.That((await SignInAsync(Mail, path: path)).Status, Is.EqualTo(401), "the old password is dead: " + path);
        Assert.That((await SignInAsync(Mail, path: "/Auth/login")).Status, Is.EqualTo(404), "legacy login route is removed");
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", old.Access)).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/refresh", new { refreshToken = old.Refresh, deviceType = "Web" })).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync("/Auth/refresh", new { refreshToken = "pre-upgrade_Web", deviceType = "Web" })).Status, Is.EqualTo(404), "legacy refresh route is removed");
        Assert.That((await OAuthAsync(new() { ["id"] = "ours-history" })).Str("status"), Is.EqualTo("EnrollmentRequired"), "the earlier third-party identity no longer opens the account");

        Assert.That((await SignInAsync(Mail, Claimed)).Str("memberId"), Is.EqualTo("h-mail"));
        Assert.That((await SignInAsync(Mail, Claimed, "/Auth/login")).Status, Is.EqualTo(404));
        Assert.That((await CodeAsync(Mail)).Str("memberId"), Is.EqualTo("h-mail"));
        Assert.That((await Host.PostAsync("/Auth/send-login-code", new { account = Mail, captchaToken = Captcha })).Status, Is.EqualTo(404), "legacy login code route is removed");

        // 找回入口执行同一认领。
        var phone = (await SignInAsync(Phone)).Tokens;
        await ClearThrottleAsync();
        var forgot = await Host.PostAsync("/v2/account/password/forgot", new { account = Phone, captchaToken = Captcha });
        Assert.That(forgot.Status, Is.EqualTo(200), forgot.Text);
        var resetCode = Host.Delivery.LastCode(Phone);
        // 旧密码的登录与认领同时到达：先后不论，认领之后旧密码得到的会话全部无效。
        var paths = new[] { "/v2/s/xauat/Auth/login", "/v2/account/login" };
        var race = await RaceAsync(Enumerable.Range(0, 8).Select(i => (Func<Task<Reply>>)(async () =>
        {
            await Task.Delay(i * 15);
            return await SignInAsync(Phone, path: paths[i % 2]);
        })).Append(() => Host.PostAsync("/v2/account/password/reset", new { flowId = forgot.Str("flowId"), account = Phone, code = resetCode, newPassword = Claimed })).ToArray());
        Assert.That(race[^1].Status, Is.EqualTo(200), race[^1].Text);
        foreach (var (reply, i) in race[..^1].Select((r, i) => (r, i)).Where(x => x.r.Status == 200))
        {
            var access = i % 2 == 0 ? reply.Tokens.Access : reply.Pair.Access;
            Assert.That((await Host.GetAsync(i % 2 == 1 ? "/v2/account" : $"/v2/s/{A}/Auth/me", access)).Status, Is.EqualTo(401), "a session of the old password survived");
        }

        var issuer = Assert.ThrowsAsync<MarketOurs.DataAPI.Exceptions.AuthException>(async () =>
        {
            await using var scope = Host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<MarketOurs.DataAPI.Services.Accounts.ISessionService>().IssueSchoolAsync("h-phone", XauatSchool.Id, "Web", default, 1);
        });
        Assert.That(issuer!.HttpStatusCode, Is.EqualTo(401), "credentials checked before the claim cannot obtain a session after it");
        Assert.That(await CountAsync("\"users\" WHERE \"id\" = 'h-phone' AND \"IsPhoneVerified\""), Is.EqualTo(1));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", phone.Access)).Status, Is.EqualTo(401));
        Assert.That((await CodeAsync(Phone)).Str("memberId"), Is.EqualTo("h-phone"));
    }

    [Test]
    public async Task R01_AmbiguousOrOwnedContacts_AreNeverHandedOver()
    {
        var before = await Host.Database.QueryAsync("SELECT \"id\", \"Email\", \"Password\", \"IsEmailVerified\", \"SessionVersion\" FROM \"users\" WHERE \"id\" LIKE 'h-%' ORDER BY \"id\"");
        foreach (var contact in new[] { "twin@campus.localhost", "mixed@campus.localhost" })
        {
            var refused = await ResetAsync(await ForgotAsync(contact), contact);
            Assert.That(refused.Status, Is.EqualTo(409), contact + refused.Text);
            Assert.That((await CodeAsync(contact)).Status, Is.EqualTo(409), contact);
            await ClearThrottleAsync();
            var fuzzy = await Host.PostAsync("/v2/account/password/forgot", new { account = contact, captchaToken = Captcha });
            Assert.That(fuzzy.Status, Is.EqualTo(200), "nothing is disclosed before proof");
            Assert.That((await Host.PostAsync("/v2/account/password/reset", new { flowId = fuzzy.Str("flowId"), account = contact, code = Host.Delivery.LastCode(contact), newPassword = Claimed })).Status, Is.EqualTo(409), contact);
        }

        // 其他账号验证同一地址，不能挤掉未验证的历史持有人。
        var token = (await SignInAsync(AccountTestHost.Email(Member))).Tokens.Access;
        await ClearThrottleAsync();
        var sent = await Host.PostAsync("/v2/account/contact/send-code", new { contact = Mail }, token);
        Assert.That((await Host.PostAsync("/v2/account/contact", new { flowId = sent.Str("flowId"), contact = Mail, code = Host.Delivery.LastCode(Mail) }, token)).Status, Is.EqualTo(409));
        Assert.That(await Host.Database.QueryAsync("SELECT \"id\", \"Email\", \"Password\", \"IsEmailVerified\", \"SessionVersion\" FROM \"users\" WHERE \"id\" LIKE 'h-%' ORDER BY \"id\""), Is.EqualTo(before));

        // 已验证持有人不受占用影响；占用者得不到访问。
        Assert.That((await CodeAsync("mixed@campus.localhost")).Status, Is.EqualTo(409));
        Assert.That((await CodeAsync("13900008888")).Str("memberId"), Is.EqualTo("h-mixed"), "the verified phone still opens it");
        Assert.That((await SignInAsync("owned@campus.localhost")).Str("memberId"), Is.EqualTo("h-owner"));
        Assert.That((await CodeAsync("owned@campus.localhost")).Str("memberId"), Is.EqualTo("h-owner"));
        Assert.That((await ResetAsync(await ForgotAsync("owned@campus.localhost"), "owned@campus.localhost")).Status, Is.EqualTo(200));
        Assert.That((await SignInAsync("owned@campus.localhost", Claimed)).Str("memberId"), Is.EqualTo("h-owner"));
        Assert.That(await CountAsync("\"users\" WHERE \"id\" = 'h-squat' AND NOT \"IsEmailVerified\""), Is.EqualTo(1));
    }

    [Test]
    public async Task R01_ConcurrentClaimsAndLogins_HaveOneWinner()
    {
        var first = await ForgotAsync(Mail);
        var second = await ForgotAsync(Mail);
        await ClearThrottleAsync();
        var sent = await Host.PostAsync("/v2/s/xauat/Auth/send-login-code", new { account = Mail, captchaToken = Captcha });
        var login = new { flowId = sent.Str("flowId"), account = Mail, code = Host.Delivery.LastCode(Mail) };
        var race = await RaceAsync(() => ResetAsync(first, Mail, "winner-first"), () => ResetAsync(first, Mail, "winner-first"), () => ResetAsync(second, Mail, "winner-second"),
            () => Host.PostAsync("/v2/s/xauat/Auth/login-by-code", login));
        Assert.That(race.Take(3).Count(r => r.Status == 200), Is.EqualTo(1), string.Join("\n", race.Select(r => r.Text)));
        Assert.That(race.Take(3).Where(r => r.Status != 200).Select(r => r.Status), Is.All.EqualTo(401));
        Assert.That(race[3].Status == 409 || race[3].Str("memberId") == "h-mail", Is.True, race[3].Text);
        Assert.That(await CountAsync($"\"users\" WHERE lower(\"Email\") = '{Mail}'"), Is.EqualTo(1));
        Assert.That(await CountAsync("\"audit_events\" WHERE \"Action\" = 'account.claim-contact'"), Is.EqualTo(1));
        Assert.That((await SignInAsync(Mail, race[2].Status == 200 ? "winner-second" : "winner-first")).Str("memberId"), Is.EqualTo("h-mail"));
    }

    [Test]
    public async Task R01_MigrationReport_CountsUnverifiedAccounts()
    {
        var report = (await Host.Database.QueryAsync("SELECT \"Report\" FROM \"school_reconciliation_reports\" ORDER BY \"RunNumber\"")).Last();
        foreach (var (name, count) in new[] { ("accounts-email-unverified", 6), ("accounts-phone-unverified", 4), ("contacts-unverified-ambiguous", 1) })
            Assert.That(report, Does.Match($"\"{name}\":\\s*{count}\\b"), name + report[..Math.Min(report.Length, 200)]);
        Assert.That(report, Does.Not.Contain("campus.localhost"), "only counts are reported");
    }
}

[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class UnifiedRereviewR05BindingTests(Provider provider) : UnifiedReviewBase(provider)
{
    private const string Done = "marketours://oauth-callback";

    private Task<Reply> StartAsync(string token, string? codeChallenge) => Host.PostAsync("/v2/account/identities/bind", new { provider = "Ours", returnUrl = Done, codeChallenge }, token);

    /// <summary>授权由另一个没有会话的浏览器完成，返回回跳中的参数。</summary>
    private async Task<System.Collections.Specialized.NameValueCollection> AuthorizeAsync(string token, string subject)
    {
        var started = await StartAsync(token, Challenge);
        Assert.That(started.Status, Is.EqualTo(200), started.Text);
        Host.Provider.User = new() { ["id"] = subject };
        var done = await Host.OAuthAsync(started.Json!["data"]!.GetValue<string>());
        return HttpUtility.ParseQueryString(done.Location.Query);
    }

    private Task<Reply> ConfirmAsync(string token, string? code, string? codeVerifier) => Host.PostAsync("/v2/account/identities/bind/confirm", new { code, codeVerifier }, token);
    private Task<long> BoundAsync(string subject) => CountAsync($"\"external_identities\" WHERE \"Subject\" = '{subject}'");

    [Test]
    public async Task R05_AuthorizationElsewhere_BindsNothing_UntilTheOriginalSessionConfirms()
    {
        var a1 = await TokenAsync(A, A1);
        foreach (var challenge in new[] { null, "short" }) Assert.That((await StartAsync(a1, challenge)).Status, Is.EqualTo(400), "no proof of the initiator");

        var query = await AuthorizeAsync(a1, "victim");
        Assert.That(await BoundAsync("victim"), Is.Zero, "completing the authorization writes nothing");
        Assert.That((query["bound"], query["bindCode"] != null), Is.EqualTo(((string?)null, true)), query.ToString());
        var code = query["bindCode"];

        // 其他账号、同一账号的其他会话都不能确认，也不能作废它。
        foreach (var other in new[] { await TokenAsync(A, A2), await TokenAsync(B, B1), (await Host.SchoolSessionAsync(A, A1, "Mobile")).Access })
            Assert.That((await ConfirmAsync(other, code, Verifier)).Status, Is.EqualTo(400));
        Assert.That((await Host.PostAsync("/v2/account/identities/bind/confirm", new { code, codeVerifier = Verifier })).Status, Is.EqualTo(401), "anonymous");
        Assert.That((await ConfirmAsync(a1, code, null)).Status, Is.EqualTo(400));
        Assert.That(await BoundAsync("victim"), Is.Zero);
        Assert.That((await ConfirmAsync(a1, code, Verifier)).Status, Is.EqualTo(200));
        Assert.That(await Host.Database.QueryAsync("SELECT \"AccountId\" FROM \"external_identities\" WHERE \"Subject\" = 'victim'"), Is.EqualTo(new[] { A1 }));
        Assert.That(await CountAsync("\"audit_events\" WHERE \"Action\" = 'account.bind-identity'"), Is.EqualTo(1));
        Assert.That((await ConfirmAsync(a1, code, Verifier)).Status, Is.EqualTo(400), "one-time");
    }

    [Test]
    public async Task R05_WrongVerifier_Logout_Conflict_AndRaces_AreRefused()
    {
        var a1 = await TokenAsync(A, A1);
        var code = (await AuthorizeAsync(a1, "guess"))["bindCode"];
        Assert.That((await ConfirmAsync(a1, code, new string('x', 43))).Status, Is.EqualTo(400));
        Assert.That((await ConfirmAsync(a1, code, Verifier)).Status, Is.EqualTo(400), "a wrong value voids the authorization");
        Assert.That(await BoundAsync("guess"), Is.Zero);

        code = (await AuthorizeAsync(a1, "race"))["bindCode"];
        var race = await RaceAsync(() => ConfirmAsync(a1, code, Verifier), () => ConfirmAsync(a1, code, Verifier), () => ConfirmAsync(a1, code, Verifier));
        Assert.That(race.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 400, 400 }));

        var a2 = await TokenAsync(A, A2);
        code = (await AuthorizeAsync(a2, "race"))["bindCode"];
        Assert.That((await ConfirmAsync(a2, code, Verifier)).Status, Is.EqualTo(409), "already owned by another account");
        Assert.That(await Host.Database.QueryAsync("SELECT \"AccountId\" FROM \"external_identities\" WHERE \"Subject\" = 'race'"), Is.EqualTo(new[] { A1 }));

        code = (await AuthorizeAsync(a2, "late"))["bindCode"];
        await Host.PostAsync($"/v2/s/{A}/Auth/logout", null, a2);
        Assert.That((await ConfirmAsync(a2, code, Verifier)).Status, Is.EqualTo(401));
        Assert.That((await ConfirmAsync(await TokenAsync(A, A2), code, Verifier)).Status, Is.EqualTo(400), "a new session of the same account did not start it");
        Assert.That(await BoundAsync("late"), Is.Zero);
    }

    [Test]
    public async Task R05_LegacyBindingEntrance_IsRemoved()
    {
        var a1 = await TokenAsync(A, A1);
        var start = $"/Auth/external-login?provider=Ours&purpose=bind&returnUrl={Uri.EscapeDataString(Done)}&codeChallenge={Challenge}";
        Assert.That((await Host.GetAsync(start)).Status, Is.EqualTo(404));
        Assert.That(await BoundAsync("legacy"), Is.Zero);
    }
}
