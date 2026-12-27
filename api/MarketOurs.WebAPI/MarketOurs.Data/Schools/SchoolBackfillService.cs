using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketOurs.Data.DataModels;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Data.Schools;

public sealed record SchoolBackfillOptions(string BatchId, int BatchSize = 500)
{
    /// <summary>部署方明确提供的平台角色清单，对账要求与库内有效授权双向一致。默认不授权任何账号。</summary>
    public IReadOnlyCollection<(string AccountId, PlatformRole Role)> AuthorizedPlatformRoles { get; init; } = [];

    /// <summary>对账复核人标识，只写入报告。</summary>
    public string? Reviewer { get; init; }

    /// <summary>每个批次事务提交后回调，用于限速与观察；抛出异常即在该检查点停止。</summary>
    public Func<string, long, Task>? AfterChunk { get; init; }
}

public sealed record SchoolReconciliationTable(
    string Table,
    long Expected,
    long Actual,
    long NullSchool,
    long OtherSchool,
    IReadOnlyList<string> Missing,
    IReadOnlyList<string> Unexpected);

public sealed record SchoolReconciliationReport(
    string BatchId,
    int RunNumber,
    string SchoolId,
    string Migration,
    string? Reviewer,
    DateTime StartedAt,
    double ElapsedMilliseconds,
    bool Passed,
    IReadOnlyList<SchoolReconciliationTable> Tables,
    IReadOnlyDictionary<string, long> Statistics,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Blockers,
    IReadOnlyDictionary<string, IReadOnlyList<string>> KnownAnomalies);

public sealed class SchoolBackfillRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// 历史数据归属 xauat 的可重跑增量回填与对账。仅能在扩展迁移之后、收紧迁移之前运行，且目录中只能有 xauat。
/// <para>只写归属列与新增的派生表，不插入、不更新旧业务字段，也不删除任何旧业务行：
/// 因此不会复活已删除的数据，也不会覆盖并发的较新写入。脏数据只登记为阻塞证据。</para>
/// </summary>
public sealed class SchoolBackfillService(DbContextOptions<MarketContext> options)
{
    private const string IdentitySource = "LegacyBackfill";
    private const int MaxPasses = 50;
    private const int EvidenceLimit = 200;

    private static readonly (string Column, string Namespace)[] Providers =
    [
        ("GithubId", ExternalIdentityModel.GitHub),
        ("GoogleId", ExternalIdentityModel.Google),
        ("WeixinId", ExternalIdentityModel.Weixin),
        ("OursId", ExternalIdentityModel.Ours)
    ];

    private static readonly (string Table, string OwnerType, string Key, string Url, string Member)[] MediaOwners =
    [
        ("users", "MemberAvatar", "id", "Avatar", "id"),
        ("posts", "Post", "Id", "Images", "UserId"),
        ("comments", "Comment", "Id", "Images", "UserId")
    ];

    /// <summary>开始或续跑批次，直到没有未归属的行与未处理的变更。重放已完成批次没有副作用。</summary>
    public async Task RunAsync(SchoolBackfillOptions run, CancellationToken cancellationToken = default)
    {
        Validate(run);
        await using var context = new MarketContext(options);
        var db = await OpenAsync(context, cancellationToken);
        await using var runner = await AcquireRunnerAsync(context, db, cancellationToken);
        if (!await BeginBatchAsync(context, db, run, cancellationToken)) return;

        for (var pass = 0; pass < MaxPasses; pass++)
        {
            long work = 0;
            work += await LoopAsync(context, db, run, "members", InsertMembersAsync, cancellationToken);
            foreach (var (column, ns) in Providers)
                work += await InsertIdentitiesAsync(context, db, run, column, ns, cancellationToken);
            foreach (var (table, key1, key2) in SchoolMigrationSql.LegacyTables.Where(t => t.Table != "users"))
                work += await LoopAsync(context, db, run, table,
                    (command, size, ct) => AssignSchoolAsync(command, table, key1, key2, size, ct), cancellationToken);
            foreach (var owner in MediaOwners)
                work += await ScanMediaAsync(context, db, run, owner, cancellationToken);
            work += await LoopAsync(context, db, run, "changes",
                (command, size, ct) => ProcessChangesAsync(command, run.BatchId, size, ct), cancellationToken);
            if (work == 0) return;
        }
    }

