using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using Microsoft.Data.Sqlite;

namespace MarketOurs.WebAPI.Schools.Rollout;

public sealed record RehearsalStep(string Name, bool Passed, double Milliseconds, string Detail);

/// <summary>演练报告。NotRun 逐项列出本工具不覆盖的内容，不得据此报告当作预发全量验收。</summary>
public sealed record RehearsalReport(string Kind, string Provider, string Database, string FixtureSha256, long FixtureRows, int AttachmentReferences,
    DateTimeOffset StartedAt, double TotalMilliseconds, bool Passed, IReadOnlyList<RehearsalStep> Steps, SchoolReconciliationReport? Reconciliation,
    IReadOnlyDictionary<string, long> SchoolRows, IReadOnlyList<string> NotRun);

/// <summary>
/// V35 合成演练：备份恢复、中断续跑、收紧、单校回退、仅有 Draft、第二校已有新增数据时的停校与恢复。
/// 只接受带标记、随机命名的临时副本；原副本只被读取，所有改动都发生在本工具新建并在结束时删除的工作副本上。
/// </summary>
public sealed partial class SchoolRehearsal
{
    public static readonly IReadOnlyList<string> NotRun =
    [
        "PENDING_REAL_ENVIRONMENT: 脱敏生产副本的规模、耗时与停写窗口",
        "PENDING_REAL_ENVIRONMENT: 生产备份工具与对象存储文件的实际恢复",
        "PENDING_REAL_ENVIRONMENT: 完整 Compose 环境、真实旧客户端与真机",
        "PENDING_REAL_ENVIRONMENT: 同一最终摘要上的 V01-V35 全量验收",
        "PENDING_APPROVAL: 任何生产迁移、回退、开校或启用"
    ];

    private const string Fault = "synthetic interruption";

    [GeneratedRegex("^rehearsal[-_]([0-9a-f]{32})(?:\\.db)?$")]
    private static partial Regex SafeName();

    private readonly RolloutDatabase _source;
    private readonly TextWriter _output;
    private readonly string _token;
    private readonly string _run = Guid.NewGuid().ToString("N");
    private readonly List<RolloutDatabase> _copies = [];
    private readonly List<RehearsalStep> _steps = [];
    private SchoolReconciliationReport? _reconciliation;

    private SchoolRehearsal(RolloutDatabase source, TextWriter output, string token) => (_source, _output, _token) = (source, output, token);

    public static async Task<RehearsalReport> RunAsync(RolloutDatabase source, TextWriter output)
    {
        var rehearsal = new SchoolRehearsal(source, output, await RequireSyntheticAsync(source));
        try
        {
            return await rehearsal.RunAsync();
        }
        finally
        {
            await rehearsal.CleanAsync();
        }
    }

    /// <summary>目标必须是系统临时目录中的文件，或本机非默认端口上的数据库；名称随机，且标记内容与名称一致。</summary>
    public static async Task<string> RequireSyntheticAsync(RolloutDatabase database)
    {
        var match = SafeName().Match(database.Name);
        if (!match.Success) throw new ArgumentException("演练目标名称须为 rehearsal 加 32 位随机十六进制");
        if (database.IsSqlite)
        {
            var temporary = Path.GetFullPath(Path.GetTempPath());
            if (!database.SqliteFile.StartsWith(Path.TrimEndingDirectorySeparator(temporary) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || SafePath.HasLink(database.SqliteFile, temporary))
                throw new ArgumentException("演练目标须位于系统临时目录且不含符号链接");
        }
        else
        {
            var settings = database.PostgresSettings;
            if (settings.Port == 5432 || settings.Host is not { } host || host != "localhost" && !(IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address)))
                throw new ArgumentException("演练目标须为本机非默认端口上的临时 PostgreSQL");
        }

        if (!(await database.TablesAsync()).Contains(RolloutDatabase.MarkerTable) ||
            await database.RowsAsync($"SELECT \"Token\" FROM \"{RolloutDatabase.MarkerTable}\"") is not [[{ } token]] || token != match.Groups[1].Value)
            throw new ArgumentException("演练目标缺少与名称一致的合成标记");
        return token;
    }

