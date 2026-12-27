using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V17：首位管理员定向接任、外校账号转校接任、最后管理员保护与移交。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V17AdminOnboardingTests(Provider provider) : AccountTestBase(provider)
{
    private const string Slug = "campus-c";
    private string _platform = null!;
    private string _school = null!;

    private async Task CreateDraftAsync()
    {
        _platform = await Host.PlatformAsync();
        _school = (await Host.PostAsync("/v2/platform/schools", new { name = "第三校", slug = Slug, template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" }, _platform, "create")).Str("id")!;
        Assert.That((await Host.PostAsync($"/v2/platform/schools/{_school}/initialize", new { template = "campus-v1", expectedVersion = 1 }, _platform, "init")).Str("status"), Is.EqualTo("Ready"));
    }

    private async Task<string> InviteAdminAsync(string email, string key, int days = 7)
    {
        var body = new { email, expiresAt = DateTime.UtcNow.Date.AddDays(days) };
        var reply = await Host.PostAsync($"/v2/platform/schools/{_school}/admin-invitations", body, _platform, key);
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
        var code = Host.Delivery.LastInvite(email);
        Assert.That(reply.Text, Does.Not.Contain(code).And.Not.Contain(email), "the response must not reveal the invitation");
        var sent = Host.Delivery.Sent.Count;
        Assert.That((await Host.PostAsync($"/v2/platform/schools/{_school}/admin-invitations", body, _platform, key)).Str("id"), Is.EqualTo(reply.Str("id")));
        Assert.That(Host.Delivery.Sent, Has.Count.EqualTo(sent), "a replay sends nothing");
        return code;
    }

    private async Task<Reply> AcceptAsync(string inviteCode, string email, string? acceptEmail = null)
    {
        var started = await Host.PostAsync($"/v2/s/{Slug}/admin-invitations/send-code", new { inviteCode, email });
        if (started.Status != 200) return started;
        return await Host.PostAsync($"/v2/s/{Slug}/admin-invitations/accept",
            new { flowId = started.Str("flowId"), inviteCode, email = acceptEmail ?? email, code = Host.Delivery.LastCode(email), name = "负责人", password = AccountTestHost.Password });
    }

    [Test]
    public async Task V17_OnlyTheVerifiedRecipient_BecomesAdmin_AndFailuresConsumeNothing()
    {
        await CreateDraftAsync();
        const string principal = "principal@synthetic.invalid";
        var code = await InviteAdminAsync(principal, "invite-1");
        var before = await IdentitySnapshotAsync();
        Assert.That((await AcceptAsync(code, "someone@synthetic.invalid")).Status, Is.EqualTo(403), "another verified mailbox");
        Assert.That((await AcceptAsync(code, "someone2@synthetic.invalid", principal)).Status, Is.EqualTo(401), "verified one mailbox, claimed another");
        Assert.That((await AcceptAsync("not-a-code", "someone3@synthetic.invalid")).Status, Is.EqualTo(403));

        // 普通邀请不能换取管理权限；过期与撤销的定向邀请无效。
        var ordinary = await Host.InviteAsync(B, BAdmin);
        Assert.That((await AcceptAsync(ordinary, "someone4@synthetic.invalid")).Status, Is.EqualTo(403));
        var expired = await InviteAdminAsync("expired@synthetic.invalid", "invite-expired");
        await Host.Database.ExecuteAsync("UPDATE \"school_invites\" SET \"ExpiresAt\" = \"CreatedAt\" WHERE \"Purpose\" = 'SchoolAdmin' AND \"Id\" IN (SELECT \"TargetId\" FROM \"audit_events\" WHERE \"Action\" = 'school.admin-invitation') AND \"UsedCount\" = 0 AND \"CodeDigest\" = '" + MarketOurs.Data.Schools.SchoolDigests.InviteCode(expired) + "'");
        Assert.That((await AcceptAsync(expired, "expired@synthetic.invalid")).Status, Is.EqualTo(403));
        // 已绑定外校的账号：直接接任被拒，不消耗邀请。
        var bound = await InviteAdminAsync(AccountTestHost.Email(A1), "invite-bound");
        Assert.That((await AcceptAsync(bound, AccountTestHost.Email(A1))).Status, Is.EqualTo(409));
        // 筹备中只有接受手续开放：普通登录、注册、确认入校都不可用。
        Assert.That((await Host.LoginAsync(Slug, Unbound)).Status, Is.EqualTo(404));
        Assert.That((await Host.PostAsync($"/v2/s/{Slug}/Auth/register", new { account = "x@synthetic.invalid", password = AccountTestHost.Password, name = "x", captchaToken = "synthetic-captcha" })).Status, Is.EqualTo(404));
        Assert.That((await Host.ConfirmAsync(Slug, "ticket", code)).Status, Is.EqualTo(404));
        Assert.That((await IdentitySnapshotAsync()).Where(r => !r.StartsWith("invite")), Is.EqualTo(before.Where(r => !r.StartsWith("invite"))));
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0"), Is.Zero);
        // 管理员邀请不能走普通入校。
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"Status\" = 'Pilot' WHERE \"Id\" = '{_school}'");
        Assert.That((await Host.ConfirmAsync(Slug, await Host.RegisterTicketAsync(Slug, "sneaky@synthetic.invalid"), code)).Status, Is.EqualTo(403));
        await Host.Database.ExecuteAsync($"UPDATE \"schools\" SET \"Status\" = 'Draft' WHERE \"Id\" = '{_school}'");

        await FlushThrottleAsync();
        var accepted = await AcceptAsync(code, principal);
        Assert.That((accepted.Status, accepted.Str("role"), accepted.Str("schoolStatus")), Is.EqualTo((200, "SchoolAdmin", "Draft")), accepted.Text);
        Assert.That(accepted.Text, Does.Not.Contain("accessToken"));
        Assert.That((await Host.PostAsync($"/v2/s/{Slug}/Auth/login", new { account = principal, password = AccountTestHost.Password })).Status, Is.EqualTo(404), "ordinary login stays closed in Draft");
        await FlushThrottleAsync();
        Assert.That((await AcceptAsync(code, principal)).Status, Is.EqualTo(403), "already used");
        Assert.That(await CountAsync("\"platform_roles\""), Is.EqualTo(1), "no platform permission is granted");
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Role\", \"JoinSource\" FROM \"school_members\" WHERE \"SchoolId\" = '{_school}'"), Is.EqualTo(new[] { "SchoolAdmin | AdminInvite" }));
    }

    [Test]
    public async Task V17_XauatMember_TakesOverOnlyThroughAnApprovedTransfer()
    {
        await CreateDraftAsync();
        var code = await InviteAdminAsync(AccountTestHost.Email(A1), "invite-a1");
        var account = await Host.AccountSessionAsync(A1);
        // 其他人拿到邀请码也不能据此转校；普通转校不能进入筹备中的学校。
        Assert.That((await Host.PostAsync("/v2/account/transfers", new { targetSlug = Slug, inviteCode = code, confirmed = true }, await Host.AccountSessionAsync(A2))).Status, Is.EqualTo(403));
        Assert.That((await Host.PostAsync("/v2/account/transfers", new { targetSlug = Slug, confirmed = true }, account)).Status, Is.EqualTo(404));
        Assert.That((await Host.PostAsync("/v2/account/transfers", new { targetSlug = Slug, inviteCode = code, confirmed = false }, account)).Status, Is.EqualTo(400));
        var applied = await Host.PostAsync("/v2/account/transfers", new { targetSlug = Slug, inviteCode = code, reason = "接任", confirmed = true }, account);
        Assert.That((applied.Status, applied.Str("status")), Is.EqualTo((200, "Pending")), applied.Text);
        await Host.SchoolSessionAsync(A, A1);
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0"), Is.Zero);

        var approved = await Host.PostAsync($"/v2/platform/transfers/{applied.Str("id")}/approve", new { reason = "synthetic" }, _platform);
        Assert.That((approved.Status, approved.Str("status")), Is.EqualTo((200, "Approved")), approved.Text);
        Assert.That(await Host.Database.QueryAsync($"SELECT \"SchoolId\", \"Status\", \"Role\" FROM \"school_members\" WHERE \"AccountId\" = '{A1}' ORDER BY \"Status\""),
            Is.EqualTo(new[] { $"{_school} | Active | SchoolAdmin", $"{MarketOurs.Data.Schools.XauatSchool.Id} | Left | Member" }));
        Assert.That((await Host.GetAsync("/v2/platform/schools/" + _school, _platform)).Data["missingRequirements"]!.AsArray(), Is.Empty);
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" = 1"), Is.EqualTo(1));
    }

    [Test]
    public async Task V17_LastAdministrator_IsProtected_UntilHandover_EvenUnderConcurrency()
    {
        var admin = await Host.SchoolSessionAsync(B, BAdmin);
        const string adminMember = "mbr-pilot-b-admin";
        Task<Reply> Role(string member, string role, string token) => Host.PutAsync($"/v2/s/{B}/admin/members/{member}/role", new { role }, token);
        Assert.That((await Role(adminMember, "Member", admin.Access)).Status, Is.EqualTo(409));
        Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "x", confirmed = true }, admin.Access)).Status, Is.EqualTo(409));
        var platform = await Host.PlatformAsync();
        Assert.That((await Host.PutAsync($"/v2/platform/accounts/{BAdmin}/status", new { isActive = false, reason = "x" }, platform)).Status, Is.EqualTo(409));
        // 停用账号的管理员不算有效继任者。
        await Host.Database.ExecuteAsync("UPDATE \"school_members\" SET \"Role\" = 'SchoolAdmin' WHERE \"Id\" = 'mbr-pilot-b-2'");
        await Host.Database.ExecuteAsync("UPDATE \"users\" SET \"IsActive\" = (1 = 0) WHERE \"id\" = 'acct-pilot-b-2'");
        Assert.That((await Role(adminMember, "Member", admin.Access)).Status, Is.EqualTo(409));
        await Host.Database.ExecuteAsync("UPDATE \"users\" SET \"IsActive\" = (1 = 1) WHERE \"id\" = 'acct-pilot-b-2'");

        // 两位管理员同时撤销对方：最多一个成功，始终保留至少一位。
        var second = await Host.SchoolSessionAsync(B, "acct-pilot-b-2");
        var results = await RaceAsync(() => Role("mbr-pilot-b-2", "Member", admin.Access), () => Role(adminMember, "Member", second.Access));
        Assert.That(results.Count(r => r.Status == 200), Is.EqualTo(1), string.Join("\n", results.Select(r => r.Text)));
        Assert.That(await CountAsync($"\"school_members\" WHERE \"SchoolId\" = '{BId}' AND \"Role\" = 'SchoolAdmin' AND \"Status\" = 'Active'"), Is.EqualTo(1));

        // 先确认继任者再撤销前任。
        var current = results[0].Status == 200 ? (Token: admin.Access, Member: adminMember) : (Token: second.Access, Member: "mbr-pilot-b-2");
        Assert.That((await Role(B1Member, "SchoolAdmin", current.Token)).Status, Is.EqualTo(200));
        var successor = await Host.SchoolSessionAsync(B, B1);
        Assert.That((await Role(current.Member, "Member", successor.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/admin/members", current.Token)).Status, Is.EqualTo(401));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/admin/members", successor.Access)).Status, Is.EqualTo(200));
    }

    private static async Task FlushThrottleAsync()
    {
        await using var redis = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(TestAssemblySetup.RedisConnectionString!);
        await foreach (var key in redis.GetServers()[0].KeysAsync(pattern: "mo:v2:flow-throttle:*")) await redis.GetDatabase().KeyDeleteAsync(key);
    }
}