    /// <summary>
    /// 在同一快照内对账并追加保存报告。存在阻塞项时批次标记为 Blocked，收紧迁移会拒绝执行。
    /// </summary>
    public async Task<SchoolReconciliationReport> ReconcileAsync(SchoolBackfillOptions run,
        CancellationToken cancellationToken = default)
    {
        Validate(run);
        await using var context = new MarketContext(options);
        var db = await OpenAsync(context, cancellationToken);
        await using var runner = await AcquireRunnerAsync(context, db, cancellationToken);
        var migration = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Last();
        var started = DateTime.UtcNow;
        var watch = Stopwatch.StartNew();
        await using var transaction = await db.BeginTransactionAsync(Snapshot(context), cancellationToken);
        var sql = new Sql(db, transaction);
        await RequireOnlyXauatAsync(context, sql, cancellationToken);
        if (await sql.ScalarAsync("SELECT COUNT(*) FROM \"school_backfill_batches\" WHERE \"Id\" = @p0",
                cancellationToken, run.BatchId) != 1)
            throw new SchoolBackfillRefusedException("批次不存在，不能对账");

        var tables = new List<SchoolReconciliationTable>();
        foreach (var table in SchoolMigrationSql.LegacyTables)
            tables.Add(await ReconcileTableAsync(sql, run.BatchId, table, cancellationToken));
        var blockers = await CollectBlockersAsync(sql, run, cancellationToken);
        var anomalies = await CollectAnomaliesAsync(sql, cancellationToken);
        var statistics = await CollectStatisticsAsync(sql, cancellationToken);
        var passed = blockers.Count == 0 && tables.All(t =>
            t is { NullSchool: 0, OtherSchool: 0, Missing.Count: 0, Unexpected.Count: 0 } && t.Expected == t.Actual);
        var number = (int)await sql.ScalarAsync(
            "SELECT COALESCE(MAX(\"RunNumber\"), 0) + 1 FROM \"school_reconciliation_reports\" WHERE \"BatchId\" = @p0",
            cancellationToken, run.BatchId);
        var report = new SchoolReconciliationReport(run.BatchId, number, XauatSchool.Id, migration, run.Reviewer, started,
            watch.Elapsed.TotalMilliseconds, passed, tables, statistics, blockers, anomalies);

        await sql.ExecuteAsync("""
            INSERT INTO "school_reconciliation_reports" ("Id", "BatchId", "RunNumber", "Passed", "Report", "CreatedAt")
            VALUES (@p0, @p1, @p2, @p3, @p4, @p5)
            """, cancellationToken, Guid.NewGuid().ToString("N"), run.BatchId, number, passed,
            JsonSerializer.Serialize(report), started);
        await sql.ExecuteAsync("""
            UPDATE "school_backfill_batches" SET "Status" = @p1, "ReconciledAt" = @p2, "UpdatedAt" = @p3 WHERE "Id" = @p0
            """, cancellationToken, run.BatchId,
            (passed ? BackfillBatchStatus.Reconciled : BackfillBatchStatus.Blocked).ToString(),
            passed ? started : null, started);
        await transaction.CommitAsync(cancellationToken);
        return report;
    }

    private static void Validate(SchoolBackfillOptions run)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(run.BatchId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(run.BatchId.Length, 64);
        ArgumentOutOfRangeException.ThrowIfLessThan(run.BatchSize, 1);
    }

    private static async Task<DbConnection> OpenAsync(MarketContext context, CancellationToken ct)
    {
        var applied = (await context.Database.GetAppliedMigrationsAsync(ct)).ToList();
        if (!applied.Contains(SchoolSchema.ExpansionMigration))
            throw new SchoolBackfillRefusedException("尚未执行扩展迁移，拒绝回填");
        if (applied.Contains(SchoolSchema.TightenMigration))
            throw new SchoolBackfillRefusedException("约束已收紧，批量回填入口已停用");
        await context.Database.OpenConnectionAsync(ct);
        return context.Database.GetDbConnection();
    }

    private static IsolationLevel Snapshot(MarketContext context) =>
        context.Database.IsNpgsql() ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable;

    /// <summary>PostgreSQL 用会话级咨询锁保证单一执行者；SQLite 由写事务独占保证。</summary>
    private static async Task<IAsyncDisposable> AcquireRunnerAsync(MarketContext context, DbConnection db,
        CancellationToken ct)
    {
        if (!context.Database.IsNpgsql()) return new RunnerLock(null);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT pg_try_advisory_lock(5571902026)";
        if (await command.ExecuteScalarAsync(ct) is not true)
            throw new SchoolBackfillRefusedException("另一个回填或对账进程正在运行");
        return new RunnerLock(db);
    }