    private async Task<RehearsalReport> RunAsync()
    {
        var started = DateTimeOffset.UtcNow;
        var watch = Stopwatch.StartNew();
        var applied = await _source.AppliedMigrationsAsync();
        if (applied.LastOrDefault() != SchoolSchema.LegacyBaselineMigration || !applied.SequenceEqual(_source.KnownMigrations().Take(applied.Count)))
            throw new ArgumentException("演练从旧结构开始：目标须恰好完成全部旧迁移");
        var columns = await LegacyColumnsAsync(_source);
        var baseline = await SnapshotAsync(_source, columns);
        var fixture = Hash(baseline);
        var schools = new Dictionary<string, long>();
        var references = 0;

        var passed = true;
        try
        {
            var upgraded = await SingleSchoolAsync(columns, baseline, r => references = r);
            await SecondSchoolAsync(upgraded, columns, baseline, schools);
            await StepAsync("source-untouched", async () => Same(baseline, await SnapshotAsync(_source, columns)));
        }
        catch (StepFailedException)
        {
            passed = false; // 失败步骤已记录；后续步骤没有执行。
        }

        return new RehearsalReport("SYNTHETIC_REHEARSAL", _source.IsSqlite ? "Sqlite" : "Postgres", _source.Name, fixture, baseline.Values.Sum(r => (long)r.Count), references, started,
            Math.Round(watch.Elapsed.TotalMilliseconds, 1), passed && _steps.All(s => s.Passed), _steps, _reconciliation, schools, NotRun);
    }

