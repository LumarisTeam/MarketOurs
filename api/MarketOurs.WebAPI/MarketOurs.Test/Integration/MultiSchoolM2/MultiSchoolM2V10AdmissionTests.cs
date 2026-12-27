using System.Web;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V10：密码、验证码与 OAuth 首登统一准入；邀请、域名白名单与已有成员。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V10AdmissionTests(Provider provider) : AccountTestBase(provider)
{
    [Test]
    public async Task V10_InviteOnlySchool_EveryFirstLoginNeedsAnInvitation_AndLeavesNoResidue()
    {
        var before = await IdentitySnapshotAsync();
        var tickets = new Dictionary<string, string>
        {
            ["password"] = await Host.RegisterTicketAsync(B, "register@synthetic.invalid"),
            ["email-code"] = await CodeTicketAsync("code@synthetic.invalid"),
            ["phone-code"] = await CodeTicketAsync("13900000001"),
            ["oauth"] = await OAuthTicketAsync(new() { ["id"] = "oauth-new", ["name"] = "oauth" })
        };
        foreach (var (entry, ticket) in tickets)
        {
            var refused = await Host.ConfirmAsync(B, ticket);
            Assert.That((refused.Status, refused.HasSession), Is.EqualTo((403, false)), entry + refused.Text);
            Assert.That((await Host.ConfirmAsync(B, ticket, "wrong-code")).Status, Is.EqualTo(403), entry);
            // 凭证只能用于确认入校，不能当作会话访问业务。
            Assert.That((await Host.PostAsync($"/v2/s/{B}/Post", new { title = "x", content = "x" }, ticket)).Status, Is.EqualTo(401), entry);
        }

        Assert.That(await IdentitySnapshotAsync(), Is.EqualTo(before), "refused admissions must leave no account, identity, member or invite use");

        var invite = await Host.InviteAsync(B, BAdmin, maxUses: 4);
        foreach (var (entry, ticket) in tickets)
        {
            var joined = await Host.ConfirmAsync(B, ticket, invite);
            Assert.That((joined.Status, joined.Str("status")), Is.EqualTo((200, "Authenticated")), entry + joined.Text);
            var me = await Host.GetAsync($"/v2/s/{B}/Auth/me", joined.Tokens.Access);
            Assert.That((me.Str("memberId"), me.Str("role")), Is.EqualTo((joined.Str("memberId"), "Member")), entry);
            Assert.That(await CountAsync($"\"school_members\" WHERE \"Id\" = '{joined.Str("memberId")}' AND \"SchoolId\" = '{BId}' AND \"AccountId\" <> \"Id\" AND \"VerifiedAt\" IS NULL"),
                Is.EqualTo(1), "an invitation admits but does not verify student status");
        }

        // 已有成员重登不再要求或核销邀请。
        var again = await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = "register@synthetic.invalid", password = AccountTestHost.Password });
        Assert.That(again.Str("status"), Is.EqualTo("Authenticated"), again.Text);
        var oauth = await OAuthOutcomeAsync(new() { ["id"] = "oauth-new", ["name"] = "oauth" });
        Assert.That(oauth.Str("status"), Is.EqualTo("Authenticated"), oauth.Text);
        Assert.That(await Host.Database.QueryAsync("SELECT \"UsedCount\", \"MaxUses\" FROM \"school_invites\""), Is.EqualTo(new[] { "4 | 4" }));
        Assert.That(await CountAsync("\"school_invite_uses\""), Is.EqualTo(4));
        // 名额用尽后同一邀请对新账号失效。
        Assert.That((await Host.ConfirmAsync(B, await Host.RegisterTicketAsync(B, "fifth@synthetic.invalid"), invite)).Status, Is.EqualTo(403));
    }

    [Test]
    public async Task V10_VerifiedDomain_RequiresExactDomain_AndActualVerification()
    {
        var platform = await Host.PlatformAsync();
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"Status\" = 'Active' WHERE \"Id\" = '{BId}'");
        var policy = await Host.SendAsync(HttpMethod.Patch, $"/v2/platform/schools/{BId}", platform,
            new { expectedVersion = 1, joinPolicy = "VerifiedDomain", verifiedDomains = new[] { "School.Edu.Invalid" } }, "domain");
        Assert.That(policy.Status, Is.EqualTo(200), policy.Text);

        foreach (var address in new[] { "a@school.edu.invalid.evil.invalid", "a@evilschool.edu.invalid", "a@sub.school.edu.invalid", "a@edu.invalid", "school.edu.invalid@evil.invalid" })
            Assert.That((await Host.ConfirmAsync(B, await Host.RegisterTicketAsync(B, address))).Status, Is.EqualTo(403), address);

        // 域名匹配但没有验证：第三方只声称邮箱、或历史账号的邮箱未验证，都不满足准入。
        var claimed = await OAuthTicketAsync(new() { ["id"] = "claimed", ["email"] = "claimed@school.edu.invalid" });
        Assert.That((await Host.ConfirmAsync(B, claimed)).Status, Is.EqualTo(403));
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"Email\" = 'unverified@school.edu.invalid', \"IsEmailVerified\" = (1 = 0) WHERE \"id\" = '{Unbound}'");
        var login = await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = "unverified@school.edu.invalid", password = AccountTestHost.Password });
        Assert.That(login.Str("status"), Is.EqualTo("EnrollmentRequired"), login.Text);
        Assert.That((await Host.ConfirmAsync(B, login.Str("ticket")!)).Status, Is.EqualTo(403));

        // 完成邮箱验证或提供方明确证实后放行。
        var verified = await Host.ConfirmAsync(B, await Host.RegisterTicketAsync(B, "Student@School.edu.invalid"));
        Assert.That(verified.Str("status"), Is.EqualTo("Authenticated"), verified.Text);
        var proven = await OAuthTicketAsync(new() { ["id"] = "proven", ["email"] = "proven@school.edu.invalid", ["email_verified"] = "true" });
        Assert.That((await Host.ConfirmAsync(B, proven)).Str("status"), Is.EqualTo("Authenticated"));
        Assert.That(await CountAsync($"\"school_members\" WHERE \"JoinSource\" = 'VerifiedDomain' AND \"VerifiedAt\" IS NOT NULL"), Is.EqualTo(2));
    }

    [Test]
    public async Task V10_LegacyXauatEntrances_UseTheSameAdmission_AndClosingJoinKeepsMembers()
    {
        // 开放期：旧注册、旧验证码与旧 OAuth 均进入 xauat。
        Assert.That(await LegacyRegisterAsync("legacy-register@synthetic.invalid"), Is.EqualTo(200));
        Assert.That((await LegacyCodeAsync("13900000002")).Status, Is.EqualTo(200));
        Host.Provider.User = new() { ["id"] = "legacy-oauth", ["name"] = "legacy" };
        var opened = await Host.OAuthAsync($"/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl=marketours%3A%2F%2Fdone");
        var opening = await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = HttpUtility.ParseQueryString(opened.Location.Query)["authCode"], codeVerifier = Verifier });
        Assert.That((await Host.ConfirmAsync(A, opening.Str("ticket")!)).Str("status"), Is.EqualTo("Authenticated"), opened.Location.ToString());
        Assert.That(await CountAsync("\"school_members\" WHERE \"JoinSource\" = 'Open' AND \"SchoolId\" <> '" + BId + "'"), Is.EqualTo(3));

        var platform = await Host.PlatformAsync();
        var closed = await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/" + MarketOurs.Data.Schools.XauatSchool.Id, platform, new { expectedVersion = 1, joinPolicy = "Closed" }, "close");
        Assert.That(closed.Status, Is.EqualTo(200), closed.Text);
        var before = await IdentitySnapshotAsync();
        Assert.That(await LegacyRegisterAsync("closed-register@synthetic.invalid"), Is.EqualTo(403));
        Assert.That((await LegacyCodeAsync("13900000003")).Status, Is.EqualTo(403));
        Host.Provider.User = new() { ["id"] = "closed-oauth", ["name"] = "closed" };
        var refused = await Host.OAuthAsync($"/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl=marketours%3A%2F%2Fdone");
        Assert.That(refused.Location.Query, Does.Not.Contain("accessToken"));
        var refusal = await Host.PostAsync($"/v2/s/{A}/Auth/exchange", new { code = HttpUtility.ParseQueryString(refused.Location.Query)["authCode"], codeVerifier = Verifier });
        Assert.That((await Host.ConfirmAsync(A, refusal.Str("ticket")!)).Status, Is.EqualTo(403));
        Assert.That(await IdentitySnapshotAsync(), Is.EqualTo(before));

        // 关闭加入不影响已有成员登录。
        Assert.That((await LegacyCodeAsync("13900000002")).Status, Is.EqualTo(200));
        Assert.That((await Host.PostAsync("/Auth/login", new { account = AccountTestHost.Email(A1), password = AccountTestHost.Password })).Status, Is.EqualTo(200));
        await Host.SchoolSessionAsync(A, A1);
    }

    private async Task<int> LegacyRegisterAsync(string account)
    {
        var registered = await Host.PostAsync("/Auth/register", new { account, password = AccountTestHost.Password, name = account });
        var token = registered.Json!["data"]!.GetValue<string>();
        Assert.That((await Host.PostAsync("/Auth/send-registration-code", new { regToken = token, captchaToken = "synthetic-captcha" })).Status, Is.EqualTo(200));
        return (await Host.PostAsync("/Auth/verify-registration", new { registrationToken = token, code = Host.Delivery.LastCode(account) })).Status;
    }

    private async Task<Reply> LegacyCodeAsync(string account)
    {
        Assert.That((await Host.PostAsync("/Auth/send-login-code", new { account, captchaToken = "synthetic-captcha" })).Status, Is.EqualTo(200));
        return await Host.PostAsync("/Auth/login-by-code", new { account, code = Host.Delivery.LastCode(account) });
    }

    private async Task<string> CodeTicketAsync(string contact)
    {
        var started = await Host.PostAsync($"/v2/s/{B}/Auth/send-login-code", new { account = contact, captchaToken = "synthetic-captcha" });
        var verified = await Host.PostAsync($"/v2/s/{B}/Auth/login-by-code", new { flowId = started.Str("flowId"), account = contact, code = Host.Delivery.LastCode(contact) });
        Assert.That(verified.Str("status"), Is.EqualTo("EnrollmentRequired"), verified.Text);
        return verified.Str("ticket")!;
    }

    private async Task<Reply> OAuthOutcomeAsync(Dictionary<string, string> user)
    {
        Host.Provider.User = user;
        var done = await Host.OAuthAsync($"/v2/s/{B}/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl=marketours%3A%2F%2Fdone");
        var query = HttpUtility.ParseQueryString(done.Location.Query);
        Assert.That(query["authCode"], Is.Not.Null, done.Location.ToString());
        Assert.That(done.Location.ToString(), Does.Not.Contain("oken"), "no token may appear in the address");
        return await Host.PostAsync($"/v2/s/{B}/Auth/exchange", new { code = query["authCode"], codeVerifier = Verifier });
    }

    private async Task<string> OAuthTicketAsync(Dictionary<string, string> user)
    {
        var outcome = await OAuthOutcomeAsync(user);
        Assert.That(outcome.Str("status"), Is.EqualTo("EnrollmentRequired"), outcome.Text);
        return outcome.Str("ticket")!;
    }
}
