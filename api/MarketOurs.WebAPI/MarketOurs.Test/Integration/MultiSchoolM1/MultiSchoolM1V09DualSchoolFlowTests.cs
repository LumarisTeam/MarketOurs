using System.Diagnostics;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.Test.MultiSchool;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>V09：两校分别发帖、审核、评论与读取，双向替换 ID 后全部无副作用；附查询计划与合成基准。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM1V09DualSchoolFlowTests(Provider provider) : IntegrationTestBase
{
    private sealed record Side(string Slug, string SchoolId, TestIdentity Author, TestIdentity Other, TestIdentity Moderator, string Tag, string Prefix);

    private static readonly Side A = new("xauat", XauatSchool.Id, TestIdentity.A(DualSchoolFixtureFactory.A1LegacyId),
        TestIdentity.A("legacy-xauat-u-a2"), TestIdentity.A("legacy-xauat-u-mod"),
        MarketOurs.Data.DataTool.ToMd5Hash(DualSchoolFixtureDataset.SharedTagName), "fx-a");

    private static readonly Side B = new("pilot-b", DualSchoolFixtureFactory.SchoolBId, TestIdentity.B("1"),
        TestIdentity.B("2"), TestIdentity.B("mod"), "tag-pilot-b-secondhand", "fx-b");

    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task V09_BothSchools_PostReviewCommentRead_AndCrossSchoolIdsAreInvisible()
    {
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(database);
        await using var host = await SchoolTestHost.StartAsync(database);
        var a = await FullFlowAsync(host, database, A);
        var b = await FullFlowAsync(host, database, B);

        // 可见范围：A 公开，游客与外校成员按游客读取；B 仅成员可见，具体对象 404，列表按身份拒绝。
        foreach (var identity in new[] { null, B.Author, new TestIdentity("acct-platform-only-admin") })
        {
            Assert.That((await host.SendAsync(HttpMethod.Get, $"/v2/s/xauat/Post/{a.Post}", identity)).Status, Is.EqualTo(200));
            Assert.That((await host.SendAsync(HttpMethod.Get, "/v2/s/xauat/Post/fx-a-post-pending", identity)).Status, Is.EqualTo(404));
        }

        foreach (var (identity, listStatus) in new (TestIdentity?, int)[] { (null, 401), (A.Author, 403), (A.Moderator, 403) })
        {
            Assert.That((await host.SendAsync(HttpMethod.Get, $"/v2/s/pilot-b/Post/{b.Post}", identity)).Status, Is.EqualTo(404));
            Assert.That((await host.SendAsync(HttpMethod.Get, $"/v2/s/pilot-b/Post/{b.Post}/comments", identity)).Status, Is.EqualTo(404));
            Assert.That((await host.SendAsync(HttpMethod.Get, $"/v2/s/pilot-b/Comment/{b.Comment}", identity)).Status, Is.EqualTo(404));
            Assert.That((await host.SendAsync(HttpMethod.Get, "/v2/s/pilot-b/Post", identity)).Status, Is.EqualTo(listStatus));
        }

        await CrossAsync(host, database, A, B, b);
        await CrossAsync(host, database, B, A, a);
    }

    /// <summary>在 home 学校以合法身份操作 foreign 学校的对象 ID。</summary>
    private static async Task CrossAsync(SchoolTestHost host, SchoolDatabase database, Side home, Side foreign, (string Post, string Comment) ids)
    {
        var before = await SnapshotAsync(database);
        var post = $"{foreign.Prefix}-post-1";
        var pending = $"{foreign.Prefix}-post-pending";
        var comment = $"{foreign.Prefix}-c-root";
        var content = new { title = "cross", content = "cross" };
        foreach (var identity in new[] { home.Author, home.Moderator })
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Get, $"Post/{ids.Post}", null), (HttpMethod.Get, $"Post/{post}", null),
                     (HttpMethod.Get, $"Post/{pending}", null), (HttpMethod.Get, $"Post/{post}/comments", null),
                     (HttpMethod.Put, $"Post/{post}", content), (HttpMethod.Delete, $"Post/{post}", null),
                     (HttpMethod.Delete, $"Post/{pending}", null), (HttpMethod.Get, $"Comment/{ids.Comment}", null),
                     (HttpMethod.Put, $"Comment/{comment}", content), (HttpMethod.Delete, $"Comment/{comment}", null),
                     (HttpMethod.Post, "Comment", new { postId = post, content = "cross" }),
                     (HttpMethod.Post, "Comment", new { postId = $"{home.Prefix}-post-1", parentCommentId = comment, content = "cross" })
                 })
        {
            var response = await host.SendAsync(method, $"/v2/s/{home.Slug}/{path}", identity, body);
            Assert.That(response.Status, Is.EqualTo(404), $"{home.Slug} {method} {path}: {response.Text}");
            Assert.That(response.Text, Does.Not.Contain(foreign.SchoolId));
        }

        foreach (var path in new[] { $"Post/{pending}/review", $"Post/{ids.Post}/review", $"Comment/{comment}/review" })
            Assert.That((await host.SendAsync(HttpMethod.Put, $"/v2/s/{home.Slug}/{path}", home.Moderator, new { approved = false })).Status, Is.EqualTo(404), path);
        // 他校标签不能用于本校发帖。
        Assert.That((await host.SendAsync(HttpMethod.Post, $"/v2/s/{home.Slug}/Post", home.Author, new { title = "t", content = "c", tagId = foreign.Tag })).Status, Is.EqualTo(400));
        // 直接在对方路由上使用本校会话。
        Assert.That((await host.SendAsync(HttpMethod.Delete, $"/v2/s/{foreign.Slug}/Post/{post}", home.Moderator)).Status, Is.EqualTo(403));
        Assert.That((await host.SendAsync(HttpMethod.Put, $"/v2/s/{foreign.Slug}/Post/{pending}/review", home.Moderator, new { approved = true })).Status, Is.EqualTo(403));

        var queue = await host.SendAsync(HttpMethod.Get, $"/v2/s/{home.Slug}/Post/pending", home.Moderator);
        Assert.That(queue.Text, Does.Contain($"{home.Prefix}-post-pending").And.Not.Contain(foreign.Prefix));
        Assert.That(await SnapshotAsync(database), Is.EqualTo(before), "rejected requests must not change objects, counters, events or audits");
        Assert.That(host.ReviewQueue.DequeueAllAsync(new CancellationToken(true)).GetAsyncEnumerator().MoveNextAsync().AsTask().IsCompletedSuccessfully, Is.False);
    }

    private static async Task<(string Post, string Comment)> FullFlowAsync(SchoolTestHost host, SchoolDatabase database, Side side)
    {
        var root = $"/v2/s/{side.Slug}";
        var events = await EventsAsync();
        var created = await host.SendAsync(HttpMethod.Post, $"{root}/Post", side.Author, new { title = "合成发帖", content = "正文", tagId = side.Tag });
        Assert.That(created.Status, Is.EqualTo(200), created.Text);
        var post = created.Json!["data"]!["id"]!.GetValue<string>();
        Assert.That(created.Json["data"]!["author"]!["id"]!.GetValue<string>(), Is.EqualTo(side.Author.MemberId));

        // 待审：作者与审核员可见且不计浏览，其他成员与列表不可见。
        Assert.That((await host.SendAsync(HttpMethod.Get, $"{root}/Post/{post}", side.Author)).Json!["data"]!["watch"]!.GetValue<int>(), Is.Zero);
        Assert.That((await host.SendAsync(HttpMethod.Get, $"{root}/Post/{post}", side.Other)).Status, Is.EqualTo(404));
        Assert.That((await host.SendAsync(HttpMethod.Get, $"{root}/Post", side.Other)).Text, Does.Not.Contain(post));
        Assert.That((await host.SendAsync(HttpMethod.Post, $"{root}/Comment", side.Other, new { postId = post, content = "x" })).Status, Is.EqualTo(404));
        Assert.That((await host.SendAsync(HttpMethod.Get, $"{root}/Post/pending", side.Moderator)).Text, Does.Contain(post));
        Assert.That((await host.SendAsync(HttpMethod.Put, $"{root}/Post/{post}/review", side.Author, new { approved = true })).Status, Is.EqualTo(403));
        Assert.That((await host.SendAsync(HttpMethod.Put, $"{root}/Post/{post}/review", side.Moderator, new { approved = true })).Status, Is.EqualTo(200));

        var detail = await host.SendAsync(HttpMethod.Get, $"{root}/Post/{post}", side.Other);
        Assert.That(detail.Status, Is.EqualTo(200), detail.Text);
        Assert.That(detail.Json!["data"]!["watch"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(detail.Text, Does.Not.Contain("reviewedBy").IgnoreCase.And.Not.Contain("aiReason").IgnoreCase);
        var list = await host.SendAsync(HttpMethod.Get, $"{root}/Post?tagId={side.Tag}", side.Other);
        Assert.That(list.Text, Does.Contain(post));
        Assert.That(list.Json!["data"]!["total"]!.GetValue<int>(), Is.EqualTo(side == A ? 3 : 4));

        // 父子评论与审核
        var parent = await host.SendAsync(HttpMethod.Post, $"{root}/Comment", side.Other, new { postId = post, content = "父评论", userId = "forged" });
        Assert.That(parent.Status, Is.EqualTo(200), parent.Text);
        var comment = parent.Json!["data"]!["id"]!.GetValue<string>();
        Assert.That((await host.SendAsync(HttpMethod.Get, $"{root}/Post/{post}/comments", side.Author)).Text, Does.Not.Contain(comment));
        Assert.That((await host.SendAsync(HttpMethod.Post, $"{root}/Comment", side.Author, new { postId = post, parentCommentId = comment, content = "x" })).Status, Is.EqualTo(404), "pending parents cannot be replied to");
        Assert.That((await host.SendAsync(HttpMethod.Put, $"{root}/Comment/{comment}/review", side.Moderator, new { approved = true })).Status, Is.EqualTo(200));
        var reply = await host.SendAsync(HttpMethod.Post, $"{root}/Comment", side.Author, new { postId = post, parentCommentId = comment, content = "子评论" });
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
        Assert.That((await host.SendAsync(HttpMethod.Post, $"{root}/Comment", side.Author, new { postId = $"{side.Prefix}-post-2", parentCommentId = comment, content = "x" })).Status, Is.EqualTo(404), "cross-post parent");
        Assert.That((await host.SendAsync(HttpMethod.Get, $"{root}/Post/{post}/comments", side.Author)).Text, Does.Contain(comment));

        // 本校改删：他人 403，作者修改后重新待审，审核员可删除。
        Assert.That((await host.SendAsync(HttpMethod.Put, $"{root}/Post/{post}", side.Other, new { title = "x", content = "x" })).Status, Is.EqualTo(403));
        Assert.That((await host.SendAsync(HttpMethod.Delete, $"{root}/Post/{post}", side.Other)).Status, Is.EqualTo(403));
        Assert.That((await host.SendAsync(HttpMethod.Post, $"{root}/Post", side.Author, new { title = "x", content = "x", images = new[] { "/uploads/x.png" } })).Status, Is.EqualTo(400));
        var second = (await host.SendAsync(HttpMethod.Post, $"{root}/Post", side.Author, new { title = "to delete", content = "c" })).Json!["data"]!["id"]!.GetValue<string>();
        Assert.That((await host.SendAsync(HttpMethod.Put, $"{root}/Post/{second}", side.Author, new { title = "edited", content = "c" })).Status, Is.EqualTo(200));
        Assert.That((await host.SendAsync(HttpMethod.Delete, $"{root}/Post/{second}", side.Moderator)).Status, Is.EqualTo(200));
        Assert.That(await database.CountAsync($"SELECT COUNT(*) FROM \"posts\" WHERE \"Id\" = '{second}'"), Is.Zero);

        // 两次发帖、一次改帖与两条评论各产生一个待审事件；三次管理操作各有一条审计，且全部归属本校。
        Assert.That(await EventsAsync(), Is.EqualTo(events + 5));
        Assert.That(await database.QueryAsync($"SELECT DISTINCT \"SchoolId\", \"ActorMemberId\" FROM \"audit_events\" WHERE \"TargetId\" IN ('{post}', '{second}', '{comment}')"),
            Is.EqualTo(new[] { $"{side.SchoolId} | {side.Moderator.MemberId}" }));
        for (var i = 0; i < 5; i++)
            await foreach (var message in host.ReviewQueue.DequeueAllAsync(CancellationToken.None))
            {
                Assert.That(message.SchoolId, Is.EqualTo(side.SchoolId));
                break;
            }

        return (post, comment);

        Task<long> EventsAsync() => database.CountAsync($"SELECT COUNT(*) FROM \"school_events\" WHERE \"SchoolId\" = '{side.SchoolId}' AND \"Type\" LIKE '%.review_requested'");
    }

    private static async Task<List<string>> SnapshotAsync(SchoolDatabase database)
    {
        var rows = new List<string>();
        foreach (var table in new[] { "posts", "comments", "post_tags", "notifications", "reports", "school_events", "audit_events", "PostModelUserModel", "school_members" })
            rows.AddRange((await database.QueryAsync($"SELECT * FROM \"{table}\"")).Select(r => table + ": " + r).Order(StringComparer.Ordinal));
        return rows;
    }

    [Test]
    public async Task V09_QueryPlans_AndSyntheticBenchmark_AreRecorded()
    {
        const int perSchool = 5000;
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(database);
        foreach (var (school, author) in new[] { (DualSchoolDatabase.A, A.Author.MemberId!), (DualSchoolDatabase.B, B.Author.MemberId!) })
        {
            await using var context = database.Bound(school);
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (var i = 0; i < perSchool; i++)
                context.Posts.Add(new PostModel
                {
                    Id = $"bench-{school.Slug}-{i:D5}", Title = $"bench {i}", Content = "synthetic", UserId = author,
                    IsReview = i % 10 != 0, CreatedAt = start.AddMinutes(i), UpdatedAt = start.AddMinutes(i)
                });
            await context.SaveChangesAsync();
        }

        await database.ExecuteAsync("ANALYZE");
        await using var host = await SchoolTestHost.StartAsync(database);
        var plans = new Dictionary<string, string>();
        foreach (var (name, path, marker) in new[]
                 {
                     ("list", "/v2/s/pilot-b/Post?page=1&pageSize=20", "ORDER BY"),
                     ("count", "/v2/s/pilot-b/Post?page=1&pageSize=20", "COUNT("),
                     ("detail", "/v2/s/pilot-b/Post/bench-pilot-b-00001", "LIMIT"),
                     ("watch-update", "/v2/s/pilot-b/Post/bench-pilot-b-00001", "SET \"Watch\"")
                 })
        {
            host.Sql.Raw.Clear();
            Assert.That((await host.SendAsync(HttpMethod.Get, path, B.Author)).Status, Is.EqualTo(200));
            var command = host.Sql.Raw.First(c => c.Text.Contains(marker, StringComparison.OrdinalIgnoreCase) && c.Text.Contains("posts"));
            Assert.That(command.Text, Does.Contain("SchoolId"));
            Assert.That(command.Parameters.Select(p => p.Value), Does.Contain(DualSchoolFixtureFactory.SchoolBId));
            plans[name] = await ExplainAsync(database, command);
            TestContext.Out.WriteLine($"### {provider} {name}\n{command.Text}\n-- plan\n{plans[name]}\n");
        }

        // PostgreSQL 直接按学校优先索引取页。SQLite 不能把裸布尔条件用作索引等值，只按 SchoolId 定位后排序，属已知取舍。
        Assert.That(plans["list"], provider == Provider.Postgres
            ? Does.Contain("IX_posts_SchoolId_IsReview_CreatedAt_Id").And.Not.Contain("Seq Scan on posts")
            : Does.Contain("SEARCH p USING INDEX IX_posts_SchoolId"));
        Assert.That(plans["detail"], Does.Not.Match(@"Seq Scan on posts|SCAN p\b"));

        foreach (var (name, method, path, body) in new (string, HttpMethod, string, object?)[]
                 {
                     ("list-20", HttpMethod.Get, "/v2/s/pilot-b/Post?page=1&pageSize=20", null),
                     ("list-20-page-100", HttpMethod.Get, "/v2/s/pilot-b/Post?page=100&pageSize=20", null),
                     ("detail", HttpMethod.Get, "/v2/s/pilot-b/Post/bench-pilot-b-00001", null),
                     ("create", HttpMethod.Post, "/v2/s/pilot-b/Post", new { title = "bench", content = "c" })
                 })
        {
            var samples = new List<double>();
            for (var i = 0; i < 120; i++)
            {
                var watch = Stopwatch.GetTimestamp();
                var response = await host.SendAsync(method, path, B.Author, body);
                samples.Add(Stopwatch.GetElapsedTime(watch).TotalMilliseconds);
                Assert.That(response.Status, Is.EqualTo(200), response.Text);
            }

            var measured = samples.Skip(20).Order().ToList();
            TestContext.Out.WriteLine($"BENCHMARK {provider} {name}: n={measured.Count} p50={measured[50]:F2}ms p95={measured[95]:F2}ms max={measured[^1]:F2}ms (synthetic, {perSchool} posts per school, sequential loopback)");
        }
    }

    /// <summary>对应用实际发出的语句（含参数）执行 EXPLAIN；在回滚事务内运行，不改变数据。</summary>
    private static async Task<string> ExplainAsync(SchoolDatabase database, (string Text, (string Name, object? Value)[] Parameters) captured)
    {
        await using var connection = await database.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = (database.Provider == Provider.Postgres ? "EXPLAIN (ANALYZE, BUFFERS) " : "EXPLAIN QUERY PLAN ") + captured.Text;
        foreach (var (name, value) in captured.Parameters)
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, value ?? DBNull.Value);
            command.Parameters.Add(parameter);
        }

        var lines = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) lines.Add(reader.GetValue(reader.FieldCount - 1).ToString()!);
        await transaction.RollbackAsync();
        return string.Join('\n', lines);
    }
}