    /// <summary>仅 xauat：备份恢复、扩展与回填各阶段的中断和回退、收紧、逐级回退。</summary>
    private async Task<RolloutDatabase> SingleSchoolAsync(Dictionary<string, List<string>> columns, Dictionary<string, List<string>> baseline, Action<int> references)
    {
        RolloutDatabase work = null!;
        await StepAsync("backup-restore", async () =>
        {
            var backup = await CopyAsync(_source, "backup");
            work = await CopyAsync(backup, "work");
            return Same(baseline, await SnapshotAsync(work, columns));
        });
        await StepAsync("expand", async () =>
        {
            await MigrateAsync(work, 0, "expand");
            return Same(baseline, await SnapshotAsync(work, columns));
        });
        await StepAsync("rollback-before-backfill", async () =>
        {
            var copy = await CopyAsync(work, "before_backfill");
            await RollbackAsync(copy, SchoolSchema.LegacyBaselineMigration);
            return Same(baseline, await SnapshotAsync(copy, columns)) + "; legacy schema restored";
        });
        await StepAsync("tighten-before-reconcile-refused", async () =>
        {
            var refusal = await MigrateAsync(work, 1, "tighten");
            return Contains(refusal, "backfill has not been reconciled");
        });

        const string batch = "rehearsal";
        await StepAsync("backfill-interrupted", async () =>
        {
            try
            {
                await new SchoolBackfillService(work.Options).RunAsync(new SchoolBackfillOptions(batch, 1)
                {
                    AfterChunk = (step, _) => step == "posts" ? throw new OperationCanceledException(Fault) : Task.CompletedTask
                });
            }
            catch (OperationCanceledException ex) when (ex.Message == Fault)
            {
                var (done, left) = (await work.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"SchoolId\" IS NOT NULL"), await work.CountAsync("SELECT COUNT(*) FROM \"posts\" WHERE \"SchoolId\" IS NULL"));
                Require(done > 0 && left > 0, "中断位置没有落在帖子步骤中间");
                return $"{done} posts committed, {left} left; " + Same(baseline, await SnapshotAsync(work, columns));
            }

            throw new StepFailedException("回填没有在注入点中断");
        });
        await StepAsync("rollback-during-backfill", async () =>
        {
            var copy = await CopyAsync(work, "during_backfill");
            await RollbackAsync(copy, SchoolSchema.LegacyBaselineMigration);
            return Same(baseline, await SnapshotAsync(copy, columns));
        });
        await StepAsync("backfill-resumed", async () =>
        {
            await MigrateAsync(work, 0, "backfill", "--batch", batch, "--batch-size", "100");
            _reconciliation = await new SchoolBackfillService(work.Options).ReconcileAsync(new SchoolBackfillOptions(batch) { Reviewer = "synthetic-rehearsal" });
            Require(_reconciliation.Passed, "对账未通过: " + string.Join(", ", _reconciliation.Blockers.Keys));
            return $"{_reconciliation.Tables.Count} tables reconciled; " + Same(baseline, await SnapshotAsync(work, columns));
        });
        await StepAsync("tighten", async () =>
        {
            await MigrateAsync(work, 0, "tighten");
            Require((await work.AppliedMigrationsAsync()).SequenceEqual(work.KnownMigrations()), "没有到达当前结构");
            return Same(baseline, await SnapshotAsync(work, columns));
        });
        await StepAsync("attachment-manifest", async () =>
        {
            var (expected, actual) = await AttachmentsAsync(work);
            references(actual.Count);
            Require(expected.Count > 0 && expected.SequenceEqual(actual), $"附件引用差异 {expected.Except(actual).Count() + actual.Except(expected).Count()}");
            return $"{actual.Count} references, no difference";
        });
        await StepAsync("rollback-after-tighten-single-school", async () =>
        {
            var copy = await CopyAsync(work, "after_tighten");
            await RollbackAsync(copy, SchoolSchema.LegacyBaselineMigration);
            return Same(baseline, await SnapshotAsync(copy, columns));
        });
        return work;
    }

    /// <summary>第二校出现之后：只允许可隔离多校的版本，单校程序与全量回填一律拒绝。</summary>
    private async Task SecondSchoolAsync(RolloutDatabase work, Dictionary<string, List<string>> columns, Dictionary<string, List<string>> baseline, Dictionary<string, long> counts)
    {
        var pool = new MarketContextPool(work.Options, 4);
        var store = new PlatformSchoolStore(pool);
        var operatorId = (await work.RowsAsync("SELECT \"Id\" FROM \"school_members\" WHERE \"Role\" = 'SchoolAdmin' ORDER BY \"Id\" LIMIT 1")).Single()[0]!;
        PlatformSchoolView school = null!;
        var xauat = await SchoolAsync(work, XauatSchool.Id);
        PlatformCommand Command(string key) => new(operatorId, "rehearsal-" + key);

        await StepAsync("draft-created", async () =>
        {
            await MigrateAsync(work, 0, "grant-platform-admins", "--reviewer", "synthetic-rehearsal", "--platform-admins", operatorId);
            school = await store.CreateAsync(Command("create"), new CreateSchoolRequest("合成演练第二校", "rehearsal-" + _token[..12], SchoolTemplate.CampusV1.Id, SchoolReadPolicy.MembersOnly, SchoolJoinPolicy.Invite));
            Require(school.Status == SchoolStatus.Draft, "第二校不是 Draft");
            return "one Draft school";
        });
        await StepAsync("draft-refuses-single-school-paths", async () =>
        {
            var before = await SchoolAsync(work, XauatSchool.Id);
            await SingleSchoolRefusedAsync(work);
            Require(!await SchoolSchema.EnsureReadyAsync(pool), "隔离版本不应重新建库");
            Same(before, await SchoolAsync(work, XauatSchool.Id));
            return "isolated version ready; Draft and xauat preserved; " + Same(baseline, await SnapshotAsync(work, columns));
        });
        await StepAsync("draft-initialized", async () =>
        {
            var operation = await store.BeginProvisioningAsync(Command("initialize"), school.Id, SchoolTemplate.CampusV1, school.Version);
            await store.ApplyTemplateAsync(operation.OperationId, SchoolTemplate.CampusV1);
            Require((await store.FinishProvisioningAsync(operation.OperationId, null, null)).Status == SchoolProvisioningStatus.Ready, "初始化未完成");
            Require(await work.CountAsync("SELECT COUNT(*) FROM \"post_tags\" WHERE \"SchoolId\" = @s", ("s", school.Id)) == 6, "标签不是六个");
            return Same(xauat, await SchoolAsync(work, XauatSchool.Id));
        });
        await StepAsync("both-schools-write", async () =>
        {
            var admin = "rehearsal-admin-" + _token[..8];
            var member = "rehearsal-member-" + _token[..8];
            foreach (var (account, role) in new[] { (admin, "SchoolAdmin"), (member, "Member") })
            {
                await CloneAsync(work, "users", "id", operatorId, new()
                {
                    ["id"] = Quote(account), ["Email"] = Quote(account + "@synthetic.invalid"), ["Phone"] = "''",
                    ["GithubId"] = "NULL", ["GoogleId"] = "NULL", ["WeixinId"] = "NULL", ["OursId"] = "NULL", ["Role"] = "'User'"
                });
                await CloneAsync(work, "school_members", "Id", operatorId, new()
                {
                    ["Id"] = Quote("m-" + account), ["SchoolId"] = Quote(school.Id), ["AccountId"] = Quote(account), ["Role"] = Quote(role), ["JoinSource"] = "'AdminInvite'"
                });
            }

            var current = await store.GetAsync(school.Id);
            school = await store.TransitionAsync(Command("pilot"), school.Id, SchoolStatus.Pilot, current.Version, "synthetic rehearsal", false, new PrivateStorageReadiness(true, "synthetic; metadata only"));
            await WriteAsync(pool, Context(school), "m-" + member, "b");
            var author = (await work.RowsAsync("SELECT \"UserId\" FROM \"posts\" WHERE \"SchoolId\" = @s ORDER BY \"Id\" LIMIT 1", ("s", XauatSchool.Id))).Single()[0]!;
            await WriteAsync(pool, SchoolContext.LegacyXauat, author, "a");
            await SingleSchoolRefusedAsync(work);
            return "posts, comments, attachments, roles and events added to both schools; single-school paths refused";
        });

        var expected = new Dictionary<string, Dictionary<string, List<string>>>();
        RolloutDatabase backup = null!;
        await StepAsync("suspend-and-backup", async () =>
        {
            school = await store.TransitionAsync(Command("suspend"), school.Id, SchoolStatus.Suspended, school.Version, "synthetic incident", false, null);
            try
            {
                await WriteAsync(pool, Context(school), "m-rehearsal-member-" + _token[..8], "late");
                throw new StepFailedException("停校后仍可写入");
            }
            catch (SchoolOperationException ex) when (ex.Failure == SchoolFailure.SchoolUnavailable) { }

            foreach (var id in new[] { XauatSchool.Id, school.Id })
            {
                expected[id] = await SchoolAsync(work, id);
                counts[id] = expected[id].Values.Sum(r => (long)r.Count);
            }

            backup = await CopyAsync(work, "dual_backup");
            return "writes refused while suspended";
        });
        await StepAsync("fault-detected", async () =>
        {
            // 在工作副本上制造丢失，证明逐校对账能发现它。
            await work.ExecuteAsync($"DELETE FROM \"attachment_references\" WHERE \"SchoolId\" = {Quote(school.Id)}");
            await work.ExecuteAsync($"DELETE FROM \"school_events\" WHERE \"SchoolId\" = {Quote(school.Id)}");
            var lost = Difference(expected[school.Id], await SchoolAsync(work, school.Id));
            Require(lost.Count == 2, $"应恰好发现两处丢失，实际 {lost.Count}");
            Same(expected[XauatSchool.Id], await SchoolAsync(work, XauatSchool.Id));
            return "2 injected losses detected in the affected school only";
        });
        await StepAsync("dual-school-restore", async () =>
        {
            var restored = await CopyAsync(backup, "dual_restored");
            var restoredPool = new MarketContextPool(restored.Options, 4);
            Require(!await SchoolSchema.EnsureReadyAsync(restoredPool), "隔离版本不应重新建库");
            foreach (var (id, rows) in expected) Same(rows, await SchoolAsync(restored, id));
            Same(await SharedAsync(backup), await SharedAsync(restored));
            await SingleSchoolRefusedAsync(restored);
            var platform = new PlatformSchoolStore(restoredPool);
            var resumed = await platform.TransitionAsync(Command("resume"), school.Id, SchoolStatus.Pilot, school.Version, "synthetic recovery", true, null);
            Require(resumed.Status == SchoolStatus.Pilot, "未恢复到暂停前状态");
            await WriteAsync(restoredPool, Context(resumed), "m-rehearsal-member-" + _token[..8], "resumed");
            foreach (var (id, rows) in expected)
                Require(Difference(rows, await SchoolAsync(restored, id)).All(d => d.StartsWith('+') && id == school.Id), "恢复写入影响了已有数据或另一校");
            return "rows, attachments, roles and events of both schools identical; school resumed and writable";
        });
    }

    /// <summary>单校回填、对账、收紧命令、结构回退与旧程序写入都必须失败，且不改变任何数据。</summary>
    private async Task SingleSchoolRefusedAsync(RolloutDatabase database)
    {
        var before = await SnapshotAsync(database, await AllColumnsAsync(database));
        foreach (var command in new[] { "backfill", "reconcile" })
            await MigrateAsync(database, 1, command, "--batch", "rehearsal");
        try
        {
            await RollbackAsync(database, SchoolSchema.TightenMigration);
            throw new StepFailedException("存在第二校时结构回退没有被拒绝");
        }
        // 须由迁移自身拒绝；维护防护的拒绝说明目标不对，不能当作通过。
        catch (Exception ex) when (ex is not (StepFailedException or RolloutMaintenanceRefusedException)) { }

        // 旧单校程序不写归属列：收紧后的结构拒绝没有归属的行。
        var post = (await database.RowsAsync("SELECT \"Id\" FROM \"posts\" ORDER BY \"Id\" LIMIT 1")).Single()[0]!;
        try
        {
            await CloneAsync(database, "posts", "Id", post, new() { ["Id"] = "'legacy-writer'", ["SchoolId"] = "NULL" });
            throw new StepFailedException("旧单校程序仍可写入");
        }
        catch (System.Data.Common.DbException) { }

        Require((await RolloutFacts.RollbackAsync(database, "single")).Any(c => c.State == CheckState.FAILED), "回退检查放行了单校版本");
        Require((await RolloutFacts.RollbackAsync(database, "isolated")).All(c => c.State == CheckState.PASSED), "回退检查拒绝了隔离版本");
        Same(before, await SnapshotAsync(database, before.Keys.ToDictionary(t => t, t => (List<string>)[])));
    }

    private static SchoolContext Context(PlatformSchoolView school) => SchoolContext.FromDirectory(new SchoolDirectoryEntry(
        school.Id, school.Slug, school.Name, school.Status, school.ReadPolicy, school.JoinPolicy, school.PolicyVersion));

    private static async Task WriteAsync(MarketContextPool pool, SchoolContext school, string member, string suffix)
    {
        await using var context = pool.Lease(school);
        var (post, file) = ($"rehearsal-post-{suffix}", $"rehearsal-file-{suffix}");
        context.Posts.Add(new PostModel { Id = post, Title = "synthetic", Content = "synthetic", UserId = member, Images = ["/synthetic/" + file] });
        context.Commits.Add(new CommentModel { Id = $"rehearsal-comment-{suffix}", PostId = post, UserId = member, Content = "synthetic" });
        context.Attachments.Add(new AttachmentModel { Id = file, MemberId = member, ObjectKey = "synthetic/" + file, ObjectKeyHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(file))) });
        context.AttachmentReferences.Add(new AttachmentReferenceModel { AttachmentId = file, OwnerType = "Post", OwnerId = post });
        context.SchoolEvents.Add(new SchoolEventModel { Type = "post.review_requested", TargetId = post, MemberId = member, DedupKey = "rehearsal-" + suffix });
        await context.SaveChangesAsync();
    }

    /// <summary>复用已验收的迁移命令；expected 为要求的退出码。</summary>
    private static async Task<string> MigrateAsync(RolloutDatabase database, int expected, string command, params string[] args)
    {
        var output = new StringWriter();
        var variable = "MARKETOURS_REHEARSAL_" + Guid.NewGuid().ToString("N");
        string[] target = database.IsSqlite ? ["--sqlite", database.SqliteFile] : ["--postgres-env", variable];
        if (!database.IsSqlite) Environment.SetEnvironmentVariable(variable, database.PostgresSettings.ConnectionString);
        try
        {
            var code = await SchoolMigrateCommand.RunAsync([command, .. target, "--confirm", database.Name, .. args], output);
            Require(code == expected, $"{command} 退出码 {code}，应为 {expected}: {output}");
            return output.ToString();
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
            if (database.IsSqlite) SqliteConnection.ClearAllPools();
        }
    }

    private Task RollbackAsync(RolloutDatabase database, string migration) =>
        OfflineRolloutMaintenance.RollbackWorkCopyAsync(database.Options, _token, _run, migration);

    private async Task<RolloutDatabase> CopyAsync(RolloutDatabase from, string purpose)
    {
        RolloutDatabase copy;
        if (from.IsSqlite)
        {
            var file = Path.Combine(Path.GetDirectoryName(_source.SqliteFile)!, $"work-{_token}-{purpose}.db");
            if (File.Exists(file)) throw new InvalidOperationException("工作副本已存在");
            copy = RolloutDatabase.Sqlite(file, false, create: true);
            _copies.Add(copy);
            await using var source = (SqliteConnection)await from.OpenAsync();
            await using var target = (SqliteConnection)await copy.OpenAsync();
            source.BackupDatabase(target);
        }
        else
        {
            var name = $"work_{_token}_{purpose}";
            copy = RolloutDatabase.Postgres(new Npgsql.NpgsqlConnectionStringBuilder(_source.PostgresSettings.ConnectionString) { Database = name }.ConnectionString, false);
            await AdministerAsync($"CREATE DATABASE \"{name}\" TEMPLATE \"{from.Name}\""); // 已存在则失败，不会接管他人的数据库。
            _copies.Add(copy);
        }

        // 登记副本身份：只有本次运行创建、名称相符的副本才能回退。复制来的旧登记一并替换。
        await copy.ExecuteAsync($"DROP TABLE IF EXISTS \"{OfflineRolloutMaintenance.WorkCopyTable}\"; " +
                                $"CREATE TABLE \"{OfflineRolloutMaintenance.WorkCopyTable}\" (\"Name\" TEXT NOT NULL, \"Run\" TEXT NOT NULL); " +
                                $"INSERT INTO \"{OfflineRolloutMaintenance.WorkCopyTable}\" VALUES ({Quote(copy.Name)}, {Quote(_run)})");
        return copy;
    }

    private async Task AdministerAsync(string sql) =>
        await RolloutDatabase.Postgres(new Npgsql.NpgsqlConnectionStringBuilder(_source.PostgresSettings.ConnectionString) { Database = "postgres" }.ConnectionString, false).ExecuteAsync(sql);

    /// <summary>只删除本次运行新建的工作副本及其收紧前备份。</summary>
    private async Task CleanAsync()
    {
        foreach (var copy in _copies)
            if (copy.IsSqlite)
            {
                SqliteConnection.ClearAllPools();
                foreach (var file in Directory.GetFiles(Path.GetDirectoryName(copy.SqliteFile)!, copy.Name + "*")) File.Delete(file);
            }
            else
            {
                await AdministerAsync($"DROP DATABASE IF EXISTS \"{copy.Name}\" WITH (FORCE)");
            }
    }

    private async Task StepAsync(string name, Func<Task<string>> action)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var detail = await action();
            _steps.Add(new(name, true, Math.Round(watch.Elapsed.TotalMilliseconds, 1), detail));
            await _output.WriteLineAsync($"{name}: passed ({watch.ElapsedMilliseconds} ms) {detail}");
        }
        catch (Exception ex)
        {
            _steps.Add(new(name, false, Math.Round(watch.Elapsed.TotalMilliseconds, 1), $"{ex.GetType().Name}: {ex.Message}"));
            await _output.WriteLineAsync($"{name}: FAILED {ex.GetType().Name}: {ex.Message}");
            throw new StepFailedException(name);
        }
    }

    private static async Task<Dictionary<string, List<string>>> LegacyColumnsAsync(RolloutDatabase database)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var table in (await database.TablesAsync()).Where(t => ModelTables(database).Contains(t))) result[table] = await database.ColumnsAsync(table);
        return result;
    }

    private static async Task<Dictionary<string, List<string>>> AllColumnsAsync(RolloutDatabase database) =>
        (await database.TablesAsync()).Where(t => ModelTables(database).Contains(t)).ToDictionary(t => t, _ => (List<string>)[]);

    private static IReadOnlySet<string> ModelTables(RolloutDatabase database) => OfflineRolloutMaintenance.ModelTables(database.Options);

    private static async Task<Dictionary<string, List<string>>> SnapshotAsync(RolloutDatabase database, Dictionary<string, List<string>> columns)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var (table, names) in columns)
            result[table] = Lines(await database.RowsAsync($"SELECT {(names.Count == 0 ? "*" : string.Join(", ", names.Select(n => $"\"{n}\"")))} FROM \"{table}\""));
        return result;
    }

    /// <summary>一校的全部归属行，含角色、附件与事件。</summary>
    private static async Task<Dictionary<string, List<string>>> SchoolAsync(RolloutDatabase database, string school)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var table in (await AllColumnsAsync(database)).Keys)
            if (table != "audit_events" && (await database.ColumnsAsync(table)).Contains("SchoolId"))
                result[table] = Lines(await database.RowsAsync($"SELECT * FROM \"{table}\" WHERE \"SchoolId\" = @s", ("s", school)));
        return result;
    }

    private static async Task<Dictionary<string, List<string>>> SharedAsync(RolloutDatabase database) =>
        await SnapshotAsync(database, new() { ["users"] = [], ["schools"] = [], ["platform_roles"] = [], ["external_identities"] = [], ["audit_events"] = [] });

    /// <summary>由业务行的图片字段独立重建清单，与附件引用逐条比较。</summary>
    private static async Task<(List<string> Expected, List<string> Actual)> AttachmentsAsync(RolloutDatabase database)
    {
        var expected = new List<string>();
        var pool = new MarketContextPool(database.Options, 1);
        await using (var context = pool.Lease(SchoolContext.LegacyXauat))
        {
            foreach (var post in context.Posts.Select(p => new { p.Id, p.Images }).ToList()) Add("Post", post.Id, post.Images);
            foreach (var comment in context.Commits.Select(c => new { c.Id, c.Images }).ToList()) Add("Comment", comment.Id, comment.Images);
            foreach (var member in context.SchoolMembers.Select(m => new { m.Id, m.Avatar }).ToList()) Add("MemberAvatar", member.Id, string.IsNullOrEmpty(member.Avatar) ? [] : [member.Avatar]);
        }

        var actual = (await database.RowsAsync("SELECT r.\"OwnerType\", r.\"OwnerId\", r.\"Position\", a.\"ObjectKey\" FROM \"attachment_references\" r JOIN \"attachments\" a ON a.\"Id\" = r.\"AttachmentId\"")).Select(r => string.Join('|', r));
        return (expected.Order(StringComparer.Ordinal).ToList(), actual.Order(StringComparer.Ordinal).ToList());

        void Add(string type, string owner, IEnumerable<string>? images)
        {
            foreach (var (image, index) in (images ?? []).Where(i => i.Length > 0).Select((image, index) => (image, index))) expected.Add($"{type}|{owner}|{index}|{image}");
        }
    }

    private static async Task CloneAsync(RolloutDatabase database, string table, string key, string id, Dictionary<string, string> replacements)
    {
        var columns = await database.ColumnsAsync(table);
        await database.ExecuteAsync($"INSERT INTO \"{table}\" ({string.Join(", ", columns.Select(c => $"\"{c}\""))}) SELECT {string.Join(", ", columns.Select(c => replacements.GetValueOrDefault(c, $"\"{c}\"")))} FROM \"{table}\" WHERE \"{key}\" = {Quote(id)}");
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
    private static List<string> Lines(IEnumerable<string?[]> rows) => rows.Select(r => string.Join(" | ", r.Select(v => v ?? "<null>"))).Order(StringComparer.Ordinal).ToList();

    private static string Hash(Dictionary<string, List<string>> snapshot) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('\n', snapshot.OrderBy(t => t.Key, StringComparer.Ordinal).SelectMany(t => t.Value.Prepend("# " + t.Key))))));

    private static List<string> Difference(Dictionary<string, List<string>> before, Dictionary<string, List<string>> after) =>
        before.Keys.Union(after.Keys).SelectMany(table =>
        {
            var (old, current) = (before.GetValueOrDefault(table, []), after.GetValueOrDefault(table, []));
            var changes = old.Except(current).Select(r => $"- {table}: {r}").Concat(current.Except(old).Select(r => $"+ {table}: {r}")).ToList();
            if (changes.Count == 0 && old.Count != current.Count) changes.Add($"- {table}: duplicate rows changed");
            return changes;
        }).ToList();

    private static string Same(Dictionary<string, List<string>> before, Dictionary<string, List<string>> after)
    {
        var difference = Difference(before, after);
        // 差异只输出表名与数量，不输出行内容。
        Require(difference.Count == 0, "对账差异: " + string.Join(", ", difference.GroupBy(d => d.Split(':')[0]).Select(g => $"{g.Key} x{g.Count()}")));
        return $"{before.Values.Sum(r => r.Count)} rows, no difference";
    }

    private static string Contains(string text, string expected)
    {
        Require(text.Contains(expected), "拒绝原因不符: " + text);
        return expected;
    }

    private static void Require(bool condition, string problem)
    {
        if (!condition) throw new StepFailedException(problem);
    }

    private sealed class StepFailedException(string message) : Exception(message);
}
