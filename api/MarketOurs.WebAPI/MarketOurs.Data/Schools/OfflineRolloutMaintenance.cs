using System.Data.Common;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MarketOurs.Data.Schools;

/// <summary>维护操作在接触结构之前被防护拒绝。与迁移自身拒绝回退区分，调用方不得把它当作预期的业务拒绝。</summary>
public sealed class RolloutMaintenanceRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// 发布演练仅有的三项未绑定学校的维护操作：读取迁移名、读取模型表名、回退合成工作副本。
/// 不返回数据库会话，不接受 SQL；回退自行核对目标，不信任调用方已做过的检查。
/// </summary>
public static partial class OfflineRolloutMaintenance
{
    /// <summary>合成演练副本的标记表，内容为演练标识。</summary>
    public const string MarkerTable = "rehearsal_fixture_marker";

    /// <summary>工作副本的身份表，内容为副本名称与创建它的那次运行。源副本没有与自身名称相符的记录。</summary>
    public const string WorkCopyTable = "rehearsal_work_copy";

    // Docker 随机映射端口的下限；固定服务端口都低于它。
    private const int MinimumRandomPort = 32768;

    /// <summary>每种工作副本只允许回退到演练需要的那一个迁移；备份副本不在其中。</summary>
    private static readonly IReadOnlyDictionary<string, string> RollbackTargets = new Dictionary<string, string>
    {
        ["before_backfill"] = SchoolSchema.LegacyBaselineMigration,
        ["during_backfill"] = SchoolSchema.LegacyBaselineMigration,
        ["after_tighten"] = SchoolSchema.LegacyBaselineMigration,
        ["work"] = SchoolSchema.TightenMigration,
        ["dual_restored"] = SchoolSchema.TightenMigration
    };

    [GeneratedRegex("^work(?<s>[-_])(?<token>[0-9a-f]{32})\\k<s>(?<purpose>[a-z_]+)(?<db>\\.db)?\\z")]
    private static partial Regex WorkCopyName();

    /// <summary>本版本包含的迁移名。只读程序集元数据，不连接数据库。</summary>
    public static IReadOnlyList<string> KnownMigrations(DbContextOptions<MarketContext> options)
    {
        using var context = new MarketContext(options);
        return context.Database.GetMigrations().ToList();
    }

    /// <summary>当前模型的表名。只读模型元数据，不连接数据库。</summary>
    public static IReadOnlySet<string> ModelTables(DbContextOptions<MarketContext> options)
    {
        using var context = new MarketContext(options);
        return context.Model.GetEntityTypes().Select(e => e.GetTableName()).OfType<string>().ToHashSet();
    }

    /// <summary>
    /// 回退本次演练创建的工作副本。token 为演练标识，run 为本次运行标识；二者须与副本名称和库内记录全部一致。
    /// 防护不通过时抛出 <see cref="RolloutMaintenanceRefusedException"/>，不改变任何结构；存在第二校时由迁移自身拒绝。
    /// </summary>
    public static async Task RollbackWorkCopyAsync(DbContextOptions<MarketContext> options, string token, string run, string migration, CancellationToken ct = default)
    {
        await using var context = new MarketContext(options);
        var name = RequireLocalTemporary(context);
        var match = WorkCopyName().Match(name);
        if (!match.Success || match.Groups["db"].Success != context.Database.IsSqlite() || match.Groups["token"].Value != token)
            throw Refused("目标名称不是本次演练的工作副本");
        if (!RollbackTargets.TryGetValue(match.Groups["purpose"].Value, out var allowed) || allowed != migration)
            throw Refused("该副本不允许回退到指定迁移");

        await RequireIdentityAsync(context, name, token, run, ct);

        var applied = (await context.Database.GetAppliedMigrationsAsync(ct)).ToList();
        if (!applied.SequenceEqual(context.Database.GetMigrations().Take(applied.Count)) || !applied.Contains(migration) || applied[^1] == migration)
            throw Refused("迁移历史与本版本不符，或指定迁移不在当前结构之前");
        await context.GetService<IMigrator>().MigrateAsync(migration, ct);
    }

    /// <summary>目标只能是系统临时目录中的真实文件，或本机回环地址随机端口上的 PostgreSQL。返回数据库名称。</summary>
    private static string RequireLocalTemporary(MarketContext context)
    {
        var connection = context.Database.GetConnectionString() ?? throw Refused("目标没有连接信息");
        if (context.Database.IsSqlite())
        {
            var file = new SqliteConnectionStringBuilder(connection).DataSource;
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
            if (!Path.IsPathFullyQualified(file) || Path.GetFullPath(file) != file || !file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw Refused("目标不在系统临时目录");
            if (!File.Exists(file)) throw Refused("目标文件不存在");
            for (var path = file; path != null && path.Length > root.Length; path = Path.GetDirectoryName(path))
                if (new FileInfo(path).LinkTarget != null) throw Refused("目标路径含符号链接");
            return Path.GetFileName(file);
        }

        if (!context.Database.IsNpgsql()) throw Refused("不支持的数据库");
        var settings = new NpgsqlConnectionStringBuilder(connection);
        if (settings.Host is not { } host || host != "localhost" && !(IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address)))
            throw Refused("目标不在本机回环地址");
        if (settings.Port < MinimumRandomPort) throw Refused("目标不是随机映射端口");
        return settings.Database ?? "";
    }

    private static async Task RequireIdentityAsync(MarketContext context, string name, string token, string run, CancellationToken ct)
    {
        await context.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = context.Database.GetDbConnection();
            if (await SingleRowAsync(connection, $"SELECT \"Token\" FROM \"{MarkerTable}\"", ct) is not [var marker] || marker != token)
                throw Refused("目标缺少与名称一致的合成标记");
            if (run.Length == 0 || await SingleRowAsync(connection, $"SELECT \"Name\", \"Run\" FROM \"{WorkCopyTable}\"", ct) is not [var copy, var creator] || copy != name || creator != run)
                throw Refused("目标不是本次运行创建的副本");
        }
        catch (DbException)
        {
            throw Refused("目标缺少合成标记或副本身份");
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    /// <summary>恰好一行时返回各列文本，否则为空。</summary>
    private static async Task<string[]?> SingleRowAsync(DbConnection connection, string constantSql, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = constantSql;
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var row = Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i).ToString() ?? "").ToArray();
        return await reader.ReadAsync(ct) ? null : row;
    }

    private static RolloutMaintenanceRefusedException Refused(string message) => new(message);
}
