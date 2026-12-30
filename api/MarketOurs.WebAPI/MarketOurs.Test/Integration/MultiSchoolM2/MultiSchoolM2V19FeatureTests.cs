using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.Integration.MultiSchoolM1;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>
/// V19：功能开关在当前已实现的路径生效（旧入口的教师评价与热榜、新旧发帖审核、后台审核），只影响本校；关闭加入不影响已有成员。
/// 新版教师评价、搜索、热榜接口与逐校推送由 T11、T12、T14 提供，届时须接入同一开关。
/// </summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V19FeatureTests(Provider provider) : AccountTestBase(provider)
{
    private string _platform = null!;

    private async Task ConfigureAsync(string school, object change, string key)
    {
        var version = (await Host.GetAsync("/v2/platform/schools/" + school, _platform)).Data["version"]!.GetValue<int>();
        var body = System.Text.Json.JsonSerializer.SerializeToNode(change)!.AsObject();
        body["expectedVersion"] = version;
        var reply = await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/" + school, _platform, body, key);
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
    }

    [Test]
    public async Task V19_TeacherReviewsAndHotList_CloseEveryExistingPath_IncludingWarmCaches()
    {
        _platform = await Host.PlatformAsync();
        var member = await Host.SchoolSessionAsync(A, A1);
        var admin = await Host.SchoolSessionAsync(A, AAdmin);
        var search = $"/v2/s/{A}/TeacherComment/search?keyword=%E9%AB%98%E7%AD%89%E6%95%B0%E5%AD%A6";
        Assert.That((await Host.GetAsync(search)).Status, Is.EqualTo(200));
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"CreatedAt\" = CURRENT_TIMESTAMP WHERE \"Id\" = 'fx-a-post-1'");
        var warm = await Host.GetAsync($"/v2/s/{A}/Post/hot?count=10");
        Assert.That(warm.Status, Is.EqualTo(200), "warms the hot list cache: " + warm.Text);

        await ConfigureAsync(XauatSchool.Id, new { teacherReviewEnabled = false, hotListEnabled = false }, "off");
        foreach (var (method, path, token) in new[]
                 {
                     (HttpMethod.Get, search, null), (HttpMethod.Get, $"/v2/s/{A}/TeacherComment/mine", member.Access),
                     (HttpMethod.Get, $"/v2/s/{A}/TeacherComment/pending", admin.Access),
                     (HttpMethod.Get, $"/v2/s/{A}/Post/hot?count=10", (string?)null), (HttpMethod.Get, $"/v2/s/{A}/Post/hot?count=10", member.Access)
                 })
            Assert.That((await Host.SendAsync(method, path, token)).Status, Is.EqualTo(404), path);
        var create = new { teacherName = "t", courseName = "c", comment = "x", star = 5 };
        Assert.That((await Host.PostAsync($"/v2/s/{A}/TeacherComment", create, member.Access)).Status, Is.EqualTo(404));
        Assert.That(await CountAsync("\"teacher_comments\" WHERE \"TeacherName\" = 't'"), Is.Zero);

        // 关闭前入队的教师评价不再被审核，其他审核照常。
        var review = new Mock<IReviewService>();
        review.Setup(r => r.Review(It.IsAny<string>())).ReturnsAsync("");
        await ConsumeAsync(review.Object, new ReviewMessage("fx-a-tc-pending", ReviewType.TeacherComment, XauatSchool.Id),
            new ReviewMessage("fx-b-tc-pending", ReviewType.TeacherComment, BId), new ReviewMessage("fx-a-post-pending", ReviewType.Post, XauatSchool.Id));
        Assert.That(await Host.Database.QueryAsync("SELECT \"Key\" FROM \"teacher_comments\" WHERE \"Key\" LIKE '%pending' AND \"IsReview\""), Is.EqualTo(new[] { "fx-b-tc-pending" }));
        Assert.That(await CountAsync("\"posts\" WHERE \"Id\" = 'fx-a-post-pending' AND \"IsReview\""), Is.EqualTo(1));
        Assert.That((await Host.GetAsync("/v2/platform/schools/" + BId, _platform)).Data["features"]!.ToJsonString(), Does.Not.Contain("false"), "school B is unaffected");

        await ConfigureAsync(XauatSchool.Id, new { teacherReviewEnabled = true, hotListEnabled = true }, "on");
        Assert.That((await Host.GetAsync(search)).Status, Is.EqualTo(200));
        Assert.That((await Host.PostAsync($"/v2/s/{A}/TeacherComment", create, member.Access)).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task V19_ReviewSwitch_AppliesToOneSchool_AndClosedJoinKeepsExistingMembers()
    {
        _platform = await Host.PlatformAsync();
        await ConfigureAsync(BId, new { postReviewRequired = false }, "review-off");
        var b = await Host.SchoolSessionAsync(B, B1);
        var a = await Host.SchoolSessionAsync(A, A1);
        var direct = await Host.PostAsync($"/v2/s/{B}/Post", new { title = "direct", content = "x" }, b.Access);
        Assert.That(direct.Data["isReview"]!.GetValue<bool>(), Is.True, direct.Text);
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Comment", new { postId = direct.Str("id"), content = "x" }, b.Access)).Data["isReview"]!.GetValue<bool>(), Is.True);
        Assert.That(await CountAsync($"\"school_events\" WHERE \"SchoolId\" = '{BId}'"), Is.Zero, "no review request is produced");
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Post", new { title = "still reviewed", content = "x" }, a.Access)).Data["isReview"]!.GetValue<bool>(), Is.False);
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Post", new { title = "still reviewed", content = "x" }, a.Access)).Data["isReview"]!.GetValue<bool>(), Is.False);
        await ConfigureAsync(XauatSchool.Id, new { postReviewRequired = false }, "review-off-a");
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Post", new { title = "direct after switch", content = "x" }, a.Access)).Data["isReview"]!.GetValue<bool>(), Is.True);
        // 开关不提供越权路径：非成员仍不能读写。
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/{direct.Str("id")}", a.Access)).Status, Is.EqualTo(404));

        var invite = await Host.InviteAsync(B, BAdmin);
        await ConfigureAsync(BId, new { joinPolicy = "Closed" }, "closed");
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Auth/me", b.Access)).Status, Is.EqualTo(200));
        await Host.SchoolSessionAsync(B, B1);
        Assert.That((await Host.ConfirmAsync(B, await Host.RegisterTicketAsync(B, "late@synthetic.invalid"), invite)).Status, Is.EqualTo(403));
        var admin = await Host.SchoolSessionAsync(B, BAdmin);
        Assert.That((await Host.PostAsync($"/v2/s/{B}/invitations", new { maxUses = 1, validDays = 1 }, admin.Access)).Status, Is.EqualTo(403));
        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" > 0"), Is.Zero);
    }

    private async Task ConsumeAsync(IReviewService review, params ReviewMessage[] messages)
    {
        var queue = new ReviewMessageQueue();
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.Setup(f => f.CreateScope()).Returns(() => new Scope(Host.Services.CreateScope(), review));
        using var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        var notifications = new NotificationMessageQueue();
        using var consumer = new ReviewBackgroundService(queue, scopes.Object, notifications, cache, new Mock<IDistributedCache>().Object, NullLogger<ReviewBackgroundService>.Instance);
        foreach (var message in messages) await queue.EnqueueAsync(message);
        await consumer.StartAsync(default);
        for (var i = 0; i < 200 && notifications.Count < messages.Length - 1; i++) await Task.Delay(20);
        await consumer.StopAsync(default);
    }

    private sealed class Scope(IServiceScope inner, IReviewService review) : IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;
        public object? GetService(Type type) => type == typeof(IReviewService) ? review : inner.ServiceProvider.GetService(type);
        public void Dispose() => inner.Dispose();
    }
}
