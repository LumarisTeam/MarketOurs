using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using Microsoft.Extensions.DependencyInjection;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V29：重启、重复、缺校与错校、停校与恢复、单校故障。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V29EventRecoveryTests(Provider provider) : BusinessTestBase(provider)
{
    private async Task AddAsync(SchoolContext school, string type, string target, string? member, string key, object? payload)
    {
        await using var context = Host.Database.Bound(school);
        SchoolEvents.Add(context, type, target, member, key, payload);
        await context.SaveChangesAsync();
    }

    [Test]
    public async Task V29_EventsSurviveRestart_AndAreAppliedOnce()
    {
        var (b1, b2) = (await TokenAsync(B, B1), await TokenAsync(B, B2));
        var post = (await Host.PostAsync($"/v2/s/{B}/Post", new { title = "durable", content = "c" }, b1)).Str("id")!;
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Post/fx-b-post-1/like", null, b2)).Status, Is.EqualTo(200));
        // 另一进程领取后崩溃：租约未到期前不重复处理，到期后由新实例接手。
        var store = Host.Services.GetRequiredService<ISchoolEventStore>();
        var crashed = await store.ClaimAsync(BId, 50, TimeSpan.FromMinutes(5));
        Assert.That(crashed, Has.Count.EqualTo(2));
        await RunEventsAsync();
        Assert.That(await CountAsync($"\"posts\" WHERE \"Id\" = '{post}' AND \"IsReview\""), Is.Zero);
        await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"LeaseUntil\" = \"CreatedAt\" WHERE \"Status\" = 'Processing'");
        await using var restarted = await Host.StartPeerAsync();
        using (var consumer = Consumer(restarted.Services)) await consumer.RunOnceAsync();
        Assert.That(await CountAsync($"\"posts\" WHERE \"Id\" = '{post}' AND \"IsReview\""), Is.EqualTo(1));

        // 旧持有者迟到的结果作废，重放已完成的事件不会再次生效。
        foreach (var item in crashed) await store.FinishAsync(item, SchoolEventStatus.Failed, "late");
        Assert.That(await CountAsync("\"school_events\" WHERE \"Status\" = 'Failed'"), Is.Zero);
        await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"Status\" = 'Pending', \"Version\" = \"Version\" + 1 WHERE \"HandedOffAt\" IS NULL");
        await Task.WhenAll(RunEventsAsync(), RunEventsAsync());
        Assert.That(await CountAsync($"\"notifications\" WHERE \"UserId\" = '{B1Member}' AND \"TargetId\" = '{post}'"), Is.EqualTo(1));
        Assert.That(await Host.Database.QueryAsync("SELECT \"Likes\" FROM \"posts\" WHERE \"Id\" = 'fx-b-post-1'"), Is.EqualTo(new[] { "1" }));
        Assert.That(Host.Delivery.Sent.Count(m => m.To == AccountTestHost.Email(B1)), Is.EqualTo(1), "one e-mail for one notification");
        Assert.That(await CountAsync("\"school_events\" WHERE \"Status\" <> 'Delivered'"), Is.Zero);
    }

    [Test]
    public async Task V29_ForeignMissingAndMalformedEvents_AreQuarantined_WithoutTouchingEitherSchool()
    {
        var before = (await SchoolSnapshotAsync(AId), (await SchoolSnapshotAsync(BId)).Where(r => !r.StartsWith("school_events")).ToList());
        var b = DualSchoolDatabase.B;
        await AddAsync(b, SchoolEvents.PostReview, "fx-a-post-pending", B1Member, "1", null);
        await AddAsync(b, SchoolEvents.CommentReview, "fx-a-c-root", B1Member, "2", null);
        await AddAsync(b, SchoolEvents.TeacherCommentReview, "fx-a-tc-pending", B1Member, "3", null);
        await AddAsync(b, SchoolEvents.Reaction, "fx-a-post-1", B1Member, "4", new { target = 0, state = 0 });
        await AddAsync(b, SchoolEvents.Reaction, "fx-b-post-1", A1, "5", new { target = 0, state = 0 });
        await AddAsync(b, SchoolEvents.Notify, "fx-b-post-1", A1, "6", new NotifyPayload(A1, NotificationType.System, "t", "c", null, null));
        await AddAsync(b, SchoolEvents.Notify, "fx-b-post-1", B1Member, "7", null);
        await AddAsync(b, "unknown", "x", null, "8", null);
        await RunEventsAsync();
        Assert.That(await Host.Database.QueryAsync("SELECT \"DedupKey\" FROM \"school_events\" WHERE \"Status\" = 'Quarantined' ORDER BY \"DedupKey\""), Is.EqualTo(Enumerable.Range(1, 8).Select(i => i.ToString())));
        Assert.That(Ai.Seen, Is.Empty, "foreign content is never sent to review");
        Assert.That(await SchoolSnapshotAsync(AId), Is.EqualTo(before.Item1));
        Assert.That((await SchoolSnapshotAsync(BId)).Where(r => !r.StartsWith("school_events")), Is.EqualTo(before.Item2));

        // 缺少学校或学校不存在的事件无法写入数据库，也无法领取。
        Assert.CatchAsync(() => Host.Database.ExecuteAsync("INSERT INTO \"school_events\" SELECT * FROM (SELECT * FROM \"school_events\" LIMIT 1) x"));
        Assert.CatchAsync(() => Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"SchoolId\" = NULL"));
        Assert.CatchAsync(() => Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"SchoolId\" = 'missing'"));
        Assert.CatchAsync<SchoolContextMissingException>(() => Host.Services.GetRequiredService<ISchoolEventStore>().ClaimAsync("", 1, TimeSpan.FromMinutes(1)));
        Assert.That(await Host.Services.GetRequiredService<ISchoolEventStore>().ClaimAsync("missing", 1, TimeSpan.FromMinutes(1)), Is.Empty);

        // 平台核对后可以重排；仍然异常的再次隔离。
        var platform = await Host.PlatformAsync();
        var requeued = await Host.PostAsync($"/v2/platform/schools/{BId}/events/requeue", new { reason = "synthetic" }, platform, "requeue");
        Assert.That(requeued.Data.GetValue<int>(), Is.EqualTo(8), requeued.Text);
        await RunEventsAsync();
        Assert.That(await CountAsync("\"school_events\" WHERE \"Status\" = 'Quarantined'"), Is.EqualTo(8));
    }

    [Test]
    public async Task V29_Suspension_StopsProcessing_AndResumeReauthorizes()
    {
        var platform = await Host.PlatformAsync();
        var (b1, b2, admin) = (await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(B, BAdmin));
        await Host.PutAsync($"/v2/s/{B}/Notification/device", new { provider = "jpush", token = "b1-phone" }, b1);
        var kept = (await Host.PostAsync($"/v2/s/{B}/Post", new { title = "kept", content = "c" }, b1)).Str("id")!;
        var banned = (await Host.PostAsync($"/v2/s/{B}/Post", new { title = "banned", content = "c" }, b2)).Str("id")!;
        Assert.That((await Host.PutAsync($"/v2/s/{B}/admin/members/{B2Member}/status", new { suspended = true, reason = "synthetic" }, admin)).Status, Is.EqualTo(200));

        // 审核进行中停校：结论不能提交。
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        Ai.Handler = async _ => { entered.TrySetResult(); await release.Task; return ""; };
        var running = RunEventsAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.That((await TransitionAsync(platform, BId, "suspend")).Status, Is.EqualTo(200));
        release.SetResult();
        await running;
        await RunEventsAsync();
        Assert.That(await CountAsync($"\"posts\" WHERE \"Id\" IN ('{kept}', '{banned}') AND \"IsReview\""), Is.Zero);
        Assert.That(await CountAsync($"\"notifications\" WHERE \"SchoolId\" = '{BId}'"), Is.EqualTo(1), "only the fixture row");
        Assert.That((Push.Sent.Count, Host.Delivery.Sent.Count(m => m.To == AccountTestHost.Email(B1))), Is.EqualTo((0, 0)));

        // 恢复后重新授权：有效作者的投稿继续；被冻结者的投稿不通过；旧会话的设备不再投递。
        Ai.Handler = _ => Task.FromResult("");
        Assert.That((await TransitionAsync(platform, BId, "resume")).Status, Is.EqualTo(200));
        await RunEventsAsync();
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Title\" FROM \"posts\" WHERE \"Id\" IN ('{kept}', '{banned}') AND \"IsReview\""), Is.EqualTo(new[] { "kept" }));
        Assert.That(await CountAsync($"\"notifications\" WHERE \"UserId\" = '{B1Member}' AND \"TargetId\" = '{kept}'"), Is.EqualTo(1));
        Assert.That(await CountAsync($"\"notifications\" WHERE \"UserId\" = '{B2Member}'"), Is.Zero);
        Assert.That(Push.Sent, Is.Empty, "devices bound before the suspension must bind again");
    }

    [Test]
    public async Task V29_FailureInOneSchool_NeitherBlocksNorLeaksIntoAnother()
    {
        var (a1, b1) = (await TokenAsync(A, A1), await TokenAsync(B, B1));
        var broken = (await Host.PostAsync($"/v2/s/{B}/Post", new { title = "B-broken", content = "c" }, b1)).Str("id")!;
        var fine = (await Host.PostAsync($"/v2/s/{A}/Post", new { title = "A-fine", content = "c" }, a1)).Str("id")!;
        var hang = new TaskCompletionSource<string>();
        Ai.Handler = text => text.Contains("B-broken") ? hang.Task : Task.FromResult("");
        var running = RunEventsAsync();
        for (var i = 0; i < 100 && await CountAsync($"\"posts\" WHERE \"Id\" = '{fine}' AND \"IsReview\"") == 0; i++) await Task.Delay(50);
        Assert.That(running.IsCompleted, Is.False, "school B is still blocked");
        Assert.That(await CountAsync($"\"posts\" WHERE \"Id\" = '{fine}' AND \"IsReview\""), Is.EqualTo(1), "school A was processed meanwhile");
        hang.SetException(new TimeoutException("synthetic"));
        await running;
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Status\", \"Attempts\", \"Error\" FROM \"school_events\" WHERE \"TargetId\" = '{broken}'"), Is.EqualTo(new[] { "Pending | 1 | TimeoutException" }));

        for (var attempt = 0; attempt < 7; attempt++)
        {
            await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"NextAttemptAt\" = NULL WHERE \"Status\" = 'Pending'");
            await RunEventsAsync();
        }

        Assert.That(await Host.Database.QueryAsync($"SELECT \"Status\" FROM \"school_events\" WHERE \"TargetId\" = '{broken}'"), Is.EqualTo(new[] { "Failed" }));
        Assert.That(await CountAsync($"\"school_events\" WHERE \"SchoolId\" = '{AId}' AND \"Status\" <> 'Delivered'"), Is.Zero);

        // 平台单独暂停乙校消费：业务照常，事件保留；恢复并重排后完成。
        Ai.Handler = _ => Task.FromResult("");
        var platform = await Host.PlatformAsync();
        Assert.That((await TransitionAsync(platform, BId, "delivery/pause")).Data["deliveryPaused"]!.GetValue<bool>(), Is.True);
        await Host.PostAsync($"/v2/platform/schools/{BId}/events/requeue", new { reason = "fixed" }, platform, "r1");
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Post", new { title = "while paused", content = "c" }, b1)).Status, Is.EqualTo(200));
        await RunEventsAsync();
        Assert.That(await CountAsync($"\"school_events\" WHERE \"SchoolId\" = '{BId}' AND \"Status\" = 'Pending'"), Is.EqualTo(2));
        Assert.That((await TransitionAsync(platform, BId, "delivery/resume")).Status, Is.EqualTo(200));
        await RunEventsAsync();
        Assert.That(await CountAsync($"\"posts\" WHERE \"Title\" IN ('B-broken', 'while paused') AND \"IsReview\""), Is.EqualTo(2));
    }

    /// <summary>外发交接后结果不明不重发；明确失败才重试。</summary>
    [Test]
    public async Task V29_UnknownHandoffOutcome_IsNeverResent()
    {
        await Host.PutAsync($"/v2/s/{B}/Notification/device", new { provider = "jpush", token = "phone" }, await TokenAsync(B, B1));
        await AddAsync(DualSchoolDatabase.B, SchoolEvents.Notify, "fx-b-post-1", B1Member, "n", new NotifyPayload(B1Member, NotificationType.System, "t", "c", null, null));
        await RunEventsAsync();
        Assert.That(Push.Sent, Has.Count.EqualTo(1));
        await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"Status\" = 'Processing', \"LeaseUntil\" = \"CreatedAt\", \"Version\" = \"Version\" + 1 WHERE \"Type\" = 'delivery.push'");
        await RunEventsAsync();
        Assert.That(Push.Sent, Has.Count.EqualTo(1));
        Assert.That(await Host.Database.QueryAsync("SELECT \"Status\", \"Error\" FROM \"school_events\" WHERE \"Type\" = 'delivery.push'"), Is.EqualTo(new[] { "Failed | handoff-outcome-unknown" }));
        await Host.PostAsync($"/v2/platform/schools/{BId}/events/requeue", new { reason = "x" }, await Host.PlatformAsync(), "r");
        await RunEventsAsync();
        Assert.That(Push.Sent, Has.Count.EqualTo(1), "requeueing excludes unknown outcomes");
    }
}
