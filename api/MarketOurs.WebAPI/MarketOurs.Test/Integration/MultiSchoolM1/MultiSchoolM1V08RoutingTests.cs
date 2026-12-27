using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.MultiSchool;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>V08：学校只由路由决定；伪造的学校、作者、角色与缺校请求不生效；结构不符时拒绝就绪。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM1V08RoutingTests(Provider provider) : IntegrationTestBase
{
    private const string A1 = DualSchoolFixtureFactory.A1LegacyId;

    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task V08_SchoolComesOnlyFromTheRoute_AndAuthorOnlyFromTheMember()
    {
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(database);
        await using (var platform = database.Platform())
        {
            platform.Schools.AddRange(
                new SchoolModel { Id = "s-draft", Slug = "draft-c", Name = "C" },
                new SchoolModel { Id = "s-suspended", Slug = "suspended-d", Name = "D", Status = SchoolStatus.Suspended },
                new SchoolModel { Id = "s-archived", Slug = "archived-e", Name = "E", Status = SchoolStatus.Archived });
            await platform.SaveChangesAsync();
        }

        await using var host = await SchoolTestHost.StartAsync(database);
        var member = TestIdentity.A(A1);

        // 未知、未开放或缺少学校：不回退到 xauat。
        foreach (var path in new[] { "/v2/s/unknown/Post", "/v2/s/draft-c/Post", "/v2/s/archived-e/Post", $"/v2/s/{XauatSchool.Id}/Post", "/v2/s//Post", "/v2/s/Post", "/v2/Post", "/v2/s/XAUAT/Post/fx-a-post-1" })
        {
            var (status, _, text) = await host.SendAsync(HttpMethod.Get, path, member, null, ("X-School", "xauat"), ("X-School-Id", XauatSchool.Id));
            Assert.That(status, Is.EqualTo(404), path);
            Assert.That(text, Does.Not.Contain("fx-a-post"), path);
        }

        Assert.That((await host.SendAsync(HttpMethod.Get, "/v2/s/suspended-d/Post", member)).Status, Is.EqualTo(403));
        Assert.That((await host.SendAsync(HttpMethod.Post, "/v2/s/unknown/Post", member, new { title = "t", content = "c" })).Status, Is.EqualTo(404));

        // 请求体、查询与 Header 中的学校、作者、审核状态全部无效。
        var forged = new { title = "forged", content = "c", schoolId = XauatSchool.Id, slug = "xauat", userId = A1, memberId = A1, isReview = true, likes = 99 };
        var created = await host.SendAsync(HttpMethod.Post, $"/v2/s/pilot-b/Post?slug=xauat&schoolId={XauatSchool.Id}", TestIdentity.B("1"), forged,
            ("X-School", "xauat"), ("X-School-Id", XauatSchool.Id));
        Assert.That(created.Status, Is.EqualTo(200), created.Text);
        var id = created.Json!["data"]!["id"]!.GetValue<string>();
        Assert.That(await database.QueryAsync($"SELECT \"SchoolId\", \"UserId\", \"Likes\" FROM \"posts\" WHERE \"Id\" = '{id}' AND NOT \"IsReview\""),
            Is.EqualTo(new[] { $"{DualSchoolFixtureFactory.SchoolBId} | {DualSchoolFixtureFactory.B1MemberId} | 0" }));

        // 身份声明以数据库为准：伪造角色、他人成员、外校、无校、停用身份都不能写入或审核。
        var before = await CountsAsync(database);
        var body = new { title = "x", content = "x" };
        foreach (var (identity, expected, why) in new (TestIdentity?, int, string)[]
                 {
                     (null, 401, "guest"),
                     (new TestIdentity(A1), 401, "legacy token without a school"),
                     (new TestIdentity(A1, DualSchoolFixtureFactory.SchoolBId, DualSchoolFixtureFactory.B1MemberId), 401, "another account's member"),
                     (new TestIdentity(A1, DualSchoolFixtureFactory.SchoolBId, A1), 401, "member id of another school"),
                     (member, 403, "foreign member"),
                     (TestIdentity.B("left"), 401, "left member"),
                     (TestIdentity.B("suspended"), 401, "suspended member"),
                     (new TestIdentity("acct-platform-only-admin", null, null, "Admin"), 401, "platform-only account"),
                     (new TestIdentity(A1, XauatSchool.Id, A1, "SchoolAdmin"), 403, "forged admin role from another school")
                 })
        {
            Assert.That((await host.SendAsync(HttpMethod.Post, "/v2/s/pilot-b/Post", identity, body)).Status, Is.EqualTo(expected), why);
            Assert.That((await host.SendAsync(HttpMethod.Put, "/v2/s/pilot-b/Post/fx-b-post-pending/review", identity, new { approved = true })).Status, Is.EqualTo(expected), why);
        }

        var forgedRole = TestIdentity.B("1") with { Role = "SchoolAdmin" };
        Assert.That((await host.SendAsync(HttpMethod.Put, "/v2/s/pilot-b/Post/fx-b-post-pending/review", forgedRole, new { approved = true })).Status, Is.EqualTo(403));
        Assert.That((await host.SendAsync(HttpMethod.Get, "/v2/s/pilot-b/Post/pending", forgedRole)).Status, Is.EqualTo(403));
        Assert.That(await CountsAsync(database), Is.EqualTo(before));

        // 撤权在下一次请求生效。
        await database.ExecuteAsync("UPDATE \"school_members\" SET \"Status\" = 'Suspended' WHERE \"Id\" = 'mbr-pilot-b-1'");
        Assert.That((await host.SendAsync(HttpMethod.Post, "/v2/s/pilot-b/Post", TestIdentity.B("1"), body)).Status, Is.EqualTo(401));
        await database.ExecuteAsync("UPDATE \"schools\" SET \"Status\" = 'Suspended' WHERE \"Slug\" = 'pilot-b'");
        Assert.That((await host.SendAsync(HttpMethod.Post, "/v2/s/pilot-b/Post", TestIdentity.B("2"), body)).Status, Is.EqualTo(403));
        Assert.That(await CountsAsync(database), Is.EqualTo(before));
    }

    [Test]
    public async Task V08_LegacyWhitelist_IsPinnedToXauat()
    {
        await using var database = await SchoolDatabase.CreateCurrentAsync(provider);
        await DualSchoolDatabase.SeedAsync(database, publicB: true);
        await using var host = await SchoolTestHost.StartAsync(database);

        var list = await host.SendAsync(HttpMethod.Get, "/Post?slug=pilot-b&schoolId=school-pilot-b", null, null, ("X-School", "pilot-b"));
        Assert.That(list.Status, Is.EqualTo(200), list.Text);
        Assert.That(list.Json!["data"]!["totalCount"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(list.Text, Does.Contain("fx-a-post-1").And.Not.Contain("fx-b-"));
        var own = await host.SendAsync(HttpMethod.Get, "/Post/fx-a-post-1");
        Assert.That(own.Status, Is.EqualTo(200), own.Text);
        Assert.That(own.Json!["data"]!["userId"]!.GetValue<string>(), Is.EqualTo(A1), "legacy userId keeps meaning the author");
        Assert.That((await host.SendAsync(HttpMethod.Get, "/Post/fx-b-post-1")).Status, Is.EqualTo(404));
        Assert.That((await host.SendAsync(HttpMethod.Get, "/Post/fx-b-post-1/comments")).Status, Is.EqualTo(404));

        // 旧入口写入归入 xauat，消息带有归属；B 校账号在旧入口等同于不存在。
        var post = await host.SendAsync(HttpMethod.Post, "/Post", new TestIdentity(A1), new { title = "legacy write", content = "c", userId = "forged", schoolId = "school-pilot-b" });
        Assert.That(post.Status, Is.EqualTo(200), post.Text);
        Assert.That(await database.QueryAsync("SELECT \"SchoolId\", \"UserId\" FROM \"posts\" WHERE \"Title\" = 'legacy write'"),
            Is.EqualTo(new[] { $"{XauatSchool.Id} | {A1}" }));
        await foreach (var message in host.ReviewQueue.DequeueAllAsync(CancellationToken.None))
        {
            Assert.That(message.SchoolId, Is.EqualTo(XauatSchool.Id));
            break;
        }

        var foreign = await host.SendAsync(HttpMethod.Post, "/Post", new TestIdentity(DualSchoolFixtureFactory.B1AccountId), new { title = "b", content = "c", userId = "x" });
        Assert.That(foreign.Status, Is.EqualTo(404), foreign.Text);

        // 每个控制器都有明确归类，新增控制器不会静默获得默认学校。
        var platform = new[] { typeof(CacheController), typeof(LogsController), typeof(IpBlacklistController) };
        var controllers = typeof(PostController).Assembly.GetTypes().Where(t => t is { IsAbstract: false } && t.IsSubclassOf(typeof(ControllerBase))).ToList();
        var routed = controllers.Where(t => t.IsDefined(typeof(SchoolRouteAttribute), false)).ToList();
        Assert.That(routed, Is.SupersetOf(new[] { typeof(SchoolPostController), typeof(SchoolCommentController) }));
        var unbound = controllers.Where(t => t.IsDefined(typeof(PlatformRouteAttribute), false)).ToList();
        Assert.That(routed.Intersect(unbound), Is.Empty);
        Assert.That(controllers.Except(routed).Except(unbound).Except(platform), Is.EquivalentTo(SchoolResolutionMiddleware.LegacyXauatControllers));
    }

    [Test]
    public async Task V08_Startup_RefusesReadiness_UnlessSchemaMatches()
    {
        await using (var empty = await SchoolDatabase.CreateEmptyAsync(provider))
        {
            Assert.That(await SchoolSchema.EnsureReadyAsync(new MarketContextPool(empty.Options)), Is.True);
            Assert.That(await SchoolSchema.EnsureReadyAsync(new MarketContextPool(empty.Options)), Is.False);
            await empty.ExecuteAsync("UPDATE \"schools\" SET \"Slug\" = 'renamed'");
            Assert.ThrowsAsync<SchemaNotReadyException>(() => SchoolSchema.EnsureReadyAsync(new MarketContextPool(empty.Options)));
        }

        // 已有旧库：启动既不迁移也不就绪。
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        await RefusedAsync(24);
        await SchoolSchema.ExpandAsync(database.Options);
        await RefusedAsync(25);
        await SchoolSchema.ExpandAsync(database.Options);
        await RefusedAsync(25);

        var program = await File.ReadAllTextAsync(Path.Combine(FindBackend(), "MarketOurs.WebAPI", "Program.cs"));
        Assert.That(program, Does.Contain("await SchoolSchema.EnsureReadyAsync(").And.Not.Contain("MigrateAsync").And.Not.Contain("Migration error"));
        Assert.That(program.IndexOf("SchoolSchema.EnsureReadyAsync", StringComparison.Ordinal), Is.LessThan(program.IndexOf("app.Run();", StringComparison.Ordinal)));

        async Task RefusedAsync(int migrations)
        {
            var error = Assert.ThrowsAsync<SchemaNotReadyException>(() => SchoolSchema.EnsureReadyAsync(new MarketContextPool(database.Options)));
            Assert.That(error!.Message, Does.Contain(SchoolSchema.TightenMigration));
            await using var context = new MarketContext(database.Options);
            Assert.That((await context.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(migrations));
        }
    }

    [Test]
    public async Task V08_MigrationTool_IsExplicitStepwise_AndRequiresConfirmation()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        string name;
        string[] target;
        await using (var connection = await database.OpenAsync())
        {
            name = provider == Provider.Sqlite ? Path.GetFileName(connection.DataSource) : connection.Database;
            target = provider == Provider.Sqlite ? ["--sqlite", connection.DataSource] : ["--postgres-env", "MARKETOURS_TEST_MIGRATE_TARGET"];
        }

        Environment.SetEnvironmentVariable("MARKETOURS_TEST_MIGRATE_TARGET", database.ConnectionString);
        Assert.That((await Run("expand", "--confirm", "other.db")).Code, Is.EqualTo(1));
        Assert.That((await Run("expand")).Code, Is.EqualTo(1));
        Assert.That((await Run("drop", "--confirm", name)).Code, Is.EqualTo(1));
        Assert.That((await Run("expand", "--confirm", name)).Code, Is.Zero);
        var early = await Run("tighten", "--confirm", name);
        Assert.That(early.Code, Is.EqualTo(1));
        Assert.That(early.Output, Does.Contain("backfill has not been reconciled"));
        Assert.That((await Run("backfill", "--confirm", name, "--batch", "cli")).Code, Is.Zero);
        var unauthorized = await Run("reconcile", "--confirm", name, "--batch", "cli", "--platform-admins", "legacy-u-admin");
        Assert.That(unauthorized.Code, Is.EqualTo(2), "an expected platform grant that is absent blocks tightening");
        Assert.That((await Run("reconcile", "--confirm", name, "--batch", "cli")).Code, Is.Zero);
        Assert.That((await Run("tighten", "--confirm", name)).Code, Is.Zero);
        Assert.That(await SchoolSchema.EnsureReadyAsync(new MarketContextPool(database.Options)), Is.False);

        async Task<(int Code, string Output)> Run(params string[] args)
        {
            var output = new StringWriter();
            var code = await SchoolMigrateCommand.RunAsync([args[0], .. target, .. args[1..]], output);
            Assert.That(output.ToString(), Does.Not.Contain("Password"));
            return (code, output.ToString());
        }
    }

    private static async Task<List<string>> CountsAsync(SchoolDatabase database) => await database.QueryAsync(
        "SELECT (SELECT COUNT(*) FROM \"posts\"), (SELECT COUNT(*) FROM \"posts\" WHERE \"IsReview\"), (SELECT SUM(\"Watch\") FROM \"posts\"), " +
        "(SELECT COUNT(*) FROM \"comments\"), (SELECT COUNT(*) FROM \"school_events\"), (SELECT COUNT(*) FROM \"audit_events\")");

    private static string FindBackend()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "MarketOurs.DataAPI"))) root = root.Parent;
        return root.FullName;
    }
}
