using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V20：转校申请的取消、拒绝、过期、批准与并发，以及历史内容和设备。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V20TransferTests(Provider provider) : AccountTestBase(provider)
{
    private string _platform = null!;

    private Task<Reply> ApplyAsync(string token, string? invite) =>
        Host.PostAsync("/v2/account/transfers", new { targetSlug = B, inviteCode = invite, reason = "读研", confirmed = true }, token);

    private Task<Reply> DecideAsync(string id, string action, object? extra = null) => Host.PostAsync($"/v2/platform/transfers/{id}/{action}", extra ?? new { reason = "synthetic" }, _platform);

    [Test]
    public async Task V20_UntilApproval_TheOriginalIdentityIsUntouched()
    {
        _platform = await Host.PlatformAsync();
        var session = await Host.SchoolSessionAsync(A, A1);
        var before = await IdentitySnapshotAsync();
        Assert.That((await ApplyAsync(session.Access, null)).Status, Is.EqualTo(403), "the target requires an invitation");
        var invite = await Host.InviteAsync(B, BAdmin, 3);
        before = await IdentitySnapshotAsync();

        var cancelled = await ApplyAsync(session.Access, invite);
        Assert.That(cancelled.Str("status"), Is.EqualTo("Pending"), cancelled.Text);
        Assert.That((await ApplyAsync(session.Access, invite)).Status, Is.EqualTo(409), "one pending request per account");
        Assert.That((await Host.PostAsync($"/v2/account/transfers/{cancelled.Str("id")}/cancel", null, (await Host.SchoolSessionAsync(A, A2)).Access)).Status, Is.EqualTo(404), "only the applicant can cancel");
        Assert.That((await DecideAsync(cancelled.Str("id")!, "approve", new { reason = "" })).Status, Is.EqualTo(400));
        Assert.That((await Host.PostAsync($"/v2/platform/transfers/{cancelled.Str("id")}/approve", new { reason = "x" }, (await Host.SchoolSessionAsync(B, BAdmin)).Access)).Status, Is.EqualTo(403));
        Assert.That((await Host.PostAsync($"/v2/account/transfers/{cancelled.Str("id")}/cancel", null, session.Access)).Str("status"), Is.EqualTo("Cancelled"));
        Assert.That((await DecideAsync(cancelled.Str("id")!, "approve")).Status, Is.EqualTo(409));

        var rejected = await ApplyAsync(session.Access, invite);
        Assert.That((await DecideAsync(rejected.Str("id")!, "reject")).Str("status"), Is.EqualTo("Rejected"));

        var expired = await ApplyAsync(session.Access, invite);
        await Host.Database.ExecuteAsync("UPDATE \"school_invites\" SET \"ExpiresAt\" = \"CreatedAt\"");
        Assert.That((await DecideAsync(expired.Str("id")!, "approve")).Status, Is.EqualTo(409));
        Assert.That(await Host.Database.QueryAsync("SELECT \"Status\" FROM \"transfer_requests\" ORDER BY \"CreatedAt\""), Is.EqualTo(new[] { "Cancelled", "Rejected", "Expired" }));

        Assert.That(await IdentitySnapshotAsync(), Is.EqualTo(before), "no invitation, member, account or session version changed");
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", session.Access)).Status, Is.EqualTo(200));
        // 过期申请不阻塞重新申请。
        Assert.That((await ApplyAsync(session.Access, await Host.InviteAsync(B, BAdmin))).Str("status"), Is.EqualTo("Pending"));
    }

    [Test]
    public async Task V20_CancelRacingApproval_CommitsExactlyOneTransition()
    {
        _platform = await Host.PlatformAsync();
        var outcomes = new HashSet<string>();
        for (var round = 0; round < 6; round++)
        {
            var contact = $"mover-{round}@synthetic.invalid";
            var joined = await Host.ConfirmAsync(A, await Host.RegisterTicketAsync(A, contact));
            var invite = await Host.InviteAsync(B, BAdmin);
            var id = (await ApplyAsync(joined.Tokens.Access, invite)).Str("id")!;
            var results = await RaceAsync(() => DecideAsync(id, "approve"), () => Host.PostAsync($"/v2/account/transfers/{id}/cancel", null, joined.Tokens.Access), () => DecideAsync(id, "approve"));
            Assert.That(results.Count(r => r.Status == 200), Is.EqualTo(1), string.Join("\n", results.Select(r => r.Text)));
            var status = (await Host.Database.QueryAsync($"SELECT \"Status\" FROM \"transfer_requests\" WHERE \"Id\" = '{id}'")).Single();
            outcomes.Add(status);
            var approved = status == "Approved";
            Assert.That(await Host.Database.QueryAsync($"SELECT m.\"SchoolId\" FROM \"school_members\" m JOIN \"users\" u ON u.\"id\" = m.\"AccountId\" WHERE u.\"Email\" = '{contact}' AND m.\"Status\" = 'Active'"),
                Is.EqualTo(new[] { approved ? BId : XauatSchool.Id }));
            Assert.That(await CountAsync($"\"school_invites\" WHERE \"UsedCount\" = 1"), Is.EqualTo(await CountAsync("\"transfer_requests\" WHERE \"Status\" = 'Approved'")));
            Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", joined.Tokens.Access)).Status, Is.EqualTo(approved ? 401 : 200));
        }

        TestContext.Out.WriteLine("observed outcomes: " + string.Join(", ", outcomes));
    }

    [Test]
    public async Task V20_ApprovedTransfer_CreatesAnIndependentMember_AndKeepsHistoryInTheOldSchool()
    {
        _platform = await Host.PlatformAsync();
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"PushToken\" = 'synthetic-device', \"PushProvider\" = 'jpush' WHERE \"id\" = '{A1}'");
        var admin = await Host.SchoolSessionAsync(A, AAdmin);
        Assert.That((await Host.PutAsync($"/v2/s/{A}/admin/members/{A1}/role", new { role = "Moderator" }, admin.Access)).Status, Is.EqualTo(200));
        var old = await Host.SchoolSessionAsync(A, A1);
        var parallel = await Host.SchoolSessionAsync(A, A1, "Mobile");
        var history = await HistoryAsync();
        var applied = await ApplyAsync(old.Access, await Host.InviteAsync(B, BAdmin));
        var approved = await DecideAsync(applied.Str("id")!, "approve");
        Assert.That(approved.Status, Is.EqualTo(200), approved.Text);
        var member = approved.Str("targetMemberId")!;

        // 旧令牌、刷新令牌、其他设备与推送绑定全部失效；同一凭据登录得到新身份。
        foreach (var session in new[] { old, parallel })
            Assert.That((await Host.GetAsync($"/v2/s/{A}/Auth/me", session.Access)).Status, Is.EqualTo(401));
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/refresh", new { refreshToken = parallel.Refresh, deviceType = "Mobile" })).Status, Is.EqualTo(401));
        Assert.That(await CountAsync($"\"users\" WHERE \"id\" = '{A1}' AND \"PushToken\" IS NULL AND \"PushProvider\" IS NULL"), Is.EqualTo(1));
        Assert.That((await Host.LoginAsync(A, A1)).Str("status"), Is.EqualTo("BoundElsewhere"));
        var current = await Host.SchoolSessionAsync(B, A1);
        var me = await Host.GetAsync($"/v2/s/{B}/Auth/me", current.Access);
        Assert.That((me.Str("memberId"), me.Str("role")), Is.EqualTo((member, "Member")), "the old moderator role does not follow");
        Assert.That(member, Is.Not.EqualTo(A1));

        // 原校内容、评论、关注、举报与处分归属不变；新校看不到，新身份也不能改动。
        Assert.That(await HistoryAsync(), Is.EqualTo(history));
        var post = await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-1");
        Assert.That(post.Data["author"]!["id"]!.GetValue<string>(), Is.EqualTo(A1));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/fx-a-post-1", current.Access)).Status, Is.EqualTo(404));
        Assert.That((await Host.SendAsync(HttpMethod.Delete, $"/v2/s/{A}/Post/fx-a-post-1", current.Access)).Status, Is.EqualTo(403));
        Assert.That(await CountAsync($"\"user_follows\" WHERE \"FollowersId\" = '{member}' OR \"FollowingId\" = '{member}'"), Is.Zero);
        // 原校管理员仍可处理旧帖，但不能操作乙校身份。
        Assert.That((await Host.PutAsync($"/v2/s/{A}/Post/fx-a-post-1/review", new { approved = false, reason = "history" }, admin.Access)).Status, Is.EqualTo(200));
        Assert.That((await Host.PutAsync($"/v2/s/{A}/admin/members/{member}/status", new { suspended = true, reason = "x" }, admin.Access)).Status, Is.EqualTo(404));

        // 历史内容通过平台申诉撤下，只能针对本人原成员名下的对象。
        Assert.That((await Host.PutAsync($"/v2/s/{A}/Post/fx-a-post-1/review", new { approved = true }, admin.Access)).Status, Is.EqualTo(200));
        object Appeal(string id) => new { kind = "HistoricalContent", schoolSlug = A, targetType = "Post", targetId = id, statement = "请撤下" };
        Assert.That((await Host.PostAsync("/v2/account/appeals", Appeal("fx-a-post-2"), current.Access)).Status, Is.EqualTo(404));
        var appeal = await Host.PostAsync("/v2/account/appeals", Appeal("fx-a-post-1"), current.Access);
        Assert.That(appeal.Status, Is.EqualTo(200), appeal.Text);
        Assert.That((await Host.PostAsync($"/v2/platform/appeals/{appeal.Str("id")}/decide", new { approve = true, reason = "本人内容" }, _platform)).Str("status"), Is.EqualTo("Approved"));
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-1")).Status, Is.EqualTo(404));
        Assert.That(await CountAsync("\"posts\" WHERE \"Id\" = 'fx-a-post-1' AND \"SchoolId\" <> '" + BId + "'"), Is.EqualTo(1));
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Action\", \"SchoolId\", \"BeforeState\" FROM \"audit_events\" WHERE \"OperationId\" = '{applied.Str("id")}' AND \"Action\" IN ('transfer.in', 'transfer.out') ORDER BY \"Action\""),
            Is.EqualTo(new[] { $"transfer.in | {BId} | <null>", $"transfer.out | {XauatSchool.Id} | Active:Moderator" }));
    }

    private async Task<List<string>> HistoryAsync()
    {
        var rows = new List<string>();
        foreach (var table in new[] { "posts", "comments", "reports", "user_follows", "user_blocks", "teacher_comments", "notifications" })
            rows.AddRange((await Host.Database.QueryAsync($"SELECT * FROM \"{table}\"")).Select(r => table + ": " + r).Order(StringComparer.Ordinal));
        return rows;
    }
}
