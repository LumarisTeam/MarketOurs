using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json.Nodes;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>V25：冷热缓存、第二实例、撤审、收紧可见范围、Redis 中断与恢复。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM3V25CacheTests(Provider provider) : BusinessTestBase(provider)
{
    [Test]
    public async Task V25_CachesAreScopedBySchool_RevalidatedAcrossInstances_AndOldKeysAreNeverRead()
    {
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"CreatedAt\" = CURRENT_TIMESTAMP");
        // 投毒：旧的无校键含有不可信内容。
        foreach (var key in new[] { "post_dist_fx-a-post-1", "hot_posts_dist_10", "comment_dist_fx-a-c-root" })
            await RedisDb.HashSetAsync(key, "data", """[{"id":"poison","title":"poison"}]""");
        await RedisDb.SetAddAsync("post:fx-a-post-1:likes", ["x", "y", "z"]);
        await RedisDb.StringSetAsync("post:fx-a-post-1:watch", 999);

        await using var peer = await Host.StartPeerAsync();
        using var second = new HttpClient { BaseAddress = new Uri(AccountTestHost.Address(peer)) };
        Task<Reply> Peer(string path, string? token = null) => AccountTestHost.SendAsync(second, HttpMethod.Get, path, token);
        var (a1, b1, b2, modA) = (await TokenAsync(A, A1), await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(A, AMod));

        // 冷 A、热 A，再读 B；两实例结果一致，互不混入。
        for (var i = 0; i < 2; i++)
            foreach (var get in new Func<string, string?, Task<Reply>>[] { Host.GetAsync, Peer })
            {
                Assert.That(Ids(await get($"/v2/s/{A}/Post/hot?count=10", null)), Is.EquivalentTo(new[] { "fx-a-post-1", "fx-a-post-2" }));
                Assert.That(Ids(await get($"/v2/s/{A}/Post/hot", null)), Is.EquivalentTo(new[] { "fx-a-post-1", "fx-a-post-2" }));
                Assert.That(Ids(await get($"/v2/s/{B}/Post/hot", b1)), Is.EquivalentTo(new[] { "fx-b-post-1", "fx-b-post-2", "fx-b-post-3" }));
                var detail = await get($"/v2/s/{A}/Post/fx-a-post-1", null);
                Assert.That((detail.Str("title")!.Contains("A1"), detail.Data["likes"]!.GetValue<int>()), Is.EqualTo((true, 0)), detail.Text);
                Assert.That(detail.Data["watch"]!.GetValue<int>(), Is.LessThan(100));
            }

        var keys = await RedisKeysAsync("*");
        Assert.That(keys.Where(k => k.Contains("hot_posts_dist")), Is.SupersetOf(new[] { $"mo:v2:s:{AId}:hot_posts_dist_10", $"mo:v2:s:{BId}:hot_posts_dist_10" }));
        Assert.That(keys.Where(k => !k.StartsWith("mo:v2:")), Is.EquivalentTo(new[] { "post_dist_fx-a-post-1", "hot_posts_dist_10", "comment_dist_fx-a-c-root", "post:fx-a-post-1:likes", "post:fx-a-post-1:watch" }),
            "no school data is written under an unscoped key");

        // 动态点赞状态按成员单独读取；缓存中只有公共字段。
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Post/fx-a-post-1/like", null, a1)).Status, Is.EqualTo(200));
        Assert.That((await Peer($"/v2/s/{A}/Post/fx-a-post-1", a1)).Data["isLiked"]!.GetValue<bool>(), Is.True);
        Assert.That((await Peer($"/v2/s/{A}/Post/fx-a-post-1")).Data["isLiked"], Is.Null);
        Assert.That((await Peer($"/v2/s/{A}/Post/fx-a-post-1")).Data["likes"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That((await RedisDb.HashGetAsync($"mo:v2:s:{AId}:post_dist_fx-a-post-1", "data")).ToString(), Does.Not.Contain("\"IsLiked\":true"));

        // 锁按校区分：同名目标在甲校被占用不影响乙校。
        await RedisDb.StringSetAsync($"mo:v2:s:{AId}:lock:like:fx-a-post-2:{A1}", "held", TimeSpan.FromMinutes(1));
        await RedisDb.StringSetAsync($"mo:v2:s:{AId}:lock:like:fx-b-post-2:{B1Member}", "held", TimeSpan.FromMinutes(1));
        Assert.That((await Host.PostAsync($"/v2/s/{A}/Post/fx-a-post-2/like", null, a1)).Status, Is.EqualTo(429));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Post/fx-b-post-2/like", null, b1)).Status, Is.EqualTo(200));

        // 实例一撤审，实例二的热缓存立即不可用。
        Assert.That((await Host.PutAsync($"/v2/s/{A}/Post/fx-a-post-1/review", new { approved = false, reason = "synthetic" }, modA)).Status, Is.EqualTo(200));
        foreach (var get in new Func<string, string?, Task<Reply>>[] { Host.GetAsync, Peer })
        {
            Assert.That((await get($"/v2/s/{A}/Post/fx-a-post-1", null)).Status, Is.EqualTo(404));
            Assert.That((await get($"/v2/s/{A}/Post/fx-a-post-1/comments", null)).Status, Is.EqualTo(404));
            Assert.That((await get($"/v2/s/{A}/Post/fx-a-post-1", null)).Status, Is.EqualTo(404));
            Assert.That(Ids(await get($"/v2/s/{A}/Post/hot?count=10", null)), Is.EqualTo(new[] { "fx-a-post-2" }));
            Assert.That(Ids(await get($"/v2/s/{A}/Post/hot", null)), Is.EqualTo(new[] { "fx-a-post-2" }));
        }

        // 收紧甲校可见范围：已预热的公开缓存在新旧入口都不能绕过。
        var platform = await Host.PlatformAsync();
        await ConfigureAsync(platform, AId, new JsonObject { ["readPolicy"] = "MembersOnly" });
        foreach (var get in new Func<string, string?, Task<Reply>>[] { Host.GetAsync, Peer })
        {
            foreach (var path in new[] { $"/v2/s/{A}/Post/hot", $"/v2/s/{A}/Post", $"/v2/s/{A}/PostTag", $"/v2/s/{A}/TeacherComment/search", $"/v2/s/{A}/members/{A1}/followers" })
                Assert.That((await get(path, null)).Status, Is.EqualTo(401), path);
            Assert.That((await get($"/v2/s/{A}/Post/fx-a-post-2", null)).Status, Is.EqualTo(404));
            Assert.That((await get($"/v2/s/{A}/Comment/fx-a-c-root", null)).Status, Is.EqualTo(404));
            Assert.That((await get($"/v2/s/{A}/members/{A1}", null)).Status, Is.EqualTo(404));
            Assert.That((await get($"/v2/s/{A}/Post/fx-a-post-2", b2)).Status, Is.EqualTo(404));
            Assert.That((await get($"/v2/s/{A}/Post/hot", a1)).Status, Is.EqualTo(200));
        }

        Assert.That((await Host.PostAsync($"/v2/s/{A}/Auth/login", new { account = AccountTestHost.Email(A1), password = AccountTestHost.Password })).Status, Is.EqualTo(200), "sign-in stays reachable");
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/hot", b1)).Status, Is.EqualTo(200));
    }

    [Test]
    public async Task V25_RedisOutage_FailsClosedForMembers_KeepsPublicReads_AndRecovers()
    {
        await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"CreatedAt\" = CURRENT_TIMESTAMP");
        var (a1, b1) = (await TokenAsync(A, A1), await TokenAsync(B, B1));
        Assert.That((await Host.PostAsync($"/v2/s/{B}/Post/fx-b-post-1/like", null, b1)).Status, Is.EqualTo(200));
        await Host.GetAsync($"/v2/s/{A}/Post/hot?count=10");
        Host.Redis.Break();
        try
        {
            Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/fx-a-post-1")).Status, Is.EqualTo(200), "public reads come from the database");
            Assert.That((await Host.GetAsync($"/v2/s/{A}/Post/hot?count=10")).Status, Is.EqualTo(200));
            // 会话无法确认时只剩游客身份：列表 401，具体对象与不存在相同。
            Assert.That((await Host.GetAsync($"/v2/s/{B}/Post", b1)).Status, Is.EqualTo(401), "an unconfirmed session is refused");
            Assert.That((await Host.GetAsync($"/v2/s/{B}/Post/fx-b-post-1", b1)).Status, Is.EqualTo(404));
            Assert.That((await Host.PostAsync($"/v2/s/{A}/Post/fx-a-post-1/like", null, a1)).Status, Is.EqualTo(401));
            // 中断期间撤审（数据库直接变更模拟另一实例）仍对公开读取立即生效。
            await Host.Database.ExecuteAsync("UPDATE \"posts\" SET \"IsReview\" = (1 = 0) WHERE \"Id\" = 'fx-a-post-2'");
            Assert.That(Ids(await Host.GetAsync($"/v2/s/{A}/Post/hot?count=10")), Is.EqualTo(new[] { "fx-a-post-1" }));
        }
        finally
        {
            Host.Redis.Restore();
        }

        for (var i = 0; i < 40 && (await Host.GetAsync($"/v2/s/{B}/Auth/me", b1)).Status != 200; i++) await Task.Delay(250);
        var restored = await Host.GetAsync($"/v2/s/{B}/Post/fx-b-post-1", b1);
        Assert.That((restored.Status, restored.Data["likes"]!.GetValue<int>(), restored.Data["isLiked"]!.GetValue<bool>()), Is.EqualTo((200, 1, true)), restored.Text);
        // 互动集合丢失后由数据库重建，事件仍使两者一致。
        foreach (var key in await RedisKeysAsync($"mo:v2:s:{BId}:post:*")) await RedisDb.KeyDeleteAsync((RedisKey)key);
        await RunEventsAsync();
        restored = await Host.GetAsync($"/v2/s/{B}/Post/fx-b-post-1", b1);
        Assert.That((restored.Data["likes"]!.GetValue<int>(), restored.Data["isLiked"]!.GetValue<bool>()), Is.EqualTo((1, true)), restored.Text);
        Assert.That(await CountAsync("\"PostModelUserModel\" WHERE \"LikePostsId\" = 'fx-b-post-1'"), Is.EqualTo(1));
    }

    /// <summary>真实数据库与 Redis 上的并发切换：每个成员的最终态度、集合与计数一致。</summary>
    [Test]
    public async Task V25_ConcurrentReactions_ConvergeInRedisAndDatabase()
    {
        var tokens = new[] { await TokenAsync(B, B1), await TokenAsync(B, B2), await TokenAsync(B, BMod), await TokenAsync(B, BAdmin) };
        foreach (var kind in new[] { "like", "dislike", "like" })
        {
            var results = await RaceAsync(tokens.Select(t => (Func<Task<Reply>>)(() => Host.PostAsync($"/v2/s/{B}/Post/fx-b-post-1/{kind}", null, t))).ToArray());
            Assert.That(results.Select(r => r.Status), Is.All.EqualTo(200), string.Join("\n", results.Select(r => r.Text)));
            await Task.WhenAll(RunEventsAsync(), RunEventsAsync()); // 两个消费者争用
        }

        await RunEventsAsync();
        Assert.That(await Host.Database.QueryAsync("SELECT \"Likes\", \"Dislikes\" FROM \"posts\" WHERE \"Id\" = 'fx-b-post-1'"), Is.EqualTo(new[] { "4 | 0" }));
        Assert.That(await CountAsync("\"PostModelUserModel\""), Is.EqualTo(4));
        Assert.That(await CountAsync("\"PostModelUserModel1\""), Is.Zero);
        Assert.That(await RedisDb.SetLengthAsync($"mo:v2:s:{BId}:post:fx-b-post-1:likes"), Is.EqualTo(4));
    }

    [Test]
    public async Task ReactionsWithoutRedis_ReadTheirOwnWrites()
    {
        using var scope = Host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ISchoolContextAccessor>().Bind(SchoolContext.ForBackground(BId));
        var likes = ActivatorUtilities.CreateInstance<LikeManager>(scope.ServiceProvider,
            Array.Empty<IConnectionMultiplexer>(), new RedisLockService([]));
        foreach (var post in new[] { true, false })
        {
            Task<LikeToggleResult> Like() => post ? likes.SetPostLikeAsync("fx-b-post-2", B1Member) : likes.SetCommentLikeAsync("fx-b-c-root", B1Member);
            Task<LikeToggleResult> Dislike() => post ? likes.SetPostDislikeAsync("fx-b-post-2", B1Member) : likes.SetCommentDislikeAsync("fx-b-c-root", B1Member);
            Assert.That(await Like(), Is.EqualTo(new LikeToggleResult(true, false, 1, 0)));
            Assert.That(await Like(), Is.EqualTo(new LikeToggleResult(false, false, 0, 0)));
            await Like();
            Assert.That(await Dislike(), Is.EqualTo(new LikeToggleResult(false, true, 0, 1)));
            Assert.That(await Dislike(), Is.EqualTo(new LikeToggleResult(false, false, 0, 0)));
        }
    }

    [Test]
    public async Task CacheCleaning_PreservesOperationalState_AndRequiresExplicitSessionRevocation()
    {
        var platform = await Host.PlatformAsync();
        var user = await TokenAsync(B, B1);
        var prefix = $"mo:v2:s:{BId}:";
        var cache = prefix + "post_dist_test";
        var protectedKeys = new[] { "other:app", prefix + "lock:like:x", prefix + "quota:requests:x", prefix + "post:x:likes", "mo:v2:flow-throttle:test" };
        foreach (var key in protectedKeys.Append(cache)) await RedisDb.StringSetAsync(key, "value");
        const string root = "/v2/platform/cache/clean";
        var result = await Host.GetAsync(root, platform);
        Assert.That(result.Status, Is.EqualTo(200), result.Text);
        Assert.That(await RedisDb.KeyExistsAsync(cache), Is.False);
        foreach (var key in protectedKeys) Assert.That(await RedisDb.KeyExistsAsync(key), Is.True, key);
        Assert.That((await Host.PostAsync(root + "-sessions", null, platform)).Status, Is.EqualTo(400));
        Assert.That((await Host.GetAsync("/v2/account", user)).Status, Is.EqualTo(200));
        Assert.That((await Host.PostAsync(root + "-sessions?confirmed=true", null, platform)).Status, Is.EqualTo(200));
        var denied = await Host.GetAsync("/v2/account", user);
        Assert.That(denied.Status, Is.EqualTo(401));
        Assert.That(denied.Json?["code"]?.GetValue<int>(), Is.EqualTo(401), denied.Text);
    }
}
