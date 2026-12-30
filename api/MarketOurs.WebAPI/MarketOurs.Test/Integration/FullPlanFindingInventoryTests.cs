using System.Reflection;
using System.Text.RegularExpressions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Images;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.Test.MultiSchool.LegacyV24;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;
using Testcontainers.PostgreSql;
using LegacyComment = MarketOurs.Test.MultiSchool.LegacyV24.CommentModel;
using LegacyPost = MarketOurs.Test.MultiSchool.LegacyV24.PostModel;
using LegacyUser = MarketOurs.Test.MultiSchool.LegacyV24.UserModel;
using UserModel = MarketOurs.Data.DataModels.UserModel;

namespace MarketOurs.Test.Integration;

/// <summary>迁移、缓存键与开发 compose 的盘点核对；只读仓库文件与临时容器。</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class FullPlanFindingInventoryTests : IntegrationTestBase
{
    /// <summary>M0 冻结的旧迁移数量；多校迁移单独列名核对，不改变旧基线。</summary>
    private const int EffectiveMigrations = 24;

    private static readonly string[] MultiSchoolMigrations = [SchoolSchema.ExpansionMigration, SchoolSchema.TightenMigration, SchoolSchema.AccountsMigration, SchoolSchema.BusinessMigration, SchoolSchema.JoinRequestsMigration];

    /// <summary>已登记的失效迁移：无 Designer、无 [Migration]/[DbContext]，EF 从不执行。禁止补标注。</summary>
    private static readonly string[] RegisteredInertMigrations = ["AddParadeDBSearch"];

    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task FullPlanFinding11_MigrationClassesVersusEf_DifferenceIsExactlyTheRegisteredException()
    {
        await using var context = CreateContext();
        var discovered = context.GetService<IMigrationsAssembly>().Migrations.Values.Select(t => t.AsType()).ToHashSet();
        var inert = typeof(MarketContext).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false } && t.IsSubclassOf(typeof(Migration)) && !discovered.Contains(t))
            .ToList();
        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToList();
        var baseline = Baseline();
        Assert.Multiple(() =>
        {
            Assert.That(inert.Select(t => t.Name), Is.EquivalentTo(RegisteredInertMigrations));
            Assert.That(inert.All(t => t.GetCustomAttribute<MigrationAttribute>() == null), Is.True);
            Assert.That(discovered, Has.Count.EqualTo(EffectiveMigrations + MultiSchoolMigrations.Length));
            Assert.That(applied, Has.Count.EqualTo(EffectiveMigrations + MultiSchoolMigrations.Length));
            Assert.That(applied.Take(EffectiveMigrations).Last(), Is.EqualTo(SchoolSchema.LegacyBaselineMigration));
            Assert.That(applied.Skip(EffectiveMigrations), Is.EqualTo(MultiSchoolMigrations));
            Assert.That(baseline, Does.Contain($"{EffectiveMigrations} 个有效迁移"));
            Assert.That(baseline, Does.Contain("20260405000000_AddParadeDBSearch.cs"));
            Assert.That(baseline, Does.Not.Contain("25 个迁移").And.Not.Contain("25 个已提交迁移"));
        });
    }

    [Test]
    public void FullPlanFinding11_BaselineClassifiesEveryCacheKeyAndLock()
    {
        var baseline = Baseline();
        // 每一项都必须出现在 7.2 的表格行中，且该行带有加粗的分类。
        var rows = baseline.Split('\n').Where(l => l.StartsWith("| `") && l.Contains("**")).ToList();
        string[] required =
        [
            "post_mem_", "post_dist_", "hot_posts_mem_", "hot_posts_dist_", "post_comments_", ":watch", "comment_mem_",
            "comment_dist_", ":likes", ":dislikes", ":following", "follow_stats", "upload_key:", "upload_pending", "upload_cleaned",
            "access_token:", "refresh_token:", "verify_token:", "reset_token:", "pre_reg_data:", "reg_code:", "login_code:",
            "lucky_verify_proof:", "lucky_verify:", "captcha_challenge:", "captcha_token:", "ip_blacklist", "ratelimit:",
            "lock:like:", "lock:follow:", "lock:block:", ":known-empty", ":recovery-gate", ":lock`", "ai_sensitive_word_filter",
            "post_tags_active", "post_tags_all", "ratelimit:{policy}:sw:{identifier}:seq"
        ];
        Assert.That(required.Where(key => !rows.Any(r => r.Contains(key))), Is.Empty);

        // 源码中的键构造函数全部已登记，防止以后新增键而漏登记。
        var source = File.ReadAllText(Path.Combine(Backend(), "MarketOurs.DataAPI", "Configs", "CacheKeys.cs"));
        var literals = Regex.Matches(source, "=>\\s*\\$?\"([^\"]+)\"").Select(m => Regex.Replace(m.Groups[1].Value, @"\{[^}]*\}", "§"));
        var normalized = rows.Select(r => Regex.Replace(r, @"\{[^}]*\}", "§")).ToList();
        Assert.That(literals.Where(l => !normalized.Any(r => r.Contains(l))), Is.Empty);
    }

    [Test]
    public async Task FullPlanFinding07_HistoricalCrossPostReplies_AreListedByReadOnlyQuery()
    {
        var sql = await File.ReadAllTextAsync(Path.Combine(Repository(), "docs", "multi-school", "cross-post-replies.sql"));
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        // 收紧后的结构已在数据库层拒绝跨帖回复，历史脏数据只可能存在于旧结构，因此在独立的旧版库中构造。
        await using var legacy = await LegacyPostgresDatabase.CreateAsync();
        var user = new LegacyUser { Id = Guid.NewGuid().ToString("N"), Name = "s", Password = "x" };
        await using (var context = legacy.CreateContext())
        {
            context.Add(user);
            context.Add(new LegacyPost { Id = ids[0], Title = "s", Content = "s", UserId = user.Id });
            context.Add(new LegacyPost { Id = ids[1], Title = "s", Content = "s", UserId = user.Id });
            context.Add(new LegacyComment { Id = ids[2], Content = "parent", PostId = ids[0], UserId = user.Id });
            context.Add(new LegacyComment { Id = ids[3], Content = "same", PostId = ids[0], ParentCommentId = ids[2], UserId = user.Id });
            context.Add(new LegacyComment { Id = ids[4], Content = "cross", PostId = ids[1], ParentCommentId = ids[2], UserId = user.Id });
            await context.SaveChangesAsync();
        }

        await using var connection = new NpgsqlConnection(legacy.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            await readOnly.ExecuteNonQueryAsync();
        var found = new List<string>();
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) found.Add(reader.GetString(0));
        Assert.That(found.Intersect(ids), Is.EqualTo(new[] { ids[4] }));
    }

    /// <summary>
    /// 只证明 compose 的 postgres 镜像 + 命名卷：空卷可应用全部迁移、重建容器后数据仍在。
    /// 不代表完整 compose 全栈启动（API/Mailpit/Prometheus/Grafana 镜像本机缺失）。
    /// </summary>
    [Test]
    public async Task FullPlanFinding10_ComposePostgresService_EmptyNamedVolumeMigratesAndPersists()
    {
        var compose = await File.ReadAllTextAsync(Path.Combine(Backend(), "compose.yaml"));
        var service = Regex.Match(compose, @"(?ms)^  postgres:\r?\n(.*?)(?=^  \S|^\S)").Groups[1].Value;
        var image = Regex.Match(service, @"(?m)^    image: (\S+)").Groups[1].Value;
        var mount = Regex.Match(service, @"(?m)^      - postgres_data:(\S+)").Groups[1].Value;
        var volumes = compose[compose.LastIndexOf("\nvolumes:", StringComparison.Ordinal)..];
        Assert.That(volumes, Does.Match(@"(?m)^  postgres_data:"), "named volume must be declared");
        Assert.That(image, Is.EqualTo("paradedb/paradedb@sha256:5b4acb9de782433c2c990d2285dcc66db7bf85a1f3b2bc2025ac4660408193e3"));

        await using var volume = new VolumeBuilder().WithName("marketours-fullplan-" + Guid.NewGuid().ToString("N")).Build();
        await volume.CreateAsync();
        await using (var fresh = Container())
        {
            await fresh.StartAsync();
            await using var context = Connect(fresh);
            await context.Database.MigrateAsync();
            context.Add(new UserModel { Id = "synthetic-persisted", Name = "s", Password = "x" });
            await context.SaveChangesAsync();
            Assert.That((await context.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(EffectiveMigrations + MultiSchoolMigrations.Length));
            // 数据目录必须真的位于命名卷挂载点之下，且耐久性设置与 compose（服务器默认值）一致。
            Assert.That(await Show(context, "data_directory"), Does.StartWith(mount + "/"));
            Assert.That(await Show(context, "fsync"), Is.EqualTo("on"));
            Assert.That(await Show(context, "synchronous_commit"), Is.EqualTo("on"));
            await fresh.StopAsync(); // 与 docker compose down 相同：先发送停止信号再移除容器
        }

        await using var recreated = Container();
        await recreated.StartAsync();
        await using var again = Connect(recreated);
        Assert.That((await again.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(EffectiveMigrations + MultiSchoolMigrations.Length));
        Assert.That(await again.Users.AnyAsync(u => u.Id == "synthetic-persisted"), Is.True);

        PostgreSqlContainer Container() => new PostgreSqlBuilder(image)
            .WithImagePullPolicy(PullPolicy.Never)
            .WithUsername("postgres").WithPassword("postgres").WithDatabase("marketours")
            .WithVolumeMount(volume, mount)
            // Testcontainers 默认关闭 fsync/synchronous_commit，强制移除容器会丢失最近的提交；compose 不这样做。
            .WithCommand("-c", "fsync=on", "-c", "full_page_writes=on", "-c", "synchronous_commit=on")
            .Build();

        static async Task<string> Show(MarketContext context, string setting) =>
            await context.Database.SqlQueryRaw<string>($"SELECT current_setting('{setting}') AS \"Value\"").SingleAsync();

        static MarketContext Connect(PostgreSqlContainer container) => new MarketContext(new DbContextOptionsBuilder<MarketContext>()
            .UseNpgsql(container.GetConnectionString(), o => o.UseParadeDb()).Options).Bind(SchoolContext.LegacyXauat);
    }

    private static string Baseline() =>
        File.ReadAllText(Path.Combine(Repository(), "docs", "multi-school", "baseline.md"));

    private static string Backend() => Path.Combine(Repository(), "api", "MarketOurs.WebAPI");

    private static string Repository()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "docs", "multi-school")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("repository root");
    }
}
