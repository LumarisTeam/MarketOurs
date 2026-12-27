using System.Text.Encodings.Web;
using System.Text.Json;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.WebAPI.Schools;

/// <summary>
/// school-migrate 命令：由单一操作者逐步执行 expand → backfill → reconcile → tighten，任何一步都不会自动进入下一步。
/// 数据库必须显式给出并以 --confirm 重复其名称，不读取 .env、SQL 环境变量或应用配置。
/// </summary>
public static class SchoolMigrateCommand
{
    private const string Usage = """
        school-migrate <expand|backfill|reconcile|tighten|grant-platform-admins> (--sqlite <file> | --postgres-env <VARIABLE>)
                       --confirm <file name | database name> [--batch <id>] [--batch-size <n>]
                       [--reviewer <name>] [--platform-admins <accountId,...>]
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
    {
        try
        {
            if (args.Length == 0) throw new ArgumentException(Usage);
            var values = Parse(args[1..]);
            var options = Connect(values);
            var batch = values.GetValueOrDefault("batch");
            switch (args[0])
            {
                case "expand":
                    await SchoolSchema.ExpandAsync(options, cancellationToken);
                    await output.WriteLineAsync("expanded");
                    return 0;
                case "backfill":

                    await new SchoolBackfillService(options).RunAsync(Options() with
                    {
                        AfterChunk = (step, count) => output.WriteLineAsync($"{step}: {count}")
                    }, cancellationToken);
                    await output.WriteLineAsync("backfill finished; run reconcile after stopping writers");
                    return 0;
                case "reconcile":
                    var report = await new SchoolBackfillService(options).ReconcileAsync(Options(), cancellationToken);
                    await output.WriteLineAsync(JsonSerializer.Serialize(report, new JsonSerializerOptions
                    {
                        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    }));
                    return report.Passed ? 0 : 2;
                case "tighten":
                    if (values.TryGetValue("sqlite", out var source))
                    {
                        // SQLite 收紧不是单一事务，先用在线备份保存可恢复副本。
                        var backup = $"{source}.pre-tighten-{DateTime.UtcNow:yyyyMMddHHmmss}";
                        await using var from = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source }.ConnectionString);
                        await using var to = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backup }.ConnectionString);
                        await from.OpenAsync(cancellationToken);
                        await to.OpenAsync(cancellationToken);
                        from.BackupDatabase(to);
                        await output.WriteLineAsync($"backup: {backup}");
                    }

                    await SchoolSchema.TightenAsync(options, cancellationToken);
                    await output.WriteLineAsync("tightened");
                    return 0;
                case "grant-platform-admins":
                    // 首批平台管理员只来自部署时明确提供的账号清单，不按角色或注册顺序推断。
                    var ids = AdminIds();
                    if (ids.Count == 0) throw new ArgumentException("--platform-admins 必填");
                    var granted = await new AccountStore(new MarketContextPool(options, 1)).GrantPlatformAdminsAsync(ids,
                        values.GetValueOrDefault("reviewer") ?? throw new ArgumentException("--reviewer 必填"), "deployment-list", cancellationToken);
                    await output.WriteLineAsync($"granted: {granted}");
                    return 0;
                default:
                    throw new ArgumentException(Usage);
            }

            List<string> AdminIds() => values.GetValueOrDefault("platform-admins", "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

            SchoolBackfillOptions Options() => new(
                batch ?? throw new ArgumentException("--batch 必填，续跑时使用同一批次号"),
                values.TryGetValue("batch-size", out var size) ? int.Parse(size) : 500)
            {
                Reviewer = values.GetValueOrDefault("reviewer"),
                AuthorizedPlatformRoles = AdminIds().Select(id => (id, PlatformRole.PlatformAdmin)).ToList()
            };
        }
        catch (Exception ex)
        {
            // 只输出类型与消息；连接串不会出现在消息中。
            await output.WriteLineAsync($"FAILED {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static Dictionary<string, string> Parse(string[] args)
    {
        if (args.Length % 2 != 0) throw new ArgumentException(Usage);
        var values = new Dictionary<string, string>();
        for (var i = 0; i < args.Length; i += 2)
            if (args[i] is not ("--sqlite" or "--postgres-env" or "--confirm" or "--batch" or "--batch-size" or "--reviewer"
                    or "--platform-admins") || !values.TryAdd(args[i][2..], args[i + 1]))
                throw new ArgumentException(Usage);
        return values;
    }

    private static DbContextOptions<MarketContext> Connect(Dictionary<string, string> values)
    {
        var builder = new DbContextOptionsBuilder<MarketContext>();
        string name;
        if (values.TryGetValue("sqlite", out var file) && !values.ContainsKey("postgres-env"))
        {
            if (!File.Exists(file)) throw new ArgumentException("SQLite 文件不存在");
            name = Path.GetFileName(file);
            builder.UseSqlite(new SqliteConnectionStringBuilder { DataSource = file }.ConnectionString)
                .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        }
        else if (values.TryGetValue("postgres-env", out var variable) && file == null)
        {
            var connection = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrWhiteSpace(connection)) throw new ArgumentException($"环境变量 {variable} 为空");
            name = new Npgsql.NpgsqlConnectionStringBuilder(connection).Database ?? "";
            builder.UseNpgsql(connection, o => o.UseParadeDb().CommandTimeout(0));
        }
        else
        {
            throw new ArgumentException(Usage);
        }

        if (string.IsNullOrEmpty(name) || values.GetValueOrDefault("confirm") != name)
            throw new ArgumentException("--confirm 必须与目标数据库名称完全一致");
        return builder.Options;
    }
}
