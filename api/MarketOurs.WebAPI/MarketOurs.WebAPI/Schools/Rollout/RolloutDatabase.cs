using System.Data.Common;
using System.Globalization;
using MarketOurs.Data;
using MarketOurs.Data.Schools;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.WebAPI.Schools.Rollout;

/// <summary>
/// 命令行明确指定并复述名称的数据库。只读会话由数据库自身强制（SQLite Mode=ReadOnly，PostgreSQL default_transaction_read_only），
/// 不依赖调用方自觉。
/// </summary>
public sealed class RolloutDatabase
{
    /// <summary>合成演练副本的标记表。带标记的库只能做合成演练，不带标记的库不能做演练。</summary>
    public const string MarkerTable = OfflineRolloutMaintenance.MarkerTable;

    private readonly string _connection;

    public bool IsSqlite { get; }
    public string Name { get; }
    public DbContextOptions<MarketContext> Options { get; }

    private RolloutDatabase(bool sqlite, string connection, string name)
    {
        (IsSqlite, _connection, Name) = (sqlite, connection, name);
        var builder = new DbContextOptionsBuilder<MarketContext>();
        if (sqlite) builder.UseSqlite(connection).ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        else builder.UseNpgsql(connection, o => o.UseParadeDb().CommandTimeout(0));
        Options = builder.Options;
    }

    public static RolloutDatabase Open(string? sqlite, string? postgresVariable, string? confirm, bool readOnly)
    {
        RolloutDatabase database;
        if (sqlite != null && postgresVariable == null) database = Sqlite(sqlite, readOnly);
        else if (postgresVariable != null && sqlite == null)
        {
            var connection = Environment.GetEnvironmentVariable(postgresVariable);
            if (string.IsNullOrWhiteSpace(connection)) throw new ArgumentException($"环境变量 {postgresVariable} 为空");
            database = Postgres(connection, readOnly);
        }
        else throw new ArgumentException("必须且只能指定 --sqlite 或 --postgres-env");

        if (string.IsNullOrEmpty(database.Name) || confirm != database.Name) throw new ArgumentException("--confirm 必须与目标数据库名称完全一致");
        return database;
    }

    public static RolloutDatabase Sqlite(string file, bool readOnly, bool create = false)
    {
        if (!create && !File.Exists(file)) throw new ArgumentException("SQLite 文件不存在");
        var mode = readOnly ? SqliteOpenMode.ReadOnly : create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite;
        return new RolloutDatabase(true, new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(file), Mode = mode, Pooling = false }.ConnectionString, Path.GetFileName(file));
    }

    public static RolloutDatabase Postgres(string connection, bool readOnly)
    {
        var builder = new NpgsqlConnectionStringBuilder(connection) { Pooling = false };
        if (readOnly) builder.Options = $"{builder.Options} -c default_transaction_read_only=on".Trim();
        return new RolloutDatabase(false, builder.ConnectionString, builder.Database ?? "");
    }

    public string SqliteFile => new SqliteConnectionStringBuilder(_connection).DataSource;
    internal NpgsqlConnectionStringBuilder PostgresSettings => new(_connection);

    public async Task<DbConnection> OpenAsync(CancellationToken ct = default)
    {
        DbConnection connection = IsSqlite ? new SqliteConnection(_connection) : new NpgsqlConnection(_connection);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task<List<string?[]>> RowsAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, value);
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string?[]>();
        while (await reader.ReadAsync())
            rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? null : Format(reader.GetValue(i))).ToArray());
        return rows;
    }

    public async Task<long> CountAsync(string sql, params (string Name, object Value)[] parameters) =>
        long.Parse((await RowsAsync(sql, parameters)).Single()[0]!, CultureInfo.InvariantCulture);

    public async Task<int> ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<HashSet<string>> TablesAsync() => (await RowsAsync(IsSqlite
            ? "SELECT name FROM sqlite_master WHERE type = 'table'"
            : "SELECT table_name FROM information_schema.tables WHERE table_schema = current_schema() AND table_type = 'BASE TABLE'"))
        .Select(r => r[0]!).ToHashSet();

    public async Task<List<string>> ColumnsAsync(string table)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM \"{table}\" WHERE 1 = 0";
        await using var reader = await command.ExecuteReaderAsync();
        return Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
    }

    public async Task<IReadOnlyList<string>> AppliedMigrationsAsync()
    {
        if (!(await TablesAsync()).Contains("__EFMigrationsHistory")) return [];
        return (await RowsAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\"")).Select(r => r[0]!).ToList();
    }

    public IReadOnlyList<string> KnownMigrations() => OfflineRolloutMaintenance.KnownMigrations(Options);

    private static string Format(object value) => value switch
    {
        string[] array => "[" + string.Join(",", array) + "]",
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}
