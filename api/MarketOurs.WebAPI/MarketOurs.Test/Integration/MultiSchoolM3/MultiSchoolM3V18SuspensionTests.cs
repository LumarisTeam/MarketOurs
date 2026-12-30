using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V18：停校与全部新业务写入、互动集合、上传及后台消费并发，提交后不再有任何新增。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V18SuspensionTests(Provider provider) : BusinessTestBase(provider)
{
    [Test]
    public async Task V18_NothingIsWrittenOrDeliveredAfterSuspensionCommits_AndOtherSchoolContinues()
    {
        var platform = await Host.PlatformAsync();
        var (b1, b2, mod, a1) = (await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(B, BMod), await TokenAsync(A, A1));
        await Host.PutAsync($"/v2/s/{B}/Notification/device", new { provider = "jpush", token = "b1" }, b1);
        using var stop = new CancellationTokenSource();
        var accepted = 0;
        Task Loop(Func<Task<Reply>> send) => Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                var reply = await send();
                if (reply.Status == 200) Interlocked.Increment(ref accepted);
                else Assert.That(reply.Status, Is.AnyOf(400, 401, 403, 404, 409, 429), reply.Text);
                await Task.Delay(5);
            }
        });
        var writers = new[]
        {
            Loop(() => Host.PostAsync($"/v2/s/{B}/Post", new { title = "race", content = "x" }, b1)), Loop(() => Host.PostAsync($"/v2/s/{B}/Comment", new { postId = "fx-b-post-1", content = "x" }, b2)),
            Loop(() => Host.PostAsync($"/v2/s/{B}/Post/fx-b-post-1/like", null, b2)), Loop(() => Host.PostAsync($"/v2/s/{B}/members/{B1Member}/follow", null, mod)),
            Loop(() => UploadAsync(B, mod)), Loop(() => Host.PutAsync($"/v2/s/{B}/Post/fx-b-post-3/review", new { approved = true }, mod)),
            Task.Run(async () => { while (!stop.IsCancellationRequested) { await RunEventsAsync(); await Task.Delay(5); } })
        };
        while (Volatile.Read(ref accepted) < 25) await Task.Delay(10);
        Assert.That((await TransitionAsync(platform, BId, "suspend")).Status, Is.EqualTo(200));
        // 停校响应返回即为最终状态；只有已交接外部服务的记账、租约归还与失败请求对 Redis 的撤回可能稍后完成。
        async Task<List<string>> StateAsync() => (await SchoolSnapshotAsync(BId)).Where(r => !r.StartsWith("school_events") && !r.StartsWith("mo:")).ToList();
        var (committed, events, sent) = (await StateAsync(), await CountAsync($"\"school_events\" WHERE \"SchoolId\" = '{BId}'"), Push.Sent.Count);
        await Task.Delay(500);
        var during = await Host.PostAsync($"/v2/s/{A}/Post", new { title = "A continues", content = "x" }, a1);
        await stop.CancelAsync();
        try { await Task.WhenAll(writers); } catch (InvalidOperationException) { /* 停校后取不到上传凭证 */ } catch (AssertionException) { }
        Assert.That(await StateAsync(), Is.EqualTo(committed));
        Assert.That(await CountAsync($"\"school_events\" WHERE \"SchoolId\" = '{BId}'"), Is.EqualTo(events));
        Assert.That(Push.Sent.Count, Is.InRange(sent, sent + 1), "at most the one already handed off");
        Assert.That(during.Status, Is.EqualTo(200));
        await RunEventsAsync();
        Assert.That(await CountAsync("\"posts\" WHERE \"Title\" = 'A continues' AND \"IsReview\""), Is.EqualTo(1));
        foreach (var path in new[] { "Post", "Notification", "File/x", "PostTag" }) Assert.That((await Host.GetAsync($"/v2/s/{B}/{path}", b1)).Status, Is.EqualTo(403));

        // 恢复：旧会话无效；重新登录后读到的互动状态与数据库一致。
        await TransitionAsync(platform, BId, "resume");
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Auth/me", b1)).Status, Is.EqualTo(401));
        await RunEventsAsync();
        var post = await Host.GetAsync($"/v2/s/{B}/Post/fx-b-post-1", await TokenAsync(B, B2));
        var rows = await CountAsync($"\"PostModelUserModel\" WHERE \"LikePostsId\" = 'fx-b-post-1'");
        Assert.That((post.Data["likes"]!.GetValue<long>(), post.Data["isLiked"]!.GetValue<bool>()), Is.EqualTo((rows, rows == 1)), post.Text);
        Assert.That(await Host.Database.QueryAsync("SELECT \"Likes\" FROM \"posts\" WHERE \"Id\" = 'fx-b-post-1'"), Is.EqualTo(new[] { rows.ToString() }));
    }

    /// <summary>甲校停校同样关闭校内入口，平台端点不受影响。</summary>
    [Test]
    public async Task V18_SuspendingXauat_ClosesTheSchoolRoutes()
    {
        var platform = await Host.PlatformAsync();
        var a1 = await TokenAsync(A, A1);
        Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/hot")).Status, Is.EqualTo(200));
        await TransitionAsync(platform, AId, "suspend");
        foreach (var (path, token) in new[] { ($"/v2/s/{A}/Post/hot", (string?)null), ($"/v2/s/{A}/Post", a1), ($"/v2/s/{A}/members/{A1}", (string?)null), ($"/v2/s/{A}/Notification", a1) })
            Assert.That((await Host.GetAsync(path, token)).Status, Is.EqualTo(403), path);
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/login", new { account = AccountTestHost.Email(A1), password = AccountTestHost.Password })).Status, Is.EqualTo(403));
        Assert.That((await Host.GetAsync("/v2/platform/schools", platform)).Status, Is.EqualTo(200));
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post", await TokenAsync(B, B1))).Status, Is.EqualTo(200));
    }
}
