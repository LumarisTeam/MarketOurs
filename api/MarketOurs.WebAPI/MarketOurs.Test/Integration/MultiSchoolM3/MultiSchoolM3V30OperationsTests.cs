using System.Text;
using System.Text.Json.Nodes;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using MarketOurs.WebAPI.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Prometheus;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V30：按校配额、指标、告警、审计与日志脱敏。延迟仅作记录，没有约定的服务目标数值。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V30OperationsTests(Provider provider) : BusinessTestBase(provider)
{
    /// <summary>每波 40 个并发请求，避免超过本机监听队列而被操作系统重置连接。</summary>
    private static async Task<List<Reply>> FloodAsync(int count, Func<Task<Reply>> send)
    {
        var replies = new List<Reply>();
        foreach (var wave in Enumerable.Range(0, count).Chunk(40)) replies.AddRange(await Task.WhenAll(wave.Select(_ => send())));
        return replies;
    }

    private static async Task<string> MetricsAsync()
    {
        using var stream = new MemoryStream();
        await Metrics.DefaultRegistry.CollectAndExportAsTextAsync(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    [Test]
    public async Task V30_OneSchoolExhaustingItsQuota_LeavesTheOtherWorking_AndRaisesAnAlert()
    {
        var platform = await Host.PlatformAsync();
        var (a1, b1) = (await TokenAsync(A, A1), await TokenAsync(B, B1));
        await ConfigureAsync(platform, BId, new JsonObject { ["requestLimitPerMinute"] = 30, ["uploadLimitPerDay"] = 2 });
        // 避免跨越整分钟边界。
        if (DateTime.UtcNow.Second > 45) await Task.Delay(TimeSpan.FromSeconds(61 - DateTime.UtcNow.Second));
        Assert.That((await UploadAsync(B, b1, count: 2)).Status, Is.EqualTo(200));
        Assert.That((await UploadAsync(B, b1)).Status, Is.EqualTo(429), "daily upload quota");
        Assert.That((await UploadAsync(A, a1, count: 3)).Status, Is.EqualTo(200));

        var flood = FloodAsync(120, () => Host.GetAsync($"/v2/s/{B}/Post", b1));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var other = new List<(int Status, double Ms)>();
        for (var i = 0; i < 30; i++)
        {
            var start = watch.Elapsed;
            other.Add(((await Host.GetAsync($"/v2/s/{A}/Post", a1)).Status, (watch.Elapsed - start).TotalMilliseconds));
        }

        var limited = (await flood).Count(r => r.Status == 429);
        Assert.That(limited, Is.GreaterThanOrEqualTo(90), "school B is limited");
        Assert.That(other.Select(o => o.Status), Is.All.EqualTo(200), "school A is not");
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Post", new { title = "t", content = "c" }, a1)).Status, Is.EqualTo(200));
        TestContext.Out.WriteLine($"{Provider}: school A p95 {other.Select(o => o.Ms).Order().ElementAt(28):F1} ms while B was limited");
        var alerts = (await Host.GetAsync($"/v2/platform/schools/{BId}/status-report", platform)).Data["alerts"]!.AsArray().Select(a => a!["kind"]!.GetValue<string>());
        Assert.That(alerts, Is.EqualTo(new[] { "quota-exhausted" }));
        Assert.That((await Host.GetAsync($"/v2/platform/schools/{AId}/status-report", platform)).Data["alerts"]!.AsArray(), Is.Empty);
        var metrics = await MetricsAsync();
        Assert.That(metrics, Does.Contain($"marketours_school_requests_total{{school=\"{BId}\",action=\"SchoolPost.List\",outcome=\"limited\"}}"));
        Assert.That(metrics, Does.Contain($"marketours_school_alerts{{school=\"{BId}\",alert=\"quota-exhausted\"}} 1"));
    }

    [Test]
    public async Task V30_Metrics_Backlog_Failures_AndAuditTrail_AreAttributableToTheSchool()
    {
        var platform = await Host.PlatformAsync();
        var (b1, admin, foreign) = (await TokenAsync(B, B1), await TokenAsync(B, BAdmin), await TokenAsync(A, AAdmin));
        await Host.PutAsync($"/v2/s/{B}/Notification/device", new { provider = "jpush", token = "broken" }, b1);
        Push.Fault = _ => new PushSendException("synthetic", false);
        await Host.PostAsync($"/v2/s/{B}/Post", new { title = "t", content = "c" }, b1);
        for (var i = 0; i < 9; i++)
        {
            await RunEventsAsync();
            await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"NextAttemptAt\" = NULL WHERE \"Status\" = 'Pending'");
        }

        // 异常拒绝激增。
        await FloodAsync(210, () => Host.GetAsync($"/v2/s/{B}/Report", foreign));
        // 积压。
        await using (var context = Host.Database.Bound(DualSchoolDatabase.B))
        {
            context.SchoolEvents.Add(new SchoolEventModel { Type = SchoolEvents.Notify, TargetId = "x", DedupKey = "old", CreatedAt = DateTime.UtcNow.AddMinutes(-30), NextAttemptAt = DateTime.UtcNow.AddHours(1) });
            await context.SaveChangesAsync();
        }

        var invite = await Host.InviteAsync(B, BAdmin);
        Assert.That((await Host.ConfirmAsync(B, await Host.RegisterTicketAsync(B, "metric@synthetic.invalid"), invite)).Status, Is.EqualTo(200));
        var report = await Host.GetAsync($"/v2/platform/schools/{BId}/status-report", platform);
        Assert.That(report.Data["alerts"]!.AsArray().Select(a => a!["kind"]!.GetValue<string>()), Is.EqualTo(new[] { "events-failed", "events-backlog", "denied-spike" }), report.Text);
        Assert.That(report.Data["operations"]!["failedByType"]!["delivery.push"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(report.Data["operations"]!["membersJoinedLastDay"]!.GetValue<int>(), Is.GreaterThanOrEqualTo(1));
        Assert.That(report.Data["operations"]!["pendingReviews"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That((await Host.GetAsync($"/v2/platform/schools/{AId}/status-report", platform)).Data["alerts"]!.AsArray(), Is.Empty);
        var metrics = await MetricsAsync();
        foreach (var line in new[]
                 {
                     $"marketours_school_requests_total{{school=\"{BId}\",action=\"SchoolMemberships.Confirm\",outcome=\"ok\"}}", $"marketours_school_requests_total{{school=\"{BId}\",action=\"SchoolPost.Create\",outcome=\"ok\"}}",
                     $"marketours_school_requests_total{{school=\"{BId}\",action=\"SchoolReport.List\",outcome=\"denied\"}}", $"marketours_school_events_total{{school=\"{BId}\",type=\"post.review_requested\",result=\"delivered\"}}",
                     $"marketours_school_events_total{{school=\"{BId}\",type=\"delivery.push\",result=\"failed\"}}", $"marketours_school_events_oldest_pending_seconds{{school=\"{BId}\"}}"
                 })
            Assert.That(metrics, Does.Contain(line));
        Assert.That(metrics.Split('\n').Where(l => l.StartsWith("marketours_school")), Has.None.Contains("synthetic.invalid").And.None.Contains(B1Member));

        // 授权、停用与转校逐项可追溯到操作者与学校。
        Assert.That((await Host.PutAsync($"/v2/s/{B}/admin/members/{B2Member}/role", new { role = "Moderator" }, admin)).Status, Is.EqualTo(200));
        var transfer = await Host.PostAsync("/v2/account/transfers", new { targetSlug = A, reason = "x", confirmed = true }, await Host.AccountSessionAsync(B1));
        Assert.That((await Host.PostAsync($"/v2/platform/transfers/{transfer.Str("id")}/approve", new { reason = "synthetic" }, platform)).Status, Is.EqualTo(200));
        await TransitionAsync(platform, BId, "suspend", "drill");
        var audit = (await Host.GetAsync($"/v2/platform/schools/{BId}/audit?pageSize=200", platform)).Json!["data"]!.AsArray();
        var actions = audit.ToLookup(a => a!["action"]!.GetValue<string>(), a => a!);
        foreach (var (action, actor) in new[] { ("member.role", BAdmin), ("invite.create", BAdmin), ("transfer.out", "acct-platform-only-admin"), ("school.suspended", "acct-platform-only-admin") })
            Assert.That(actions[action].Select(a => a["actorAccountId"]!.GetValue<string>()), Does.Contain(actor), action);
        Assert.That(audit.Where(a => a!["requestId"] == null).Select(a => a!["action"]!.GetValue<string>()), Is.SubsetOf(new[] { "post.review", "post.delete" }));
        Assert.That(audit.ToJsonString(), Does.Not.Contain(invite).And.Not.Contain("synthetic.invalid"));
    }

    [Test]
    public async Task V30_Logs_ContainNoCredentials()
    {
        var secrets = new List<string> { AccountTestHost.Password, "device-token-secret" };
        var invite = await Host.InviteAsync(B, BAdmin);
        var ticket = await Host.RegisterTicketAsync(B, "logs@synthetic.invalid");
        var code = Host.Delivery.LastCode("logs@synthetic.invalid");
        var joined = await Host.ConfirmAsync(B, ticket, invite);
        secrets.AddRange([invite, ticket, joined.Tokens.Access, joined.Tokens.Refresh]);
        var token = joined.Tokens.Access;
        var upload = (await Host.PostAsync($"/v2/s/{B}/File/upload/ticket", null, token)).Str("ticket")!;
        secrets.Add(upload);
        await UploadAsync(B, token, upload);
        await UploadAsync(B, token, upload); // 被拒绝的重放
        await Host.PutAsync($"/v2/s/{B}/Notification/device", new { provider = "jpush", token = "device-token-secret" }, token);
        await Host.PostAsync($"/v2/s/{B}/Post", new { title = "t", content = "c" }, token);
        await RunEventsAsync();
        await Host.PostAsync($"/v2/s/{B}/Auth/login", new { account = "logs@synthetic.invalid", password = "wrong-password-1" });
        secrets.Add("wrong-password-1");
        await Host.PostAsync($"/v2/s/{B}/Auth/refresh", new { refreshToken = joined.Tokens.Refresh + "x" });
        await Host.ConfirmAsync(B, "bad-ticket-secret", "bad-invite-secret");
        secrets.AddRange(["bad-ticket-secret", "bad-invite-secret"]);
        await new MockPushProvider(new LoggerOf<MockPushProvider>(Logs)).SendAsync(new PushSendRequest { Provider = "jpush", PushToken = "device-token-secret", Title = "secret-title", Body = "secret-body" });
        secrets.AddRange(["secret-title", "secret-body"]);
        Assert.That(Logs.Lines, Has.Count.GreaterThan(50), "logging is captured at debug level");
        // EF 默认不输出参数值，任何凭据都不应以明文出现在任何一行。
        foreach (var secret in secrets) Assert.That(Logs.Lines.Where(l => l.Contains(secret)), Is.Empty, "a credential was logged");
        Assert.That(Logs.Lines.Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, $@"(?<![\w-]){code}(?![\w-])")), Is.Empty);
    }

    private sealed class LoggerOf<T>(CapturedLogs logs) : Microsoft.Extensions.Logging.ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id, TState state, Exception? ex, Func<TState, Exception?, string> f) => logs.Log(level, id, state, ex, f);
    }

    /// <summary>平台总量限流按来源计数：换学校、换新旧入口都用同一额度。</summary>
    [Test]
    public async Task V30_PlatformRateLimit_IsSharedAcrossSchoolsAndRoutes()
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(TestAssemblySetup.RedisConnectionString!);
        using var limits = new RateLimitService(new RateLimitConfig { EnableDynamicAdjustment = false }, NullLogger<RateLimitService>.Instance, [redis]);
        Assert.That(limits.GetMatchingPolicy($"/v2/s/{A}/File/abc").Name, Is.EqualTo("default"), "reading images is not an upload");
        var paths = new[] { "/Auth/login", $"/v2/s/{A}/Auth/login", $"/v2/s/{B}/Auth/login", "/v2/account/login", "/v2/platform/auth/login" };
        var allowed = 0;
        for (var i = 0; i < 40; i++) if ((await limits.CheckRateLimitAsync(paths[i % paths.Length], "ip")).IsAllowed) allowed++;
        Assert.That(allowed, Is.EqualTo(30));
        Assert.That((await limits.CheckRateLimitAsync(paths[0], "another-ip")).IsAllowed, Is.True);
        var uploads = 0;
        for (var i = 0; i < 20; i++) if ((await limits.CheckRateLimitAsync(i % 2 == 0 ? "/File/upload/image" : $"/v2/s/{B}/File/upload", "ip")).IsAllowed) uploads++;
        Assert.That(uploads, Is.EqualTo(10));
    }
}
