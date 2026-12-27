using System.Text.Json.Nodes;
using MarketOurs.Data.Schools;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.WebAPI.Schools;
using MarketOurs.WebAPI.Schools.Rollout;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace MarketOurs.Test.Integration.MultiSchoolM5M6;

/// <summary>V35：可重复的合成演练、目标防护与回退判定。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM5M6V35RehearsalTests(Provider provider) : IntegrationTestBase
{
    protected override bool RequireIntegrationGate => true;

    /// <summary>合成旧库的独立副本，名称随机并带有与名称一致的标记。</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string? _directory;
        public required SchoolDatabase Legacy { get; init; }
        public required RolloutDatabase Database { get; init; }
        public required CommandTarget Target { get; init; }
        public string Directory { get; }

        private Fixture(string directory) => _directory = Directory = directory;

        public static async Task<Fixture> CreateAsync(Provider provider, string? marker = null, string? name = null, bool current = false)
        {
            var legacy = current ? await SchoolDatabase.CreateCurrentAsync(provider) : await SchoolDatabase.CreateLegacyAsync(provider);
            var token = Guid.NewGuid().ToString("N");
            var directory = System.IO.Directory.CreateTempSubdirectory("marketours-m5m6-rehearsal-").FullName;
            string connection;
            RolloutDatabase database;
            if (provider == Provider.Sqlite)
            {
                var file = Path.Combine(directory, name ?? $"rehearsal-{token}.db");
                SqliteConnection.ClearAllPools();
                File.Copy(new SqliteConnectionStringBuilder(legacy.ConnectionString).DataSource, file);
                database = RolloutDatabase.Sqlite(file, false);
                connection = $"Data Source={file}";
            }
            else
            {
                name ??= "rehearsal_" + token;
                await CommandTarget.StopInstancesAsync(legacy);
                await AdministerAsync($"CREATE DATABASE \"{name}\" TEMPLATE \"{new NpgsqlConnectionStringBuilder(legacy.ConnectionString).Database}\"");
                connection = new NpgsqlConnectionStringBuilder(legacy.ConnectionString) { Database = name }.ConnectionString;
                database = RolloutDatabase.Postgres(connection, false);
            }

            if (marker != "") await database.ExecuteAsync($"CREATE TABLE \"{RolloutDatabase.MarkerTable}\" (\"Token\" TEXT NOT NULL); INSERT INTO \"{RolloutDatabase.MarkerTable}\" VALUES ('{marker ?? token}')");
            return new Fixture(directory) { Legacy = legacy, Database = database, Target = new CommandTarget(provider, connection) };
        }

        public static async Task AdministerAsync(string sql)
        {
            await using var connection = new NpgsqlConnection(TestAssemblySetup.DbConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }

        public async ValueTask DisposeAsync()
        {
            Target.Dispose();
            if (!Database.IsSqlite) await AdministerAsync($"DROP DATABASE IF EXISTS \"{Database.Name}\" WITH (FORCE)");
            await Legacy.DisposeAsync();
            System.IO.Directory.Delete(_directory!, recursive: true);
        }
    }

    [Test]
    public async Task V35_FullRehearsal_CoversBothRollbackPaths_AndLeavesTheFixtureUntouched()
    {
        await using var fixture = await Fixture.CreateAsync(provider);
        var shas = new List<string>();
        for (var run = 0; run < 2; run++) // 同一副本可重复演练
        {
            var path = Path.Combine(fixture.Directory, $"report-{run}.json");
            var (code, output) = await fixture.Target.RolloutAsync(["rehearse"], "--report", path);
            Assert.That(code, Is.Zero, output);
            var text = await File.ReadAllTextAsync(path);
            var report = JsonNode.Parse(text)!;
            if (run == 0) TestContext.Out.WriteLine(text);
            var steps = report["steps"]!.AsArray();
            Assert.That(steps.Select(s => s!["name"]!.GetValue<string>()), Is.EqualTo(new[]
            {
                "backup-restore", "expand", "rollback-before-backfill", "tighten-before-reconcile-refused", "backfill-interrupted", "rollback-during-backfill", "backfill-resumed", "tighten",
                "attachment-manifest", "rollback-after-tighten-single-school", "draft-created", "draft-refuses-single-school-paths", "draft-initialized", "both-schools-write",
                "suspend-and-backup", "fault-detected", "dual-school-restore", "source-untouched"
            }));
            Assert.That(steps.All(s => s!["passed"]!.GetValue<bool>() && s["milliseconds"]!.GetValue<double>() > 0), Is.True, text);
            Assert.That((report["kind"]!.GetValue<string>(), report["passed"]!.GetValue<bool>(), report["attachmentReferences"]!.GetValue<int>()), Is.EqualTo(("SYNTHETIC_REHEARSAL", true, 6)));
            Assert.That(report["reconciliation"]!["passed"]!.GetValue<bool>(), Is.True);
            Assert.That(report["schoolRows"]!.AsObject(), Has.Count.EqualTo(2));
            Assert.That(report["notRun"]!.AsArray().Select(n => n!.GetValue<string>()), Is.All.StartsWith("PENDING_"));
            Assert.That(text, Does.Not.Contain("synth-a1@"), "the report holds no contact details");
            shas.Add(report["fixtureSha256"]!.GetValue<string>());
        }

        Assert.That(shas.Distinct().Count(), Is.EqualTo(1));
        // 工作副本全部删除，原副本仍停在旧结构。
        Assert.That(await fixture.Database.AppliedMigrationsAsync(), Has.Count.EqualTo(24));
        if (provider == Provider.Sqlite) Assert.That(Directory.GetFiles(fixture.Directory).Select(Path.GetFileName), Is.EquivalentTo(new[] { fixture.Database.Name, "report-0.json", "report-1.json" }));
        else Assert.That(await fixture.Database.CountAsync("SELECT COUNT(*) FROM pg_database WHERE datname LIKE 'work\\_%'"), Is.Zero);
        Assert.That((await fixture.Target.RolloutAsync(["rehearse"], "--report", Path.Combine(fixture.Directory, "report-0.json"))).Code, Is.EqualTo(1), "never overwrites a report");
    }

    [Test]
    public async Task V35_Rehearsal_RefusesAnythingThatIsNotAMarkedTemporaryCopy()
    {
        var suffix = Guid.NewGuid().ToString("N");
        foreach (var (marker, name, current) in new (string?, string?, bool)[]
                 {
                     ("", null, false), ("0123", null, false), (suffix, provider == Provider.Sqlite ? "Data.db" : "marketours_" + suffix, false), (null, null, true)
                 })
        {
            await using var fixture = await Fixture.CreateAsync(provider, marker, name, current);
            var before = await fixture.Database.AppliedMigrationsAsync();
            var report = Path.Combine(fixture.Directory, "report.json");
            var (code, output) = await fixture.Target.RolloutAsync(["rehearse"], "--report", report);
            Assert.That((code, File.Exists(report)), Is.EqualTo((1, false)), output);
            Assert.That(await fixture.Database.AppliedMigrationsAsync(), Is.EqualTo(before));
            if (provider == Provider.Sqlite) Assert.That(Directory.GetFiles(fixture.Directory), Has.Length.EqualTo(1));
        }

        await using var valid = await Fixture.CreateAsync(provider);
        Assert.That(await SchoolRolloutCommand.RunAsync(["rehearse", .. valid.Target.Args[..2], "--confirm", "other", "--report", Path.Combine(valid.Directory, "r.json")], new StringWriter()), Is.EqualTo(1));
        if (provider == Provider.Sqlite)
        {
            // 通过符号链接指向他处的文件或目录。
            var name = valid.Database.Name;
            var linked = Directory.CreateDirectory(Path.Combine(valid.Directory, "linked")).FullName;
            File.CreateSymbolicLink(Path.Combine(linked, name), valid.Database.SqliteFile);
            Directory.CreateSymbolicLink(Path.Combine(valid.Directory, "alias"), valid.Directory);
            foreach (var path in new[] { Path.Combine(linked, name), Path.Combine(valid.Directory, "alias", name) })
                Assert.That(await SchoolRolloutCommand.RunAsync(["rehearse", "--sqlite", path, "--confirm", name, "--report", Path.Combine(valid.Directory, "r.json")], new StringWriter()), Is.EqualTo(1), path);
        }
        else
        {
            var remote = RolloutDatabase.Postgres(new NpgsqlConnectionStringBuilder(TestAssemblySetup.DbConnectionString) { Host = "db.example.invalid", Database = valid.Database.Name }.ConnectionString, false);
            Assert.That(Assert.ThrowsAsync<ArgumentException>(() => SchoolRehearsal.RequireSyntheticAsync(remote))!.Message, Does.Contain("本机"));
        }
    }

    [Test]
    public async Task V35_RollbackDecision_FollowsTheActualSchemaAndSchools()
    {
        await using var database = await SchoolDatabase.CreateLegacyAsync(provider);
        using var target = new CommandTarget(provider, database.ConnectionString);
        async Task ExpectAsync(string stage, bool single, bool isolated)
        {
            var results = new List<int>();
            foreach (var version in new[] { "single", "isolated" })
            {
                var (code, output) = await target.RolloutAsync(["rollback"], "--target", version);
                Assert.That(output, Does.Contain("PENDING_APPROVAL"), "a decision is never an execution");
                results.Add(code);
            }

            Assert.That(results, Is.EqualTo(new[] { single ? 0 : 2, isolated ? 0 : 2 }), stage);
        }

        await ExpectAsync("legacy", true, false);
        Assert.That((await target.MigrateAsync("expand")).Code, Is.Zero);
        await ExpectAsync("expanded", true, false);
        Assert.That((await target.MigrateAsync("backfill", "--batch", "v35")).Code, Is.Zero);
        Assert.That((await target.MigrateAsync("reconcile", "--batch", "v35")).Code, Is.Zero);
        Assert.That((await target.MigrateAsync("tighten")).Code, Is.Zero);
        await ExpectAsync("tightened", false, true);
        await using (var platform = database.Platform())
        {
            platform.Schools.Add(new MarketOurs.Data.DataModels.SchoolModel { Id = "sch_synthetic_second", Name = "第二校", Slug = "second" });
            await platform.SaveChangesAsync();
        }

        await ExpectAsync("draft", false, true);
        Assert.CatchAsync(() => database.MigrateToAsync(SchoolSchema.TightenMigration));
        Assert.That((await target.RolloutAsync(["rollback"], "--target", "anything")).Code, Is.EqualTo(1));
    }
}
