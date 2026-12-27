using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V21：冻结不能绕过，重返不恢复旧权限，最后管理员须先移交，处分全程可追溯。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V21SanctionTests(Provider provider) : AccountTestBase(provider)
{
    private string _platform = null!;

    private Task<Reply> TransferAsync(string token, string slug, string? invite) =>
        Host.PostAsync("/v2/account/transfers", new { targetSlug = slug, inviteCode = invite, reason = "x", confirmed = true }, token);

    private Task<Reply> ApproveAsync(string id, object body) => Host.PostAsync($"/v2/platform/transfers/{id}/approve", body, _platform);

    [Test]
    public async Task V21_SuspendedMember_CannotEscapeByLeavingTransferringOrRejoining()
    {
        _platform = await Host.PlatformAsync();
        var admin = await Host.SchoolSessionAsync(A, AAdmin);
        Assert.That((await Host.PutAsync($"/v2/s/{A}/admin/members/{A1}/status", new { suspended = true, reason = "违规交易" }, admin.Access)).Status, Is.EqualTo(200));
        var account = await Host.AccountSessionAsync(A1);
        Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "x", confirmed = true }, account)).Status, Is.EqualTo(403));
        // 用本校凭证重新入校不能解除冻结；其他学校也不能直接加入。
        Assert.That((await Host.LoginAsync(A, A1)).Status, Is.EqualTo(403));
        Assert.That((await Host.LoginAsync(B, A1)).Str("status"), Is.EqualTo("BoundElsewhere"));

        var applied = await TransferAsync(account, B, await Host.InviteAsync(B, BAdmin));
        Assert.That((applied.Status, applied.Data["sourceSuspended"]!.GetValue<bool>()), Is.EqualTo((200, true)), applied.Text);
        Assert.That((await ApproveAsync(applied.Str("id")!, new { reason = "常规批准" })).Status, Is.EqualTo(403), "a sanction needs an explicit platform review");
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Status\", \"SuspensionReason\" FROM \"school_members\" WHERE \"AccountId\" = '{A1}'"), Is.EqualTo(new[] { "Suspended | 违规交易" }));
        var approved = await ApproveAsync(applied.Str("id")!, new { reason = "已复核处分", reviewedSanction = true });
        Assert.That(approved.Status, Is.EqualTo(200), approved.Text);
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Status\", \"SuspensionReason\" FROM \"school_members\" WHERE \"Id\" = '{A1}'"), Is.EqualTo(new[] { "Left | 违规交易" }), "the sanction stays on the original member");

        // 离开乙校后重返原校：原处分未复核前被拒绝。
        var b = await Host.SchoolSessionAsync(B, A1);
        Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "x", confirmed = true }, b.Access)).Status, Is.EqualTo(200));
        var ticket = (await Host.LoginAsync(A, A1)).Str("ticket")!;
        Assert.That((await Host.ConfirmAsync(A, ticket)).Status, Is.EqualTo(403));
        var appeal = await Host.PostAsync("/v2/account/appeals", new { kind = "Suspension", schoolSlug = A, statement = "申请复核" }, await Host.AccountSessionAsync(A1));
        Assert.That((await Host.PostAsync("/v2/account/appeals", new { kind = "Suspension", schoolSlug = A, statement = "重复" }, await Host.AccountSessionAsync(A1))).Status, Is.EqualTo(409));
        Assert.That((await Host.PostAsync($"/v2/platform/appeals/{appeal.Str("id")}/decide", new { approve = true, reason = "处分到期" }, _platform)).Status, Is.EqualTo(200));
        var back = await Host.ConfirmAsync(A, (await Host.LoginAsync(A, A1)).Str("ticket")!);
        Assert.That((back.Status, back.Str("memberId")), Is.EqualTo((200, A1)), "the original member is recovered: " + back.Text);
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Action\", \"Reason\" FROM \"audit_events\" WHERE \"Action\" IN ('member.suspend', 'transfer.out', 'appeal.decide') ORDER BY \"CreatedAt\""),
            Is.EqualTo(new[] { "member.suspend | 违规交易", "transfer.out | 已复核处分", "appeal.decide | 处分到期" }));
    }

    [Test]
    public async Task V21_ReturningAdministrator_IsAnOrdinaryMember_AndOldTokensStayDead()
    {
        _platform = await Host.PlatformAsync();
        var admin = await Host.SchoolSessionAsync(A, AAdmin);
        // 唯一管理员：离校、转校都被阻止，直到移交。
        Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "x", confirmed = true }, admin.Access)).Status, Is.EqualTo(409));
        var applied = await TransferAsync(admin.Access, B, await Host.InviteAsync(B, BAdmin));
        Assert.That((await ApproveAsync(applied.Str("id")!, new { reason = "x", reviewedSanction = true })).Status, Is.EqualTo(409));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/admin/members", admin.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.PutAsync($"/v2/s/{A}/admin/members/{AMod}/role", new { role = "SchoolAdmin" }, admin.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "x", confirmed = true }, admin.Access)).Status, Is.EqualTo(409), "a pending transfer must be cancelled first");
        Assert.That((await Host.PostAsync($"/v2/account/transfers/{applied.Str("id")}/cancel", null, admin.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.PostAsync("/v2/account/leave", new { reason = "毕业", confirmed = true }, admin.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/admin/members", admin.Access)).Status, Is.EqualTo(401));

        var back = await Host.ConfirmAsync(A, (await Host.LoginAsync(A, AAdmin)).Str("ticket")!);
        Assert.That((back.Status, back.Str("memberId")), Is.EqualTo((200, AAdmin)), back.Text);
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", back.Tokens.Access)).Str("role"), Is.EqualTo("Member"));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/admin/members", back.Tokens.Access)).Status, Is.EqualTo(403));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/pending", back.Tokens.Access)).Status, Is.EqualTo(403));
        Assert.That((await Host.GetAsync("/Admin/overview", back.Tokens.Access)).Status, Is.EqualTo(403));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/admin/members", admin.Access)).Status, Is.EqualTo(401), "tokens from before leaving never revive");
        Assert.That(await CountAsync($"\"school_members\" WHERE \"AccountId\" = '{AAdmin}'"), Is.EqualTo(1));
    }

    [Test]
    public async Task V21_SuspendedSourceSchool_NeedsPlatformException_AndOppositeTransfersDoNotDeadlock()
    {
        _platform = await Host.PlatformAsync();
        var invites = (ToB: await Host.InviteAsync(B, BAdmin, 5), Unused: "");
        var fromA = (await TransferAsync(await Host.AccountSessionAsync(A1), B, invites.ToB)).Str("id")!;
        var fromB = (await TransferAsync(await Host.AccountSessionAsync(B1), A, null)).Str("id")!;
        // 两校互转同时批准：锁顺序固定，双方都成功。
        var crossed = await RaceAsync(() => ApproveAsync(fromA, new { reason = "x" }), () => ApproveAsync(fromB, new { reason = "x" }));
        Assert.That(crossed.Select(r => r.Status), Is.All.EqualTo(200), string.Join("\n", crossed.Select(r => r.Text)));
        await Host.SchoolSessionAsync(B, A1);
        await Host.SchoolSessionAsync(A, B1);

        var pending = (await TransferAsync(await Host.AccountSessionAsync("acct-pilot-b-2"), A, null)).Str("id")!;
        Assert.That((await Host.PostAsync($"/v2/platform/schools/{BId}/suspend", new { expectedVersion = 1, reason = "x" }, _platform, "s")).Status, Is.EqualTo(200));
        Assert.That((await ApproveAsync(pending, new { reason = "x" })).Status, Is.EqualTo(409));
        Assert.That((await ApproveAsync(pending, new { reason = "停校特批", reviewedSuspendedSchool = true })).Status, Is.EqualTo(200));
        await Host.SchoolSessionAsync(A, "acct-pilot-b-2");
        // 停校期间本校业务与登录关闭，不能作为转入目标。
        Assert.That((await Host.LoginAsync(B, A1)).Status, Is.EqualTo(403));
        Assert.That((await TransferAsync(await Host.AccountSessionAsync(A2), B, invites.ToB)).Status, Is.EqualTo(404));
    }
}
