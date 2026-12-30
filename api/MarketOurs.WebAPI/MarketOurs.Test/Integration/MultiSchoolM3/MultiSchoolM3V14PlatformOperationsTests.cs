using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V14：运维接口与全局日志只对平台会话开放；平台会话不因此获得校内读取权。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V14PlatformOperationsTests(Provider provider) : BusinessTestBase(provider)
{
    [Test]
    public async Task V14_OperationsArePlatformOnly_Idempotent_AndAudited()
    {
        var platform = await Host.PlatformAsync();
        var root = "/v2/platform/schools/" + BId;
        var body = new { expectedVersion = 1, reason = "synthetic" };
        foreach (var (token, expected) in new[] { (await TokenAsync(B, BAdmin), 403), (await TokenAsync(A, AAdmin), 403), (await Host.AccountSessionAsync(BAdmin), 403), ((string?)null, 401) })
        {
            Assert.That((await Host.GetAsync(root + "/status-report", token)).Status, Is.EqualTo(expected));
            foreach (var path in new[] { "/delivery/pause", "/delivery/resume", "/events/requeue" })
                Assert.That((await Host.PostAsync(root + path, body, token, "k")).Status, Is.EqualTo(expected), path);
            if (token == null) continue;
            foreach (var path in new[] { "/v2/platform/logs", "/v2/platform/logs/statistics", "/v2/platform/ip-blacklist/stats", "/v2/platform/cache/clean" })
                Assert.That((await Host.GetAsync(path, token)).Status, Is.AnyOf(401, 403), path);
        }

        var results = await RaceAsync(Enumerable.Range(0, 3).Select(_ => (Func<Task<Reply>>)(() => Host.PostAsync(root + "/delivery/pause", body, platform, "same"))).ToArray());
        Assert.That(results.Select(r => r.Status), Is.All.EqualTo(200));
        Assert.That((await Host.PostAsync(root + "/delivery/pause", body, platform, "stale")).Status, Is.EqualTo(409));
        Assert.That((await Host.PostAsync(root + "/delivery/resume", new { expectedVersion = 2, reason = "done" }, platform, "resume")).Status, Is.EqualTo(200));
        Assert.That(await Host.Database.QueryAsync($"SELECT \"Action\", \"BeforeState\", \"AfterState\", \"ActorAccountId\" FROM \"audit_events\" WHERE \"SchoolId\" = '{BId}' AND \"Action\" LIKE 'school.delivery%' ORDER BY \"CreatedAt\""),
            Is.EqualTo(new[] { "school.delivery-pause | Running | Paused | acct-platform-only-admin", "school.delivery-resume | Paused | Running | acct-platform-only-admin" }));

        // 平台会话仍不能读取私有内容。
        var report = await Host.GetAsync(root + "/status-report", platform);
        Assert.That(report.Text, Does.Not.Contain("高等数学").And.Not.Contain("fx-b").And.Not.Contain("mbr-"));
        foreach (var path in new[] { "Post/fx-b-post-1", "members/" + B1Member, "Report", "Notification", "TeacherComment/search" })
            Assert.That((await Host.GetAsync($"/v2/s/{B}/{path}", platform)).Status, Is.AnyOf(401, 404), path);
    }
}
