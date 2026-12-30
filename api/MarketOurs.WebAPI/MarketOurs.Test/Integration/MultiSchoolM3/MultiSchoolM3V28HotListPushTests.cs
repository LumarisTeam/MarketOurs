using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V28：逐校分页热榜、第 1001 人、退订、换号、重试与私有推送文案。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V28HotListPushTests(Provider provider) : BusinessTestBase(provider)
{
    private const int Subscribers = 1001;

    private async Task ScheduleAsync()
    {
        using var scheduler = ActivatorUtilities.CreateInstance<SchoolHotListScheduler>(Host.Services);
        await scheduler.ScheduleAsync(new DateOnly(2026, 12, 27));
    }

    private Task<Reply> BindAsync(string slug, string token, string device) => Host.PutAsync($"/v2/s/{slug}/Notification/device", new { provider = "jpush", token = device }, token);

    /// <summary>以真实会话为模板批量建立订阅者：成员、账号、Redis 会话与设备各自独立。</summary>
    private async Task SeedSubscribersAsync()
    {
        var no = "(1 = 0)";
        var yes = "(1 = 1)";
        var members = new List<string>();
        var devices = new List<string>();
        var sessions = new List<KeyValuePair<RedisKey, RedisValue>>();
        await TokenAsync(A, A1);
        var key = (await RedisKeysAsync("mo:v2:session:*")).Single();
        var template = (await RedisDb.StringGetAsync(key)).ToString();
        var sid = key["mo:v2:session:".Length..];
        for (var i = 1; i <= Subscribers; i++)
        {
            var id = $"xauat-hot-sub-{i:D4}";
            members.Add(id);
            devices.Add($"('dev-{i:D4}', '{AId}', '{id}', '{id}', '{sid}-{i:D4}', 1, 1, 1, 'jpush', 'tok-{i:D4}', 'hash-{i:D4}', CURRENT_TIMESTAMP)");
            sessions.Add(new($"mo:v2:session:{sid}-{i:D4}", template.Replace(sid, $"{sid}-{i:D4}").Replace(A1, id)));
        }

        var columns = string.Join(", ", (await Host.Database.ColumnsAsync("users")).Select(c => $"\"{c}\""));
        var memberColumns = string.Join(", ", (await Host.Database.ColumnsAsync("school_members")).Select(c => $"\"{c}\""));
        foreach (var chunk in members.Chunk(200))
        {
            var ids = "(" + string.Join(" UNION ALL ", chunk.Select(m => $"SELECT '{m}' AS n")) + ") ids";
            await Host.Database.ExecuteAsync($"INSERT INTO \"users\" ({columns}) SELECT {columns.Replace("\"id\"", "ids.n").Replace("\"Email\"", "''").Replace("\"IsEmailVerified\"", no).Replace("\"IsActive\"", yes)} FROM \"users\", {ids} WHERE \"id\" = '{A1}'");
            await Host.Database.ExecuteAsync($"INSERT INTO \"school_members\" ({memberColumns}) SELECT {memberColumns.Replace("\"Id\"", "ids.n").Replace("\"AccountId\"", "ids.n")} FROM \"school_members\", {ids} WHERE \"Id\" = '{A1}'");
        }

        foreach (var chunk in devices.Chunk(200))
            await Host.Database.ExecuteAsync("INSERT INTO \"device_bindings\" (\"Id\", \"SchoolId\", \"MemberId\", \"AccountId\", \"SessionId\", \"AccountVersion\", \"AccessVersion\", \"SchoolEpoch\", \"Provider\", \"Token\", \"TokenHash\", \"CreatedAt\") VALUES " + string.Join(',', chunk));
        await RedisDb.StringSetAsync(sessions.ToArray());
    }

    [Test]
    public async Task V28_EverySubscriberReceivesTheirOwnSchoolsListExactlyOnce_IncludingNumber1001()
    {
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"CreatedAt\" = CURRENT_TIMESTAMP");
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"Watch\" = 100000 WHERE \"Id\" IN ('fx-a-post-2', 'fx-b-post-3')");
        await SeedSubscribersAsync();
        var (b1, b2, a2) = (await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(A, A2));
        Assert.That((await BindAsync(B, b1, "tok-b1")).Status, Is.EqualTo(200));
        Assert.That((await BindAsync(B, b2, "tok-b2")).Status, Is.EqualTo(200));
        Assert.That((await BindAsync(A, a2, "tok-a2")).Status, Is.EqualTo(200));
        // 退订者、无效令牌与一次性故障。
        Assert.That((await Host.PutAsync($"/v2/s/{B}/Notification/settings", new { enableEmailNotifications = false, enableHotListPush = false, enableCommentReplyPush = true }, b2)).Status, Is.EqualTo(200));
        var failures = 0;
        Push.Fault = request => request.PushToken switch
        {
            "tok-0500" => new PushSendException("synthetic", true),
            "tok-1001" when Interlocked.Increment(ref failures) == 1 => new PushSendException("synthetic", false),
            _ => null
        };

        await Task.WhenAll(ScheduleAsync(), ScheduleAsync());
        await Task.WhenAll(RunEventsAsync(), RunEventsAsync());
        await Host.Database.ExecuteAsync("UPDATE \"school_events\" SET \"NextAttemptAt\" = NULL WHERE \"Status\" = 'Pending'");
        await RunEventsAsync();
        await ScheduleAsync();
        await RunEventsAsync();

        var hot = Push.Sent.Where(p => p.Data!["type"] == "HotList").ToList();
        Assert.That(hot.Select(p => p.PushToken).Distinct().Count(), Is.EqualTo(hot.Count), "no duplicate delivery");
        var expected = Enumerable.Range(1, Subscribers).Where(i => i != 500).Select(i => $"tok-{i:D4}").Append("tok-a2").Append("tok-b1").ToList();
        Assert.That(hot.Select(p => p.PushToken), Is.EquivalentTo(expected));
        Assert.That(failures, Is.EqualTo(2), "one failure, one retry");
        Assert.That(await CountAsync("\"device_bindings\" WHERE \"Token\" = 'tok-0500'"), Is.Zero, "an invalid token is unbound");
        foreach (var push in hot)
        {
            var school = push.PushToken == "tok-b1" ? (Slug: B, Post: "fx-b-post-3") : (Slug: A, Post: "fx-a-post-2");
            Assert.That((push.Data!["schoolSlug"], push.Data["targetId"], push.Data["deepLink"]), Is.EqualTo((school.Slug, school.Post, $"/s/{school.Slug}/post/{school.Post}")));
        }

        // 私有学校的推送不含标题、正文或参数；公开学校可以带榜单。
        var secret = hot.Single(p => p.PushToken == "tok-b1");
        Assert.That((secret.Title, secret.Body, secret.Data!["params"]), Is.EqualTo((PushText.Title, PushText.Body, "{}")));
        Assert.That(string.Join('|', secret.Data.Values) + secret.Title + secret.Body, Does.Not.Contain("高等数学"));
        Assert.That(hot.First(p => p.PushToken == "tok-0001").Body, Does.Contain("A2").And.Not.Contain("B3"));
        // 站内信同样逐校、每人一条；退订者没有。
        Assert.That(await Host.Database.QueryAsync("SELECT \"SchoolId\", COUNT(*), COUNT(DISTINCT \"UserId\") FROM \"notifications\" WHERE \"Id\" LIKE 'hot-%' GROUP BY \"SchoolId\" ORDER BY COUNT(*) DESC"),
            Is.EqualTo(new[] { $"{AId} | {Subscribers + 4} | {Subscribers + 4}", $"{BId} | 3 | 3" }));
        Assert.That(await CountAsync($"\"notifications\" WHERE \"UserId\" = '{B2Member}'"), Is.Zero);
    }

    [Test]
    public async Task V28_Devices_FollowTheCurrentSessionAndAccount()
    {
        var b1 = await Host.SchoolSessionAsync(B, B1);
        var a1 = await TokenAsync(A, A1);
        async Task<List<string>> DeliverAsync(string title)
        {
            Push.Sent.Clear();
            foreach (var (school, member, post) in new[] { (DualSchoolDatabase.B, B1Member, "fx-b-post-1"), (DualSchoolDatabase.A, A1, "fx-a-post-1") })
            {
                await using var context = Host.Database.Bound(school);
                SchoolEvents.Add(context, SchoolEvents.Notify, post, member, title + member, new NotifyPayload(member, MarketOurs.Data.DataModels.NotificationType.System, title, title, post, null));
                await context.SaveChangesAsync();
            }

            await RunEventsAsync();
            return Push.Sent.Select(p => $"{p.PushToken}:{p.Data!["schoolSlug"]}").Order().ToList();
        }

        await BindAsync(B, b1.Access, "phone-1");
        await BindAsync(A, a1, "phone-2");
        Assert.That(await DeliverAsync("first"), Is.EqualTo(new[] { "phone-1:pilot-b", "phone-2:xauat" }));
        // 同一台手机换成甲校账号：旧绑定立即失效，乙校消息不再到达。
        await BindAsync(A, a1, "phone-1");
        Assert.That(await DeliverAsync("switched"), Is.EqualTo(new[] { "phone-1:xauat" }));
        await BindAsync(B, b1.Access, "phone-3");
        // 新版设备绑定入口绑定当前会话。
        Assert.That((await Host.PutAsync($"/v2/s/{A}/Notification/device", new { provider = "jpush", token = "phone-4" }, a1)).Status, Is.EqualTo(200));
        Assert.That(await DeliverAsync("rebound"), Is.EqualTo(new[] { "phone-3:pilot-b", "phone-4:xauat" }));
        // 登出即停止投递并清除绑定。
        await Host.PostAsync($"/v2/s/{B}/Auth/logout", null, b1.Access);
        Assert.That(await DeliverAsync("logged-out"), Is.EqualTo(new[] { "phone-4:xauat" }));
        Assert.That(await CountAsync("\"device_bindings\" WHERE \"Token\" = 'phone-3'"), Is.Zero);
        // 改密或撤权使代次变化，设备须重新绑定。
        await Host.Database.ExecuteAsync($"UPDATE \"users\" SET \"SessionVersion\" = \"SessionVersion\" + 1 WHERE \"id\" = '{A1}'");
        Assert.That(await DeliverAsync("revoked"), Is.Empty);
    }
}
