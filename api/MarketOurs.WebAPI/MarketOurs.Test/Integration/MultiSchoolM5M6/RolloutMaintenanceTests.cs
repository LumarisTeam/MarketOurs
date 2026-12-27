using System.Reflection;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.WebAPI.Schools.Rollout;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketOurs.Test.Integration.MultiSchoolM5M6;

/// <summary>数据层维护入口：只回退本次运行创建的合成工作副本，其余目标在改动结构之前拒绝。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class RolloutMaintenanceTests(Provider provider) : IntegrationTestBase
{
    private const string Run = "synthetic-run";
    private const string Legacy = SchoolSchema.LegacyBaselineMigration;
    private readonly string _token = Guid.NewGuid().ToString("N");
    private readonly List<string> _databases = [];
    private SchoolDatabase _source = null!;
    private string _directory = null!;

    protected override bool RequireIntegrationGate => true;

    [SetUp]
    public async Task CreateSource()
    {
        _directory = Directory.CreateTempSubdirectory("marketours-m5m6-maintenance-").FullName;
        _source = await SchoolDatabase.CreateLegacyAsync(provider);
        await SchoolSchema.ExpandAsync(_source.Options);
    }

    [TearDown]
    public async Task Clean()
    {
        foreach (var name in _databases) await AdministerAsync($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
        if (_source != null) await _source.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    private static async Task AdministerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(TestAssemblySetup.DbConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private string Name(string purpose) => provider == Provider.Sqlite ? $"work-{_token}-{purpose}.db" : $"work_{_token}_{purpose}";

    private async Task<RolloutDatabase> CopyAsync(string name, bool identified = true)
    {
        RolloutDatabase copy;
        if (provider == Provider.Sqlite)
        {
            SqliteConnection.ClearAllPools();
            var file = Path.Combine(_directory, name);
            File.Copy(new SqliteConnectionStringBuilder(_source.ConnectionString).DataSource, file);
            copy = RolloutDatabase.Sqlite(file, false);
        }
        else
        {
            await CommandTarget.StopInstancesAsync(_source);
            await AdministerAsync($"CREATE DATABASE \"{name}\" TEMPLATE \"{new NpgsqlConnectionStringBuilder(_source.ConnectionString).Database}\"");
            _databases.Add(name);
            copy = RolloutDatabase.Postgres(new NpgsqlConnectionStringBuilder(_source.ConnectionString) { Database = name }.ConnectionString, false);
        }

        if (identified)
            await copy.ExecuteAsync($"CREATE TABLE \"{OfflineRolloutMaintenance.MarkerTable}\" (\"Token\" TEXT NOT NULL); INSERT INTO \"{OfflineRolloutMaintenance.MarkerTable}\" VALUES ('{_token}'); " +
                                    $"CREATE TABLE \"{OfflineRolloutMaintenance.WorkCopyTable}\" (\"Name\" TEXT NOT NULL, \"Run\" TEXT NOT NULL); INSERT INTO \"{OfflineRolloutMaintenance.WorkCopyTable}\" VALUES ('{name}', '{Run}')");
        return copy;
    }

    private async Task RefusedAsync(RolloutDatabase target, string reason, string migration = Legacy, string? token = null, string run = Run)
    {
        var before = await target.AppliedMigrationsAsync();
        Refused(target.Options, reason, migration, token, run);
        Assert.That(await target.AppliedMigrationsAsync(), Is.EqualTo(before), "a refusal changes nothing");
    }

    private void Refused(DbContextOptions<MarketContext> options, string reason, string migration = Legacy, string? token = null, string run = Run) =>
        Assert.That(Assert.ThrowsAsync<RolloutMaintenanceRefusedException>(() => OfflineRolloutMaintenance.RollbackWorkCopyAsync(options, token ?? _token, run, migration))!.Message, Does.Contain(reason));

    [Test]
    public async Task Rollback_RestoresTheLegacySchema_OfThisRunsCopyOnly()
    {
        var columns = await _source.LegacyColumnsAsync();
        foreach (var names in columns.Values) names.RemoveAll(c => c is "SchoolId" or "NormalizedName" or "ReporterMemberId" or "ReviewerMemberId");
        var expected = await _source.DumpAsync(columns);
        var copy = await CopyAsync(Name("before_backfill"));
        await OfflineRolloutMaintenance.RollbackWorkCopyAsync(copy.Options, _token, Run, Legacy);
        Assert.That(await copy.AppliedMigrationsAsync(), Has.Count.EqualTo(24).And.One.EqualTo(Legacy));
        Assert.That(await copy.TablesAsync(), Does.Not.Contain("schools").And.Contain("posts"));
        foreach (var (table, rows) in expected) Assert.That(await copy.CountAsync($"SELECT COUNT(*) FROM \"{table}\""), Is.EqualTo(rows.Count), table);
        Assert.That(SchoolDatabase.Difference(expected, await _source.DumpAsync(columns)), Is.Empty);
        Assert.That(await _source.CountAsync("SELECT COUNT(*) FROM \"__EFMigrationsHistory\""), Is.EqualTo(25), "the source is untouched");
        await RefusedAsync(copy, "不在当前结构之前");
    }

    [Test]
    public async Task Rollback_Refuses_SourcesBackupsAndCopiesWithoutTheRightIdentity()
    {
        Refused(_source.Options, "名称");
        await RefusedAsync(await CopyAsync(provider == Provider.Sqlite ? $"rehearsal-{_token}.db" : "rehearsal_" + _token), "名称");
        await RefusedAsync(await CopyAsync(Name("backup")), "不允许回退");
        await RefusedAsync(await CopyAsync(Name("during_backfill"), identified: false), "缺少合成标记");

        var copy = await CopyAsync(Name("before_backfill"));
        await RefusedAsync(copy, "名称", token: Guid.NewGuid().ToString("N"));
        foreach (var run in new[] { "another-run", "" }) await RefusedAsync(copy, "不是本次运行", run: run);
        // 未列入的、其他用途的、更新的、不存在的迁移以及 EF 的“全部回退”。
        foreach (var migration in new[] { SchoolSchema.ExpansionMigration, SchoolSchema.TightenMigration, SchoolSchema.BusinessMigration, "unknown", Migration0 })
            await RefusedAsync(copy, "不允许回退", migration);
        await RefusedAsync(await CopyAsync(Name("work")), "不在当前结构之前", SchoolSchema.TightenMigration);

        foreach (var (change, restore, reason) in new[]
                 {
                     ($"UPDATE \"{OfflineRolloutMaintenance.MarkerTable}\" SET \"Token\" = 'x'", $"UPDATE \"{OfflineRolloutMaintenance.MarkerTable}\" SET \"Token\" = '{_token}'", "合成标记"),
                     ($"UPDATE \"{OfflineRolloutMaintenance.WorkCopyTable}\" SET \"Name\" = 'x'", $"UPDATE \"{OfflineRolloutMaintenance.WorkCopyTable}\" SET \"Name\" = '{copy.Name}'", "不是本次运行"),
                     ($"INSERT INTO \"{OfflineRolloutMaintenance.WorkCopyTable}\" VALUES ('x', 'x')", $"DELETE FROM \"{OfflineRolloutMaintenance.WorkCopyTable}\" WHERE \"Name\" = 'x'", "不是本次运行"),
                     ($"DROP TABLE \"{OfflineRolloutMaintenance.WorkCopyTable}\"", "SELECT 1", "副本身份")
                 })
        {
            await copy.ExecuteAsync(change);
            await RefusedAsync(copy, reason);
            await copy.ExecuteAsync(restore);
        }
    }

    private const string Migration0 = "0";

    [Test]
    public async Task Rollback_Refuses_PathsAndServersThatAreNotLocalAndTemporary()
    {
        var copy = await CopyAsync(Name("before_backfill"));
        if (provider == Provider.Sqlite)
        {
            var outside = new DbContextOptionsBuilder<MarketContext>();
            // 路径检查先于任何文件访问；该文件不存在，也不会被创建。
            var missing = Path.Combine(TestContext.CurrentContext.TestDirectory, copy.Name);
            Refused(outside.UseSqlite("Data Source=" + missing).Options, "临时目录");
            Assert.That(File.Exists(missing), Is.False);
            Refused(new DbContextOptionsBuilder<MarketContext>().UseSqlite("Data Source=" + copy.Name).Options, "临时目录");
            Refused(new DbContextOptionsBuilder<MarketContext>().UseSqlite("Data Source=" + Path.Combine(_directory, "..", Path.GetFileName(_directory), copy.Name)).Options, "临时目录");
            Refused(new DbContextOptionsBuilder<MarketContext>().UseSqlite("Data Source=" + Path.Combine(_directory, "absent", copy.Name)).Options, "不存在");
            var linked = Directory.CreateDirectory(Path.Combine(_directory, "linked")).FullName;
            File.CreateSymbolicLink(Path.Combine(linked, copy.Name), copy.SqliteFile);
            Directory.CreateSymbolicLink(Path.Combine(_directory, "alias"), _directory);
            foreach (var file in new[] { Path.Combine(linked, copy.Name), Path.Combine(_directory, "alias", copy.Name) })
                Refused(RolloutDatabase.Sqlite(file, false).Options, "符号链接");
        }
        else
        {
            // 均在建立连接之前拒绝，不产生网络访问。
            foreach (var (host, port, reason) in new[]
                     {
                         ("db.example.invalid", 50000, "回环"), ("203.0.113.9", 50000, "回环"), ("127.0.0.1,db.example.invalid", 50000, "回环"), ("/tmp", 50000, "回环"),
                         ("127.0.0.1", 5432, "随机"), ("localhost", 15432, "随机")
                     })
                Refused(RolloutDatabase.Postgres(new NpgsqlConnectionStringBuilder(_source.ConnectionString) { Host = host, Port = port, Database = copy.Name }.ConnectionString, false).Options, reason);
        }

        Assert.That(await copy.AppliedMigrationsAsync(), Has.Count.EqualTo(25));
        await OfflineRolloutMaintenance.RollbackWorkCopyAsync(copy.Options, _token, Run, Legacy);
    }

    [Test]
    public async Task Rollback_WithASecondSchool_IsRefusedByTheMigrationItself()
    {
        var run = new SchoolBackfillOptions("maintenance");
        await _source.Backfill().RunAsync(run);
        Assert.That((await _source.Backfill().ReconcileAsync(run)).Passed, Is.True);
        await SchoolSchema.TightenAsync(_source.Options);
        await using (var platform = _source.Platform())
        {
            platform.Schools.Add(new SchoolModel { Id = "sch_synthetic_second", Name = "第二校", Slug = "second" });
            await platform.SaveChangesAsync();
        }

        var copy = await CopyAsync(Name("work"));
        var error = Assert.CatchAsync(() => OfflineRolloutMaintenance.RollbackWorkCopyAsync(copy.Options, _token, Run, SchoolSchema.TightenMigration))!;
        Assert.That(error, Is.Not.InstanceOf<RolloutMaintenanceRefusedException>());
        Assert.That(await copy.CountAsync("SELECT COUNT(*) FROM \"schools\""), Is.EqualTo(2));
    }

    [Test]
    public void Metadata_NeedsNoDatabase_AndNothingExposesASession()
    {
        var options = provider == Provider.Sqlite
            ? new DbContextOptionsBuilder<MarketContext>().UseSqlite("Data Source=" + Path.Combine(_directory, "never-created.db")).Options
            : RolloutDatabase.Postgres("Host=db.example.invalid;Port=50000;Database=none", false).Options;
        Assert.That(OfflineRolloutMaintenance.KnownMigrations(options), Has.Count.EqualTo(28).And.One.EqualTo(Legacy));
        Assert.That(OfflineRolloutMaintenance.ModelTables(options), Is.SupersetOf(new[] { "users", "posts", "schools", "school_members", "attachment_references", "school_events" }));
        Assert.That(Directory.GetFiles(_directory), Is.Empty);

        var methods = typeof(OfflineRolloutMaintenance).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.That(methods.ToDictionary(m => m.Name, m => m.ReturnType), Is.EquivalentTo(new Dictionary<string, Type>
        {
            ["KnownMigrations"] = typeof(IReadOnlyList<string>), ["ModelTables"] = typeof(IReadOnlySet<string>), ["RollbackWorkCopyAsync"] = typeof(Task)
        }));
    }
}
