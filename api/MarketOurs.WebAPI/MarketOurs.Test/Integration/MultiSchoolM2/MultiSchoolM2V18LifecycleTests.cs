using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.Integration.MultiSchoolM1;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V18：状态机、上线前提、停校与写入并发、恢复与归档。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V18LifecycleTests(Provider provider) : AccountTestBase(provider)
{
    private string _platform = null!;
    private int _key;

    private async Task<Reply> TransitionAsync(string school, string action, string reason = "synthetic", int? version = null)
    {
        version ??= (await Host.GetAsync("/v2/platform/schools/" + school, _platform)).Data["version"]!.GetValue<int>();
        return await Host.PostAsync($"/v2/platform/schools/{school}/{action}", new { expectedVersion = version, reason }, _platform, $"{action}-{_key++}");
    }

    [Test]
    public async Task V18_StateMachine_EnforcesPrerequisitesAndLegalTransitions()
    {
        _platform = await Host.PlatformAsync();
        var id = (await Host.PostAsync("/v2/platform/schools", new { name = "第三校", slug = "campus-c", template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Open" }, _platform, "create")).Str("id")!;
        foreach (var action in new[] { "activate", "suspend", "resume", "archive" })
            Assert.That((await TransitionAsync(id, action)).Status, Is.EqualTo(409), "Draft -> " + action);
        Assert.That((await TransitionAsync(id, "pilot")).Status, Is.EqualTo(409), "not initialized");
        Assert.That((await Host.PostAsync($"/v2/platform/schools/{id}/initialize", new { template = "campus-v1", expectedVersion = 1 }, _platform, "init")).Str("status"), Is.EqualTo("Ready"));
        Assert.That((await TransitionAsync(id, "pilot")).Text, Does.Contain("school-admin"));

        const string admin = "principal@synthetic.invalid";
        await Host.PostAsync($"/v2/platform/schools/{id}/admin-invitations", new { email = admin, expiresAt = DateTime.UtcNow.AddDays(1) }, _platform, "invite");
        var inviteCode = Host.Delivery.LastInvite(admin);
        var flow = await Host.PostAsync("/v2/s/campus-c/admin-invitations/send-code", new { inviteCode, email = admin });
        Assert.That((await Host.PostAsync("/v2/s/campus-c/admin-invitations/accept", new { flowId = flow.Str("flowId"), inviteCode, email = admin, code = Host.Delivery.LastCode(admin), password = AccountTestHost.Password })).Status, Is.EqualTo(200));

        // 私有存储未就绪时拒绝；真实部署的实现始终报告 T13 未完成，因此生产环境不能推进。
        Host.Storage.PrivateReady = false;
        var blocked = await TransitionAsync(id, "pilot");
        Assert.That((blocked.Status, blocked.Text), Is.EqualTo((409, blocked.Text)));
        Assert.That(blocked.Text, Does.Contain("private-storage"));
        var production = await new PrivateStorageProvisioner(new MarketOurs.DataAPI.Services.Storage.UnavailablePrivateObjectStore(), NullLogger<PrivateStorageProvisioner>.Instance).VerifyPrivateAccessAsync(id, default);
        Assert.That((production.Ready, production.Detail), Is.EqualTo((false, MarketOurs.DataAPI.Services.Storage.UnavailablePrivateObjectStore.Reason)));
        Assert.That((await Host.GetAsync("/v2/platform/schools/" + id, _platform)).Str("status"), Is.EqualTo("Draft"));

        Host.Storage.PrivateReady = true; // 合成状态桩，仅验证状态机
        var version = (await Host.GetAsync("/v2/platform/schools/" + id, _platform)).Data["version"]!.GetValue<int>();
        Assert.That((await TransitionAsync(id, "pilot", version: version - 1)).Status, Is.EqualTo(409), "stale version");
        Assert.That((await TransitionAsync(id, "pilot")).Str("status"), Is.EqualTo("Pilot"));

        // 内测仅凭邀请，即使准入策略是 Open；不出现在公共目录。
        Assert.That((await Host.ConfirmAsync("campus-c", await Host.RegisterTicketAsync("campus-c", "walk-in@synthetic.invalid"))).Status, Is.EqualTo(403));
        Assert.That((await Host.GetAsync("/v2/schools")).Text, Does.Not.Contain("campus-c"));
        foreach (var action in new[] { "pilot", "resume", "archive" })
            Assert.That((await TransitionAsync(id, action)).Status, Is.EqualTo(409), "Pilot -> " + action);

        // 正式启用不自动公开内容。
        var active = await TransitionAsync(id, "activate", "acceptance-001");
        Assert.That((active.Str("status"), active.Str("readPolicy"), active.Str("joinPolicy")), Is.EqualTo(("Active", "MembersOnly", "Open")), active.Text);
        Assert.That((await Host.GetAsync("/v2/schools")).Text, Does.Contain("campus-c"));
        Assert.That((await Host.GetAsync("/v2/s/campus-c/Post")).Status, Is.EqualTo(401));
        Assert.That((await TransitionAsync(id, "archive")).Status, Is.EqualTo(409), "Active -> archive");

        var login = await Host.PostAsync("/v2/s/campus-c/Auth/login", new { account = admin, password = AccountTestHost.Password });
        Assert.That(login.Str("status"), Is.EqualTo("Authenticated"), login.Text);
        Assert.That((await TransitionAsync(id, "suspend")).Str("status"), Is.EqualTo("Suspended"));
        Assert.That((await Host.GetAsync("/v2/s/campus-c/Auth/me", login.Tokens.Access)).Status, Is.EqualTo(403));
        // 停校期间平台账号入口仍可用于恢复与申诉。
        Assert.That((await Host.PostAsync("/v2/account/login", new { account = admin, password = AccountTestHost.Password })).Status, Is.EqualTo(200));
        Assert.That((await TransitionAsync(id, "resume")).Str("status"), Is.EqualTo("Active"));
        Assert.That((await Host.GetAsync("/v2/s/campus-c/Auth/me", login.Tokens.Access)).Status, Is.EqualTo(401), "resuming never revives old sessions");
        Assert.That((await Host.PostAsync("/v2/s/campus-c/Auth/refresh", new { refreshToken = login.Tokens.Refresh })).Status, Is.EqualTo(401));

        Assert.That((await TransitionAsync(id, "suspend")).Status, Is.EqualTo(200));
        Assert.That((await TransitionAsync(id, "archive")).Str("status"), Is.EqualTo("Archived"));
        foreach (var action in new[] { "pilot", "activate", "suspend", "resume", "archive" })
            Assert.That((await TransitionAsync(id, action)).Status, Is.EqualTo(409), "Archived -> " + action);
        Assert.That((await Host.GetAsync("/v2/s/campus-c/Post")).Status, Is.EqualTo(404));
        Assert.That((await Host.PostAsync("/v2/platform/schools", new { name = "重用", slug = "campus-c", template = "campus-v1", readPolicy = "MembersOnly", joinPolicy = "Invite" }, _platform, "reuse")).Status, Is.EqualTo(409), "archived slugs are never reused");
        Assert.That(await Host.Database.QueryAsync($"SELECT \"BeforeState\", \"AfterState\" FROM \"audit_events\" WHERE \"SchoolId\" = '{id}' AND \"Action\" IN ('school.pilot', 'school.active', 'school.suspended', 'school.resume', 'school.archived') ORDER BY \"CreatedAt\""),
            Is.EqualTo(new[] { "Draft | Pilot", "Pilot | Active", "Active | Suspended", "Suspended | Active", "Active | Suspended", "Suspended | Archived" }));
    }

    [Test]
    public async Task V18_SuspensionRacingWrites_AllowsNothingAfterItCommits()
    {
        _platform = await Host.PlatformAsync();
        for (var round = 0; round < 3; round++)
        {
            var sessions = new[] { await Host.SchoolSessionAsync(B, B1), await Host.SchoolSessionAsync(B, "acct-pilot-b-2"), await Host.SchoolSessionAsync(B, "acct-pilot-b-mod") };
            using var stop = new CancellationTokenSource();
            var accepted = 0;
            var writers = sessions.Select(session => Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var reply = await Host.PostAsync($"/v2/s/{B}/Post", new { title = "race", content = "x" }, session.Access);
                    if (reply.Status == 200) Interlocked.Increment(ref accepted);
                    else Assert.That(reply.Status, Is.AnyOf(401, 403), reply.Text);
                }
            })).ToArray();
            while (Volatile.Read(ref accepted) < 5) await Task.Delay(5);
            Assert.That((await TransitionAsync(BId, "suspend")).Status, Is.EqualTo(200));
            // 停校响应返回时事务已提交：此刻的行数就是最终行数。
            var committed = await CountAsync("\"posts\" WHERE \"Title\" = 'race'");
            var events = await CountAsync("\"school_events\"");
            await Task.Delay(400);
            await stop.CancelAsync();
            await Task.WhenAll(writers);
            Assert.That(await CountAsync("\"posts\" WHERE \"Title\" = 'race'"), Is.EqualTo(committed));
            Assert.That(await CountAsync("\"school_events\""), Is.EqualTo(events));
            Assert.That((await TransitionAsync(BId, "resume")).Str("status"), Is.EqualTo("Pilot"));
            foreach (var session in sessions)
                Assert.That((await Host.PostAsync($"/v2/s/{B}/Post", new { title = "revived", content = "x" }, session.Access)).Status, Is.EqualTo(401));
        }

        Assert.That(await CountAsync("\"posts\" WHERE \"Title\" = 'revived'"), Is.Zero);
    }

    /// <summary>请求已通过认证并进入处理后才停校：提交前的守卫仍然拒绝；反之先持锁的写入先提交。</summary>
    [Test]
    public async Task V18_InFlightRequest_IsRejectedAtCommit_AndBackgroundDeliveryStops()
    {
        _platform = await Host.PlatformAsync();
        SchoolActor actor;
        await using (var scope = Host.Services.CreateAsyncScope())
        {
            var state = (await scope.ServiceProvider.GetRequiredService<ISessionStateStore>().LoadSchoolAsync(B1, BId))!;
            actor = new SchoolActor(B1, state.AccountVersion, B1Member, state.AccessVersion, state.SchoolEpoch);
        }

        await using (var inFlight = Host.Database.Bound(DualSchoolDatabase.B, actor))
        {
            inFlight.Posts.Add(new PostModel { Id = "in-flight", Title = "in-flight", Content = "x", UserId = B1Member });
            Assert.That((await TransitionAsync(BId, "suspend")).Status, Is.EqualTo(200));
            var refused = Assert.ThrowsAsync<SchoolOperationException>(() => inFlight.SaveChangesAsync());
            Assert.That(refused!.Failure, Is.EqualTo(SchoolFailure.SchoolUnavailable));
        }

        // 积压的审核与通知在停校期间不产生写入或外发。
        var notifications = Host.Services.GetRequiredService<NotificationMessageQueue>();
        while (notifications.TryDequeue(out _)) { }
        var review = new Mock<IReviewService>();
        review.Setup(r => r.Review(It.IsAny<string>())).ReturnsAsync("");
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.Setup(f => f.CreateScope()).Returns(() => new OverrideScope(Host.Services.CreateScope(), review.Object));
        using var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        var queue = new ReviewMessageQueue();
        using var reviewer = new ReviewBackgroundService(queue, scopes.Object, notifications, cache, new Mock<IDistributedCache>().Object, NullLogger<ReviewBackgroundService>.Instance);
        using var notifier = new NotificationSyncBackgroundService(notifications, Host.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<NotificationSyncBackgroundService>.Instance);
        await queue.EnqueueAsync(new ReviewMessage("fx-b-post-pending", ReviewType.Post, BId));
        notifications.Enqueue(new NotificationMessage { SchoolId = BId, UserId = B1Member, Title = "t", Content = "c", Type = NotificationType.System });
        var mails = Host.Delivery.Sent.Count;
        await reviewer.StartAsync(default);
        await notifier.StartAsync(default);
        await Task.Delay(1500);
        await reviewer.StopAsync(default);
        await notifier.StopAsync(default);
        review.Verify(r => r.Review(It.IsAny<string>()), Times.Once, "the message was really consumed");
        Assert.That(await CountAsync("\"posts\" WHERE \"Id\" = 'fx-b-post-pending' AND \"IsReview\""), Is.Zero);
        Assert.That(await CountAsync($"\"notifications\" WHERE \"SchoolId\" = '{BId}'"), Is.EqualTo(1));
        Assert.That((notifications.Count, Host.Delivery.Sent.Count), Is.EqualTo((0, mails)));
        Assert.That(await CountAsync("\"posts\" WHERE \"Id\" = 'in-flight'"), Is.Zero);

        // 已持有共享锁的写入先提交，停校等待其完成。
        Assert.That((await TransitionAsync(BId, "resume")).Status, Is.EqualTo(200));
        await using var holder = Host.Database.Bound(DualSchoolDatabase.B);
        await using var write = await holder.BeginGuardedWriteAsync();
        holder.Posts.Add(new PostModel { Id = "first", Title = "first", Content = "x", UserId = B1Member });
        await holder.SaveChangesAsync();
        var suspend = TransitionAsync(BId, "suspend", version: 3);
        Assert.That(await Task.WhenAny(suspend, Task.Delay(300)), Is.Not.SameAs(suspend), "suspension waits for the writer that locked first");
        await write!.CommitAsync();
        Assert.That((await suspend).Status, Is.EqualTo(200));
        Assert.That(await CountAsync("\"posts\" WHERE \"Id\" = 'first'"), Is.EqualTo(1));
    }

    private sealed class OverrideScope(IServiceScope inner, IReviewService review) : IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;
        public object? GetService(Type type) => type == typeof(IReviewService) ? review : inner.ServiceProvider.GetService(type);
        public void Dispose() => inner.Dispose();
    }
}
