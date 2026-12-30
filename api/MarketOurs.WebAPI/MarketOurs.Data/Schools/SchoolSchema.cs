using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace MarketOurs.Data.Schools;

/// <summary>数据库未处于本版本要求的结构；应用必须拒绝就绪。</summary>
public sealed class SchemaNotReadyException(string message) : InvalidOperationException(message);

/// <summary>
/// 结构版本策略。应用启动只允许两种情况：全新空库的首次安装，或结构已与本版本完全一致。
/// 已有数据的库绝不会在启动时迁移；扩展、回填、对账和收紧都由操作者经独立工具逐步执行。
/// </summary>
public static class SchoolSchema
{
    public const string LegacyBaselineMigration = "20261118012846_AddCourseCommentIndex";
    public const string ExpansionMigration = "20261226163329_MultiSchoolExpansion";
    public const string TightenMigration = "20261226163350_MultiSchoolTighten";
    public const string AccountsMigration = "20261226172632_MultiSchoolAccounts";
    public const string JoinRequestsMigration = "20261230011422_SchoolJoinRequests";
    public const string BusinessMigration = "20261226183506_MultiSchoolBusiness";

    /// <summary>返回 true 表示刚完成空库安装，调用方可写入初始数据。任何异常都应终止启动。</summary>
    public static async Task<bool> EnsureReadyAsync(MarketContextPool pool, CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeaseUnbound();
        return await EnsureReadyAsync(context, cancellationToken);
    }

    internal static async Task<bool> EnsureReadyAsync(MarketContext context, CancellationToken cancellationToken = default)
    {
        if (await IsEmptyAsync(context, cancellationToken))
        {
            await context.Database.MigrateAsync(cancellationToken);
            return true;
        }

        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToHashSet();
        var known = context.Database.GetMigrations().ToList();
        var pending = known.Where(m => !applied.Contains(m)).ToList();
        if (pending.Count > 0)
            throw new SchemaNotReadyException(
                $"已有数据库缺少迁移 {string.Join(", ", pending)}。启动不会自动迁移已有数据，请先备份，" +
                "再用 school-migrate 依次执行 expand、backfill、reconcile、tighten。");
        var unknown = applied.Except(known).ToList();
        if (unknown.Count > 0)
            throw new SchemaNotReadyException($"数据库包含本版本未知的迁移 {string.Join(", ", unknown)}，拒绝以旧版本运行");

        var schools = await context.Schools.AsNoTracking()
            .Where(s => s.Id == XauatSchool.Id || s.Slug == XauatSchool.Slug)
            .Select(s => new { s.Id, s.Slug }).ToListAsync(cancellationToken);
        if (schools.Count != 1 || !XauatSchool.Matches(schools[0].Id, schools[0].Slug))
            throw new SchemaNotReadyException("学校目录中的 xauat 标识与固定值不一致");
        return false;
    }

    /// <summary>执行到扩展版本（含此前缺失的旧迁移）。只新增结构，旧版本应用可继续运行。</summary>
    public static async Task ExpandAsync(DbContextOptions<MarketContext> options, CancellationToken cancellationToken = default)
    {
        await using var context = new MarketContext(options);
        if ((await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Contains(ExpansionMigration))
            return; // 指定较早目标会触发回退，已扩展时必须直接返回。
        await context.GetService<IMigrator>().MigrateAsync(ExpansionMigration, cancellationToken);
    }

    /// <summary>
    /// 执行收紧迁移及其后的附加迁移，可对已收紧的库重复执行以升级到当前版本。PostgreSQL 在同一事务内核对对账结果并切换约束，失败则整体回滚；
    /// SQLite 需要逐表重建，不是单一事务，执行前必须备份数据库文件。
    /// </summary>
    public static async Task TightenAsync(DbContextOptions<MarketContext> options, CancellationToken cancellationToken = default)
    {
        await using var context = new MarketContext(options);
        var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);
        if (!applied.Contains(ExpansionMigration)) throw new SchemaNotReadyException("尚未扩展，不能收紧");
        try
        {
            // 收紧之后的迁移都是附加性的，一并执行到当前版本。
            await context.GetService<IMigrator>().MigrateAsync(cancellationToken: cancellationToken);
            if (context.Database.IsSqlite() && await context.Database
                    .SqlQueryRaw<long>("SELECT COUNT(*) AS \"Value\" FROM pragma_foreign_key_check").SingleAsync(cancellationToken) != 0)
                throw new SchemaNotReadyException("收紧后存在外键不一致，请恢复收紧前的备份");
        }
        finally
        {
            // 重建中途失败时，池中的 SQLite 连接可能仍关闭着外键检查。
            if (context.Database.GetDbConnection() is SqliteConnection sqlite) SqliteConnection.ClearPool(sqlite);
        }
    }

    private static async Task<bool> IsEmptyAsync(MarketContext context, CancellationToken ct)
    {
        if (!await context.GetService<IRelationalDatabaseCreator>().ExistsAsync(ct)) return true;
        var query = context.Database.IsNpgsql()
            ? "SELECT COUNT(*) AS \"Value\" FROM information_schema.tables WHERE table_schema = current_schema() AND table_name IN ('users', 'posts', 'schools', '__EFMigrationsHistory')"
            : "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name IN ('users', 'posts', 'schools', '__EFMigrationsHistory')";
        return await context.Database.SqlQueryRaw<long>(query).SingleAsync(ct) == 0;
    }
}