    private sealed class RunnerLock(DbConnection? db) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            if (db is not { State: ConnectionState.Open }) return;
            await using var command = db.CreateCommand();
            command.CommandText = "SELECT pg_advisory_unlock(5571902026)";
            await command.ExecuteScalarAsync();
        }
    }

    private static async Task RequireOnlyXauatAsync(MarketContext context, Sql sql, CancellationToken ct)
    {
        // 锁住学校目录，使“仅 xauat”的判断在本事务提交前保持成立。
        if (context.Database.IsNpgsql())
            await sql.ExecuteAsync("LOCK TABLE \"schools\" IN SHARE MODE", ct);
        var schools = await sql.RowsAsync("SELECT \"Id\", \"Slug\" FROM \"schools\"", ct);
        if (schools.Count != 1 || !XauatSchool.Matches(schools[0][0] as string, schools[0][1] as string))
            throw new SchoolBackfillRefusedException("学校目录与固定 xauat 标识不一致，或已存在其他学校，拒绝全量回填");
    }

    private static async Task<bool> BeginBatchAsync(MarketContext context, DbConnection db, SchoolBackfillOptions run,
        CancellationToken ct)
    {
        await using var transaction = await db.BeginTransactionAsync(Snapshot(context), ct);
        var sql = new Sql(db, transaction);
        await RequireOnlyXauatAsync(context, sql, ct);
        var batches = await sql.RowsAsync("SELECT \"Id\", \"Status\" FROM \"school_backfill_batches\"", ct);
        var current = batches.FirstOrDefault(b => (string)b[0]! == run.BatchId);
        if (current != null && (string)current[1]! == nameof(BackfillBatchStatus.Superseded))
            throw new SchoolBackfillRefusedException("该批次已因约束回退失效，请使用新批次号");
        if (current == null && batches.Any(b => (string)b[1]! != nameof(BackfillBatchStatus.Superseded)))
            throw new SchoolBackfillRefusedException("已有其他批次，请续跑原批次号");

        if (current == null)
        {
            if (context.Database.IsSqlite())
                foreach (var trigger in SchoolMigrationSql.SqliteChangeCapture()) await sql.ExecuteAsync(trigger, ct);
            await sql.ExecuteAsync("""
                INSERT INTO "school_backfill_batches" ("Id", "SchoolId", "Status", "RunCount", "StartedAt", "UpdatedAt")
                VALUES (@p0, @p1, 'Running', 1, @p2, @p2)
                """, ct, run.BatchId, XauatSchool.Id, DateTime.UtcNow);
            foreach (var (table, key1, key2) in SchoolMigrationSql.LegacyTables)
                await sql.ExecuteAsync($"""
                    INSERT INTO "school_backfill_baseline" ("BatchId", "TableName", "Key1", "Key2")
                    SELECT @p0, '{table}', CAST("{key1}" AS TEXT), {(key2 == null ? "''" : $"\"{key2}\"")} FROM "{table}"
                    """, ct, run.BatchId);
            // 同一快照内可见的变更已包含在基线中。
            await sql.ExecuteAsync(
                "UPDATE \"school_change_log\" SET \"BaselineBatchId\" = @p0 WHERE \"BaselineBatchId\" IS NULL", ct, run.BatchId);
        }
        else if ((string)current[1]! == nameof(BackfillBatchStatus.Reconciled) &&
                 await sql.ScalarAsync("SELECT COUNT(*) FROM \"school_change_log\" WHERE \"ProcessedBatchId\" IS NULL", ct) == 0)
        {
            await transaction.CommitAsync(ct);
            return false;
        }
        else
        {
            await sql.ExecuteAsync("""
                UPDATE "school_backfill_batches"
                SET "Status" = 'Running', "RunCount" = "RunCount" + 1, "ReconciledAt" = NULL, "UpdatedAt" = @p1 WHERE "Id" = @p0
                """, ct, run.BatchId, DateTime.UtcNow);
        }

        await transaction.CommitAsync(ct);
        return true;
    }

    /// <summary>每个批次一个事务：业务归属与检查点同时提交，任意时刻停止都可续跑。</summary>
    private static async Task<long> LoopAsync(MarketContext context, DbConnection db, SchoolBackfillOptions run,
        string step, Func<Sql, int, CancellationToken, Task<long>> chunk, CancellationToken ct)
    {
        long total = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var count = await CommitChunkAsync(context, db, async sql =>
            {
                var processed = await chunk(sql, run.BatchSize, ct);
                if (processed > 0) await CheckpointAsync(sql, run.BatchId, step, null, processed, false, ct);
                return processed;
            }, ct);

            if (count == 0) return total;
            total += count;
            if (run.AfterChunk != null) await run.AfterChunk(step, total);
        }
    }

    /// <summary>
    /// 提交一个批次。旧版应用可能在读取与插入之间删除同一行（外键冲突），或与本批次死锁、争用写锁；
    /// 这类冲突回滚后重读当前数据重试，其他错误直接抛出。
    /// </summary>
    private static async Task<long> CommitChunkAsync(MarketContext context, DbConnection db, Func<Sql, Task<long>> work,
        CancellationToken ct)
    {
        for (var attempt = 1;; attempt++)
        {
            await using var transaction = await db.BeginTransactionAsync(ct);
            try
            {
                var sql = new Sql(db, transaction);
                await RequireOnlyXauatAsync(context, sql, ct);
                var count = await work(sql);
                await transaction.CommitAsync(ct);
                return count;
            }
            catch (DbException ex) when (attempt < 10 && IsConcurrencyConflict(ex))
            {
                await transaction.RollbackAsync(ct);
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), ct);
            }
        }
    }

    private static bool IsConcurrencyConflict(DbException ex) =>
        ex.SqlState is "23503" or "40001" or "40P01" || ex is SqliteException { SqliteErrorCode: 5 or 6 };

    private static Task CheckpointAsync(Sql sql, string batchId, string step, string? lastKey, long processed,
        bool completed, CancellationToken ct) => sql.ExecuteAsync("""
        INSERT INTO "school_backfill_checkpoints" ("BatchId", "Step", "LastKey", "Processed", "Completed", "UpdatedAt")
        VALUES (@p0, @p1, @p2, @p3, @p4, @p5)
        ON CONFLICT ("BatchId", "Step") DO UPDATE SET
            "LastKey" = COALESCE(excluded."LastKey", "school_backfill_checkpoints"."LastKey"),
            "Processed" = "school_backfill_checkpoints"."Processed" + excluded."Processed",
            "Completed" = excluded."Completed",
            "UpdatedAt" = excluded."UpdatedAt"
        """, ct, batchId, step, lastKey, processed, completed, DateTime.UtcNow);

    private static Task<long> InsertMembersAsync(Sql sql, int size, CancellationToken ct) => sql.ExecuteAsync($"""
        INSERT INTO "school_members"
            ("Id", "SchoolId", "AccountId", "Status", "Role", "Name", "Avatar", "Info", "JoinSource", "PushSettings",
             "Version", "JoinedAt", "UpdatedAt")
        SELECT u."id", @p0, u."id", {StatusOf}, {RoleOf}, u."Name", u."Avatar", u."Info", 'Legacy', u."PushSettings",
               1, u."CreatedAt", u."CreatedAt"
        FROM "users" u
        WHERE NOT EXISTS (SELECT 1 FROM "school_members" m WHERE m."SchoolId" = @p0 AND m."AccountId" = u."id")
        ORDER BY u."id" LIMIT @p1
        ON CONFLICT DO NOTHING
        """, ct, XauatSchool.Id, size);

    // 旧禁用账号同时保留平台禁用与本校冻结；旧 Admin 只映射为本校管理员。
    private const string StatusOf = "CASE WHEN u.\"IsActive\" THEN 'Active' ELSE 'Suspended' END";
    private const string RoleOf = "CASE WHEN u.\"Role\" = 'Admin' THEN 'SchoolAdmin' ELSE 'Member' END";

    private static async Task<long> InsertIdentitiesAsync(MarketContext context, DbConnection db,
        SchoolBackfillOptions run, string column, string ns, CancellationToken ct) =>
        await LoopAsync(context, db, run, "identity:" + column, async (sql, size, token) =>
        {
            var rows = await sql.RowsAsync($"""
                SELECT u."id", u."{column}", u."CreatedAt" FROM "users" u
                WHERE u."{column}" <> ''
                  AND NOT EXISTS (SELECT 1 FROM "external_identities" e
                                  WHERE e."Namespace" = @p0 AND e."Subject" = u."{column}")
                  AND NOT EXISTS (SELECT 1 FROM "users" d WHERE d."{column}" = u."{column}" AND d."id" <> u."id")
                ORDER BY u."id" LIMIT @p1
                """, token, ns, size);
            foreach (var row in rows)
                await InsertIdentityAsync(sql, (string)row[0]!, ns, (string)row[1]!, row[2]!, token);
            return rows.Count;
        }, ct);

    private static Task<long> InsertIdentityAsync(Sql sql, string account, string ns, string subject, object created,
        CancellationToken ct) => sql.ExecuteAsync("""
        INSERT INTO "external_identities" ("Id", "AccountId", "Namespace", "Subject", "Source", "CreatedAt")
        VALUES (@p0, @p1, @p2, @p3, @p4, @p5)
        ON CONFLICT ("Id") DO UPDATE SET "Subject" = excluded."Subject"
        """, ct, Hash($"{ns}\n{account}"), account, ns, subject, IdentitySource, created);

    /// <summary>只为仍未归属的行写入 SchoolId。按“是否为空”查找，因此排序靠前的新主键不会遗漏。</summary>
    private static async Task<long> AssignSchoolAsync(Sql sql, string table, string key1, string? key2, int size,
        CancellationToken ct)
    {
        if (table == "post_tags")
        {
            var tags = await sql.RowsAsync(
                "SELECT \"Id\", \"Name\" FROM \"post_tags\" WHERE \"SchoolId\" IS NULL ORDER BY \"Id\" LIMIT @p0", ct, size);
            foreach (var tag in tags)
                await sql.ExecuteAsync(
                    "UPDATE \"post_tags\" SET \"SchoolId\" = @p1, \"NormalizedName\" = @p2 WHERE \"Id\" = @p0 AND \"SchoolId\" IS NULL",
                    ct, tag[0], XauatSchool.Id, PostTagModel.Normalize((string)tag[1]!));
            return tags.Count;
        }

        var keys = key2 == null ? $"\"{key1}\"" : $"\"{key1}\", \"{key2}\"";
        var target = key2 == null ? keys : $"({keys})";
        var extra = table == "reports"
            ? """
              , "ReporterMemberId" = (SELECT m."Id" FROM "school_members" m WHERE m."SchoolId" = @p0 AND m."Id" = "reports"."ReporterUserId")
              , "ReviewerMemberId" = (SELECT m."Id" FROM "school_members" m WHERE m."SchoolId" = @p0 AND m."Id" = "reports"."ReviewedByUserId")
              """
            : "";
        return await sql.ExecuteAsync($"""
            UPDATE "{table}" SET "SchoolId" = @p0 {extra}
            WHERE "SchoolId" IS NULL AND {target} IN
                (SELECT {keys} FROM "{table}" WHERE "SchoolId" IS NULL ORDER BY {keys} LIMIT @p1)
            """, ct, XauatSchool.Id, size);
    }

    /// <summary>首轮按主键扫描附件并保存检查点；扫描期间的新增和修改都有变更日志，由后续步骤补齐。</summary>
    private static async Task<long> ScanMediaAsync(MarketContext context, DbConnection db, SchoolBackfillOptions run,
        (string Table, string OwnerType, string Key, string Url, string Member) owner, CancellationToken ct)
    {
        var step = "media:" + owner.Table;
        long total = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var completed = false;
            var count = await CommitChunkAsync(context, db, async sql =>
            {
                var checkpoint = (await sql.RowsAsync(
                    "SELECT \"LastKey\", \"Completed\" FROM \"school_backfill_checkpoints\" WHERE \"BatchId\" = @p0 AND \"Step\" = @p1",
                    ct, run.BatchId, step)).FirstOrDefault();
                completed = checkpoint != null && Convert.ToBoolean(checkpoint[1]);
                if (completed) return 0;
                var rows = await sql.RowsAsync(
                    $"SELECT \"{owner.Key}\", \"{owner.Url}\", \"{owner.Member}\" FROM \"{owner.Table}\" WHERE \"{owner.Key}\" > @p0 ORDER BY \"{owner.Key}\" LIMIT @p1",
                    ct, checkpoint?[0] as string ?? "", run.BatchSize);
                foreach (var row in rows)
                    await ReplaceReferencesAsync(sql, owner.OwnerType, (string)row[0]!, ParseUrls(row[1]), (string)row[2]!, ct);
                await CheckpointAsync(sql, run.BatchId, step, rows.Count == 0 ? null : (string)rows[^1][0]!, rows.Count,
                    rows.Count == 0, ct);
                return rows.Count;
            }, ct);

            if (completed || count == 0) return total;
            total += count;
            if (run.AfterChunk != null) await run.AfterChunk(step, total);
        }
    }

    private static List<string> ParseUrls(object? value) => (value switch
        {
            null => [],
            string[] array => array,
            string text when text.StartsWith('[') => JsonSerializer.Deserialize<string[]>(text) ?? [],
            string text => [text],
            _ => throw new SchoolBackfillRefusedException($"无法识别的附件列类型 {value.GetType().Name}")
        })
        .Select(u => u.Trim()).ToList();

    private static async Task ReplaceReferencesAsync(Sql sql, string ownerType, string ownerId, List<string> urls,
        string memberId, CancellationToken ct)
    {
        var previous = (await sql.RowsAsync(
            "SELECT DISTINCT \"AttachmentId\" FROM \"attachment_references\" WHERE \"OwnerType\" = @p0 AND \"OwnerId\" = @p1",
            ct, ownerType, ownerId)).Select(r => (string)r[0]!).ToHashSet();
        if (previous.Count > 0)
            await sql.ExecuteAsync(
                "DELETE FROM \"attachment_references\" WHERE \"OwnerType\" = @p0 AND \"OwnerId\" = @p1", ct, ownerType, ownerId);

        for (var position = 0; position < urls.Count; position++)
        {
            var url = urls[position];
            if (url.Length == 0) continue;
            var hash = Hash(url);
            var id = Hash($"{XauatSchool.Id}\n{url}");
            var external = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
            await sql.ExecuteAsync("""
                INSERT INTO "attachments" ("Id", "SchoolId", "MemberId", "ObjectKeyHash", "ObjectKey", "Status",
                                           "IsLegacyPublic", "IsExternal", "CreatedAt")
                VALUES (@p0, @p1, (SELECT m."Id" FROM "school_members" m WHERE m."SchoolId" = @p1 AND m."Id" = @p2),
                        @p3, @p4, 'Published', @p5, @p6, @p7)
                ON CONFLICT DO NOTHING
                """, ct, id, XauatSchool.Id, memberId, hash, url, true, external, DateTime.UtcNow);
            await sql.ExecuteAsync("""
                INSERT INTO "attachment_references" ("AttachmentId", "OwnerType", "OwnerId", "Position", "SchoolId")
                VALUES (@p0, @p1, @p2, @p3, @p4)
                """, ct, id, ownerType, ownerId, position, XauatSchool.Id);
            previous.Add(id);
        }

        foreach (var id in previous)
            await sql.ExecuteAsync("""
                UPDATE "attachments" SET "Status" = CASE WHEN EXISTS
                    (SELECT 1 FROM "attachment_references" r WHERE r."AttachmentId" = @p0) THEN 'Published' ELSE 'Unreferenced' END
                WHERE "Id" = @p0
                """, ct, id);
    }

    /// <summary>
    /// 按变更日志同步派生数据。每次都读取业务行的当前值，因此日志重放、乱序都不会写回旧值；
    /// 行已删除时只清理派生引用。
    /// </summary>
    private static async Task<long> ProcessChangesAsync(Sql sql, string batchId, int size, CancellationToken ct)
    {
        var changes = await sql.RowsAsync("""
            SELECT "Seq", "TableName", "Key1" FROM "school_change_log"
            WHERE "ProcessedBatchId" IS NULL ORDER BY "Seq" LIMIT @p0
            """, ct, size);
        if (changes.Count == 0) return 0;
        foreach (var (table, key) in changes.Select(c => ((string)c[1]!, (string)c[2]!)).Distinct())
        {
            if (table == "users") await SyncAccountAsync(sql, key, ct);
            if (table == "post_tags")
                foreach (var tag in await sql.RowsAsync("SELECT \"Name\" FROM \"post_tags\" WHERE \"Id\" = @p0", ct, key))
                    await sql.ExecuteAsync(
                        "UPDATE \"post_tags\" SET \"NormalizedName\" = @p1 WHERE \"Id\" = @p0 AND \"SchoolId\" IS NOT NULL AND \"NormalizedName\" <> @p1",
                        ct, key, PostTagModel.Normalize((string)tag[0]!));
            foreach (var owner in MediaOwners.Where(o => o.Table == table))
            {
                var row = (await sql.RowsAsync(
                    $"SELECT \"{owner.Url}\", \"{owner.Member}\" FROM \"{owner.Table}\" WHERE \"{owner.Key}\" = @p0", ct, key))
                    .FirstOrDefault();
                await ReplaceReferencesAsync(sql, owner.OwnerType, key, ParseUrls(row?[0]), row?[1] as string ?? "", ct);
            }
        }

        await sql.ExecuteAsync(
            $"UPDATE \"school_change_log\" SET \"ProcessedBatchId\" = @p0 WHERE \"Seq\" IN ({string.Join(',', changes.Select(c => Convert.ToInt64(c[0])))})",
            ct, batchId);
        return changes.Count;
    }

    private static async Task SyncAccountAsync(Sql sql, string account, CancellationToken ct)
    {
        await sql.ExecuteAsync($"""
            UPDATE "school_members" SET ("Status", "Role", "Name", "Avatar", "Info", "PushSettings") =
                (SELECT {StatusOf}, {RoleOf}, u."Name", u."Avatar", u."Info", u."PushSettings" FROM "users" u WHERE u."id" = @p0)
            WHERE "AccountId" = @p0 AND "SchoolId" = @p1 AND "JoinSource" = 'Legacy'
              AND EXISTS (SELECT 1 FROM "users" u WHERE u."id" = @p0)
            """, ct, account, XauatSchool.Id);
        foreach (var (column, ns) in Providers)
            await sql.ExecuteAsync($"""
                DELETE FROM "external_identities" WHERE "AccountId" = @p0 AND "Namespace" = @p1 AND "Source" = @p2
                  AND NOT EXISTS (SELECT 1 FROM "users" u WHERE u."id" = @p0 AND u."{column}" = "external_identities"."Subject")
                """, ct, account, ns, IdentitySource);
        // 旧版直接删除账号时成员随外键级联删除；附件记录保留，只解除已不存在的成员。
        await sql.ExecuteAsync("""
            UPDATE "attachments" SET "MemberId" = NULL WHERE "MemberId" = @p0
              AND NOT EXISTS (SELECT 1 FROM "school_members" m WHERE m."Id" = @p0)
            """, ct, account);
        await sql.ExecuteAsync("""
            UPDATE "reports" SET
                "ReporterMemberId" = (SELECT m."Id" FROM "school_members" m WHERE m."Id" = "reports"."ReporterUserId"),
                "ReviewerMemberId" = (SELECT m."Id" FROM "school_members" m WHERE m."Id" = "reports"."ReviewedByUserId")
            WHERE "SchoolId" IS NOT NULL AND ("ReporterMemberId" = @p0 OR "ReviewerMemberId" = @p0)
              AND NOT EXISTS (SELECT 1 FROM "school_members" m WHERE m."Id" = @p0)
            """, ct, account);
    }

    private static async Task<SchoolReconciliationTable> ReconcileTableAsync(Sql sql, string batchId,
        (string Table, string Key1, string? Key2) table, CancellationToken ct)
    {
        var (name, key1, key2) = table;
        // 预期集合 = 批次基线 + 之后已提交的增改 - 之后最终被删除的键。
        var expected = $"""
            WITH "last" AS (
                SELECT l."Key1", l."Key2", l."Op" FROM "school_change_log" l
                JOIN (SELECT "Key1", "Key2", MAX("Seq") AS "Seq" FROM "school_change_log"
                      WHERE "TableName" = '{name}' AND "BaselineBatchId" IS NULL GROUP BY "Key1", "Key2") n ON n."Seq" = l."Seq"
            ), "expected" AS (
                SELECT b."Key1", b."Key2" FROM "school_backfill_baseline" b
                WHERE b."BatchId" = @p0 AND b."TableName" = '{name}' AND NOT EXISTS
                    (SELECT 1 FROM "last" d WHERE d."Op" = 'D' AND d."Key1" = b."Key1" AND d."Key2" = b."Key2")
                UNION SELECT "Key1", "Key2" FROM "last" WHERE "Op" <> 'D'
            ), "actual" AS (
                SELECT CAST("{key1}" AS TEXT) AS "Key1", {(key2 == null ? "''" : $"CAST(\"{key2}\" AS TEXT)")} AS "Key2" FROM "{name}"
            )
            """;
        // 账号本身没有归属列，以是否存在对应成员代替。
        var nullSchool = name == "users"
            ? "SELECT COUNT(*) FROM \"users\" u WHERE NOT EXISTS (SELECT 1 FROM \"school_members\" m WHERE m.\"AccountId\" = u.\"id\" AND m.\"SchoolId\" = @p0)"
            : $"SELECT COUNT(*) FROM \"{name}\" WHERE \"SchoolId\" IS NULL AND @p0 <> ''";
        var otherSchool = name == "users"
            ? "SELECT COUNT(*) FROM \"school_members\" WHERE \"SchoolId\" <> @p0"
            : $"SELECT COUNT(*) FROM \"{name}\" WHERE \"SchoolId\" <> @p0";
        return new SchoolReconciliationTable(name,
            await sql.ScalarAsync(expected + " SELECT COUNT(*) FROM \"expected\"", ct, batchId),
            await sql.ScalarAsync($"SELECT COUNT(*) FROM \"{name}\"", ct),
            await sql.ScalarAsync(nullSchool, ct, XauatSchool.Id),
            await sql.ScalarAsync(otherSchool, ct, XauatSchool.Id),
            await sql.KeysAsync(expected + $" SELECT \"Key1\", \"Key2\" FROM \"expected\" EXCEPT SELECT \"Key1\", \"Key2\" FROM \"actual\" ORDER BY 1, 2 LIMIT {EvidenceLimit}", ct, batchId),
            await sql.KeysAsync(expected + $" SELECT \"Key1\", \"Key2\" FROM \"actual\" EXCEPT SELECT \"Key1\", \"Key2\" FROM \"expected\" ORDER BY 1, 2 LIMIT {EvidenceLimit}", ct, batchId));
    }

    private static async Task<Dictionary<string, IReadOnlyList<string>>> CollectBlockersAsync(Sql sql,
        SchoolBackfillOptions run, CancellationToken ct)
    {
        var checks = new Dictionary<string, string>
        {
            ["unprocessed-changes"] = "SELECT \"TableName\", \"Key1\" FROM \"school_change_log\" WHERE \"ProcessedBatchId\" IS NULL",
            ["account-without-member"] = "SELECT u.\"id\" FROM \"users\" u WHERE NOT EXISTS (SELECT 1 FROM \"school_members\" m WHERE m.\"AccountId\" = u.\"id\" AND m.\"Id\" = u.\"id\" AND m.\"JoinSource\" = 'Legacy')",
            ["member-without-account"] = "SELECT m.\"Id\" FROM \"school_members\" m WHERE m.\"JoinSource\" <> 'Legacy' OR NOT EXISTS (SELECT 1 FROM \"users\" u WHERE u.\"id\" = m.\"AccountId\")",
            ["member-mapping-mismatch"] = $"SELECT u.\"id\" FROM \"users\" u JOIN \"school_members\" m ON m.\"AccountId\" = u.\"id\" WHERE m.\"Status\" <> {StatusOf} OR m.\"Role\" <> {RoleOf} OR m.\"Name\" <> u.\"Name\" OR m.\"Avatar\" <> u.\"Avatar\" OR m.\"Info\" <> u.\"Info\" OR m.\"VerifiedAt\" IS NOT NULL",
            ["post-author-missing"] = Missing("posts", "Id", "UserId", "school_members"),
            ["post-tag-missing"] = Missing("posts", "Id", "TagId", "post_tags"),
            ["comment-author-missing"] = Missing("comments", "Id", "UserId", "school_members"),
            ["comment-post-missing"] = Missing("comments", "Id", "PostId", "posts"),
            ["comment-parent-missing"] = Missing("comments", "Id", "ParentCommentId", "comments"),
            ["comment-parent-cross-post"] = "SELECT c.\"Id\" FROM \"comments\" c JOIN \"comments\" p ON p.\"Id\" = c.\"ParentCommentId\" WHERE p.\"PostId\" <> c.\"PostId\"",
            ["teacher-comment-author-missing"] = Missing("teacher_comments", "Key", "UserId", "school_members"),
            ["notification-recipient-missing"] = Missing("notifications", "Id", "UserId", "school_members"),
            ["duplicate-normalized-tag"] = "SELECT t.\"Id\" FROM \"post_tags\" t WHERE EXISTS (SELECT 1 FROM \"post_tags\" o WHERE o.\"Id\" <> t.\"Id\" AND o.\"NormalizedName\" = t.\"NormalizedName\")",
            ["report-actor-unmapped"] = "SELECT r.\"Id\" FROM \"reports\" r WHERE (r.\"ReporterMemberId\" IS NULL AND EXISTS (SELECT 1 FROM \"school_members\" m WHERE m.\"Id\" = r.\"ReporterUserId\")) OR (r.\"ReviewerMemberId\" IS NULL AND EXISTS (SELECT 1 FROM \"school_members\" m WHERE m.\"Id\" = r.\"ReviewedByUserId\"))",
            ["attachment-member-missing"] = Missing("attachments", "Id", "MemberId", "school_members")
        };
        foreach (var (table, key1, key2) in SchoolMigrationSql.LegacyTables.Where(t => t.Key2 != null))
        foreach (var column in new[] { key1, key2! })
        {
            var principal = column switch
            {
                "LikePostsId" or "DislikesPostsId" => "posts",
                "LikeCommentsId" or "DislikesCommentsId" => "comments",
                _ => "school_members"
            };
            checks[$"relation-endpoint-missing:{table}.{column}"] =
                $"SELECT x.\"{key1}\", x.\"{key2}\" FROM \"{table}\" x WHERE NOT EXISTS (SELECT 1 FROM \"{principal}\" p WHERE p.\"Id\" = x.\"{column}\")";
        }

        foreach (var (column, ns) in Providers)
        {
            checks["duplicate-external-identity:" + column] =
                $"SELECT u.\"id\" FROM \"users\" u WHERE u.\"{column}\" <> '' AND EXISTS (SELECT 1 FROM \"users\" d WHERE d.\"{column}\" = u.\"{column}\" AND d.\"id\" <> u.\"id\")";
            checks["external-identity-mismatch:" + column] =
                $"SELECT u.\"id\" FROM \"users\" u WHERE u.\"{column}\" <> '' AND NOT EXISTS (SELECT 1 FROM \"users\" d WHERE d.\"{column}\" = u.\"{column}\" AND d.\"id\" <> u.\"id\") AND NOT EXISTS (SELECT 1 FROM \"external_identities\" e WHERE e.\"AccountId\" = u.\"id\" AND e.\"Namespace\" = '{ns}' AND e.\"Subject\" = u.\"{column}\")";
        }

        var result = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var (name, query) in checks) await AddAsync(name, query);

        // 平台授权清单双向差集。
        var granted = (await sql.RowsAsync(
                "SELECT \"AccountId\", \"Role\" FROM \"platform_roles\" WHERE \"RevokedAt\" IS NULL", ct))
            .Select(r => $"{r[0]}->{r[1]}").ToHashSet();
        var authorized = run.AuthorizedPlatformRoles.Select(r => $"{r.AccountId}->{r.Role}").ToHashSet();
        if (granted.Except(authorized).ToList() is { Count: > 0 } extra) result["platform-role-unauthorized"] = extra;
        if (authorized.Except(granted).ToList() is { Count: > 0 } absent) result["platform-role-missing"] = absent;
        return result;

        async Task AddAsync(string name, string query)
        {
            var keys = await sql.KeysAsync($"{query} ORDER BY 1 LIMIT {EvidenceLimit}", ct);
            if (keys.Count > 0) result[name] = keys;
        }
    }

    private static string Missing(string table, string key, string column, string principal) =>
        $"SELECT x.\"{key}\" FROM \"{table}\" x WHERE x.\"{column}\" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM \"{principal}\" p WHERE p.\"Id\" = x.\"{column}\")";

    /// <summary>不影响外键的历史异常：只登记，不修复也不阻塞。</summary>
    private static async Task<Dictionary<string, IReadOnlyList<string>>> CollectAnomaliesAsync(Sql sql, CancellationToken ct)
    {
        var checks = new Dictionary<string, string>
        {
            ["report-target-missing"] = $"""
                SELECT r."Id" FROM "reports" r WHERE
                    (r."TargetType" = {(int)ReportTargetType.Post} AND NOT EXISTS (SELECT 1 FROM "posts" p WHERE p."Id" = r."TargetId")) OR
                    (r."TargetType" = {(int)ReportTargetType.Comment} AND NOT EXISTS (SELECT 1 FROM "comments" c WHERE c."Id" = r."TargetId")) OR
                    (r."TargetType" = {(int)ReportTargetType.User} AND NOT EXISTS (SELECT 1 FROM "users" u WHERE u."id" = r."TargetId"))
                """,
            ["report-actor-deleted"] = "SELECT r.\"Id\" FROM \"reports\" r WHERE r.\"ReporterMemberId\" IS NULL OR (r.\"ReviewedByUserId\" IS NOT NULL AND r.\"ReviewerMemberId\" IS NULL)",
            ["attachment-external-link"] = "SELECT \"Id\" FROM \"attachments\" WHERE \"IsExternal\"",
            ["duplicate-email"] = Duplicate("Email"),
            ["duplicate-phone"] = Duplicate("Phone")
        };
        var result = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var (name, query) in checks)
            if (await sql.KeysAsync($"{query} ORDER BY 1 LIMIT {EvidenceLimit}", ct) is { Count: > 0 } keys)
                result[name] = keys;
        return result;

        static string Duplicate(string column) =>
            $"SELECT u.\"id\" FROM \"users\" u WHERE u.\"{column}\" <> '' AND EXISTS (SELECT 1 FROM \"users\" d WHERE d.\"{column}\" = u.\"{column}\" AND d.\"id\" <> u.\"id\")";
    }

    private static async Task<Dictionary<string, long>> CollectStatisticsAsync(Sql sql, CancellationToken ct)
    {
        var result = new Dictionary<string, long>();
        foreach (var (name, table, column) in new[]
                 {
                     ("accounts-active", "users", "IsActive"), ("posts-reviewed", "posts", "IsReview"),
                     ("comments-reviewed", "comments", "IsReview"), ("teacher-comments-reviewed", "teacher_comments", "IsReview"),
                     ("notifications-read", "notifications", "IsRead"), ("tags-active", "post_tags", "IsActive"),
                     ("sensitive-words-enabled", "sensitive_words", "IsEnabled")
                 })
            result[name] = await sql.ScalarAsync($"SELECT COUNT(*) FROM \"{table}\" WHERE \"{column}\"", ct);
        // 旧版建号不验证联系方式。这些账号不能用验证码或第三方登录，须由本人登录后验证或找回认领；歧义项须人工处理。
        foreach (var (name, contact, verified) in new[] { ("email", "lower(\"Email\")", "\"IsEmailVerified\""), ("phone", "\"Phone\"", "\"IsPhoneVerified\"") })
        {
            result[$"accounts-{name}-unverified"] = await sql.ScalarAsync($"SELECT COUNT(*) FROM \"users\" WHERE {contact} <> '' AND NOT {verified}", ct);
            result["contacts-unverified-ambiguous"] = result.GetValueOrDefault("contacts-unverified-ambiguous") + await sql.ScalarAsync(
                $"SELECT COUNT(*) FROM (SELECT {contact} AS c FROM \"users\" WHERE {contact} <> '' GROUP BY {contact} HAVING COUNT(*) > 1 AND SUM(CASE WHEN {verified} THEN 1 ELSE 0 END) = 0) x", ct);
        }

        foreach (var table in new[] { "school_members", "external_identities", "platform_roles", "attachments", "attachment_references" })
            result[table] = await sql.ScalarAsync($"SELECT COUNT(*) FROM \"{table}\"", ct);
        foreach (var row in await sql.RowsAsync("SELECT \"Status\", COUNT(*) FROM \"reports\" GROUP BY \"Status\"", ct))
            result[$"reports-{(ReportStatus)Convert.ToInt32(row[0])}"] = Convert.ToInt64(row[1]);
        return result;
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>参数化命令的最小封装；表名与列名只来自本类常量。</summary>
    private sealed class Sql(DbConnection connection, DbTransaction transaction)
    {
        private DbCommand Command(string text, object?[] parameters)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = text;
            command.CommandTimeout = 300;
            for (var i = 0; i < parameters.Length; i++)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@p" + i;
                parameter.Value = parameters[i] ?? DBNull.Value;
                command.Parameters.Add(parameter);
            }

            return command;
        }

        public async Task<long> ExecuteAsync(string text, CancellationToken ct, params object?[] parameters)
        {
            await using var command = Command(text, parameters);
            return await command.ExecuteNonQueryAsync(ct);
        }

        public async Task<long> ScalarAsync(string text, CancellationToken ct, params object?[] parameters)
        {
            await using var command = Command(text, parameters);
            return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
        }

        public async Task<List<object?[]>> RowsAsync(string text, CancellationToken ct, params object?[] parameters)
        {
            await using var command = Command(text, parameters);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<object?[]>();
            while (await reader.ReadAsync(ct))
            {
                var row = new object?[reader.FieldCount];
                for (var i = 0; i < row.Length; i++) row[i] = await reader.IsDBNullAsync(i, ct) ? null : reader.GetValue(i);
                rows.Add(row);
            }

            return rows;
        }

        public async Task<List<string>> KeysAsync(string text, CancellationToken ct, params object?[] parameters) =>
            (await RowsAsync(text, ct, parameters))
            .Select(r => string.Join("->", r.Select(v => v?.ToString() ?? "").Where(v => v.Length > 0))).ToList();
    }
}
