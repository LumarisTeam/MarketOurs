using System.Web;
using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V10：密码、验证码与 OAuth 首登统一准入；邀请、域名白名单与已有成员。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V10AdmissionTests(Provider provider) : AccountTestBase(provider)
{
    [Test]
    public async Task InviteOrReview_RechecksPolicyAndCapacityAtApproval()
    {
        var platform = await Host.PlatformAsync();
        var policy = await Host.SendAsync(HttpMethod.Patch, $"/v2/platform/schools/{BId}", platform,
            new { expectedVersion = 1, joinPolicy = "InviteOrReview" }, "review");
        Assert.That(policy.Status, Is.EqualTo(200), policy.Text);
        var ticket = await Host.RegisterTicketAsync(B, "quota@synthetic.invalid");
        Assert.That((await Host.ConfirmAsync(B, ticket)).Status, Is.EqualTo(403), "Pilot");
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"Status\" = 'Active' WHERE \"Id\" = '{BId}'");
        Assert.That((await Host.ConfirmAsync(B, ticket)).Str("status"), Is.EqualTo("ReviewPending"));
        var admin = (await Host.SchoolSessionAsync(B, BAdmin)).Access;
        var path = $"/v2/s/{B}/admin/join-requests";
        var url = path + "/" + (await Host.GetAsync(path, admin)).Data[0]!["id"];
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"MemberLimit\" = 1 WHERE \"Id\" = '{BId}'");
        Assert.That((await Host.PutAsync(url, new { approve = true }, admin)).Status, Is.EqualTo(403));
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"MemberLimit\" = NULL, \"JoinPolicy\" = 'Invite' WHERE \"Id\" = '{BId}'");
        Assert.That((await Host.PutAsync(url, new { approve = true }, admin)).Status, Is.EqualTo(403));
        Assert.That((await Host.GetAsync(path, admin)).Data.AsArray(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task InviteOrReview_RequiresLocalAdminOrValidInvite()
    {
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"Status\" = 'Active', \"JoinPolicy\" = 'InviteOrReview' WHERE \"Id\" = '{BId}'");
        var ticket = await Host.RegisterTicketAsync(B, "review@synthetic.invalid");
        Assert.That((await Host.ConfirmAsync(B, ticket, "invalid")).Status, Is.EqualTo(403));
        var pending = await Host.PostAsync($"/v2/s/{B}/memberships/confirm", new { ticket, reason = "campus" });
        Assert.That((pending.Str("status"), pending.HasSession), Is.EqualTo(("ReviewPending", false)), pending.Text);
        Assert.That((await Host.ConfirmAsync(B, ticket)).Str("status"), Is.EqualTo("ReviewPending"));
        var admin = (await Host.SchoolSessionAsync(B, BAdmin)).Access;
        var path = $"/v2/s/{B}/admin/join-requests";
        var retry = await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = "review@synthetic.invalid", password = AccountTestHost.Password });
        Assert.That((retry.Str("status"), retry.HasSession), Is.EqualTo(("ReviewPending", false)), retry.Text);
        var list = await Host.GetAsync(path, admin);
        Assert.That(list.Data.AsArray(), Has.Count.EqualTo(1));
        Assert.That(list.Data[0]!["reason"]!.ToString(), Is.EqualTo("campus"));
        var url = path + "/" + list.Data[0]!["id"];
        var approve = new { approve = true };
        Assert.That((await Host.PutAsync(url, approve, (await Host.SchoolSessionAsync(B, B1)).Access)).Status, Is.EqualTo(403));
        Assert.That((await Host.PutAsync(url.Replace(B, A), approve, (await Host.SchoolSessionAsync(A, AAdmin)).Access)).Status, Is.EqualTo(404));
        var done = await Host.PutAsync(url, approve, admin);
        Assert.That(done.Status, Is.EqualTo(200), done.Text);
        Assert.That((await Host.PutAsync(url, approve, admin)).Status, Is.EqualTo(404));
        var login = await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = "review@synthetic.invalid", password = AccountTestHost.Password });
        Assert.That(login.Str("status"), Is.EqualTo("Authenticated"), login.Text);

        var second = await Host.RegisterTicketAsync(B, "second@synthetic.invalid");
        Assert.That((await Host.ConfirmAsync(B, second)).Str("status"), Is.EqualTo("ReviewPending"));
        var id = (await Host.GetAsync(path, admin)).Data[0]!["id"];
        Assert.That((await Host.PutAsync(path + "/" + id, new { approve = false }, admin)).Status, Is.EqualTo(200));
        Assert.That((await Host.ConfirmAsync(B, second)).Str("status"), Is.EqualTo("ReviewRejected"));
        Assert.That((await Host.ConfirmAsync(B, second, await Host.InviteAsync(B, BAdmin))).Str("status"), Is.EqualTo("Authenticated"));
    }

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
    public async Task V10_XauatEntrances_UseTheSameAdmission_AndClosingJoinKeepsMembers()
    {
        // 开放期：密码注册、验证码与 OAuth 均进入 xauat。
        var joined = new[]
        {
            await Host.RegisterTicketAsync(A, "xauat-register@synthetic.invalid"),
            await CodeTicketAsync("13900000002", A),
            await OAuthTicketAsync(new() { ["id"] = "xauat-oauth", ["name"] = "oauth" }, A)
        };
        foreach (var ticket in joined)
        {
            var confirmed = await Host.ConfirmAsync(A, ticket);
            Assert.That((confirmed.Status, confirmed.Str("status")), Is.EqualTo((200, "Authenticated")), confirmed.Text);
        }
        Assert.That(await CountAsync("\"school_members\" WHERE \"JoinSource\" = 'Open' AND \"SchoolId\" = '" + XauatSchool.Id + "'"), Is.EqualTo(3));

        var platform = await Host.PlatformAsync();
        var closed = await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/" + XauatSchool.Id, platform, new { expectedVersion = 1, joinPolicy = "Closed" }, "close");
        Assert.That(closed.Status, Is.EqualTo(200), closed.Text);
        var before = await IdentitySnapshotAsync();
        Assert.That((await Host.ConfirmAsync(A, await Host.RegisterTicketAsync(A, "closed-register@synthetic.invalid"))).Status, Is.EqualTo(403));
        var codeLogin = await Host.PostAsync($"/v2/s/{A}/Auth/send-login-code", new { account = "13900000003", captchaToken = "synthetic-captcha" });
        var codeOutcome = await Host.PostAsync($"/v2/s/{A}/Auth/login-by-code",
            new { flowId = codeLogin.Str("flowId"), account = "13900000003", code = Host.Delivery.LastCode("13900000003") });
        Assert.That((await Host.ConfirmAsync(A, codeOutcome.Str("ticket")!)).Status, Is.EqualTo(403));
        Assert.That((await Host.ConfirmAsync(A, await OAuthTicketAsync(new() { ["id"] = "closed-oauth", ["name"] = "closed" }, A))).Status, Is.EqualTo(403));
        Assert.That(await IdentitySnapshotAsync(), Is.EqualTo(before));

        // 关闭加入不影响已有成员登录。
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/login", new { account = AccountTestHost.Email(A1), password = AccountTestHost.Password })).Status, Is.EqualTo(200));
        await Host.SchoolSessionAsync(A, A1);
    }

    private async Task<string> CodeTicketAsync(string contact, string slug = B)
    {
        var started = await Host.PostAsync($"/v2/s/{slug}/Auth/send-login-code", new { account = contact, captchaToken = "synthetic-captcha" });
        var verified = await Host.PostAsync($"/v2/s/{slug}/Auth/login-by-code", new { flowId = started.Str("flowId"), account = contact, code = Host.Delivery.LastCode(contact) });
        Assert.That(verified.Str("status"), Is.EqualTo("EnrollmentRequired"), verified.Text);
        return verified.Str("ticket")!;
    }

    private async Task<Reply> OAuthOutcomeAsync(Dictionary<string, string> user, string slug = B)
    {
        Host.Provider.User = user;
        var done = await Host.OAuthAsync($"/v2/s/{slug}/Auth/external-login?provider=Ours&codeChallenge={Challenge}&returnUrl=marketours%3A%2F%2Fdone");
        var query = HttpUtility.ParseQueryString(done.Location.Query);
        Assert.That(query["authCode"], Is.Not.Null, done.Location.ToString());
        Assert.That(done.Location.ToString(), Does.Not.Contain("oken"), "no token may appear in the address");
        return await Host.PostAsync($"/v2/s/{slug}/Auth/exchange", new { code = query["authCode"], codeVerifier = Verifier });
    }

    private async Task<string> OAuthTicketAsync(Dictionary<string, string> user, string slug = B)
    {
        var outcome = await OAuthOutcomeAsync(user, slug);
        Assert.That(outcome.Str("status"), Is.EqualTo("EnrollmentRequired"), outcome.Text);
        return outcome.Str("ticket")!;
    }
}
