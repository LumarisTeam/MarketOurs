using System.Data.Common;
using System.Globalization;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.Test.MultiSchool;
using MarketOurs.Test.MultiSchool.LegacyV24;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

public enum Provider { Sqlite, Postgres }

/// <summary>
/// 每个用例独立的合成数据库：临时 SQLite 文件，或测试容器内新建的 PostgreSQL 数据库。只使用真实迁移。
/// </summary>
public sealed class SchoolDatabase : IAsyncDisposable
{
    private readonly string? _directory;
    private readonly LegacyPostgresDatabase? _postgres;
    private readonly string _connection;

    public Provider Provider { get; }
    public string ConnectionString => _connection;
    public DbContextOptions<MarketContext> Options { get; }

    private SchoolDatabase(Provider provider, string connection, string? directory, LegacyPostgresDatabase? postgres)
    {
        Provider = provider;
        _connection = connection;
        _directory = directory;
        _postgres = postgres;
        var builder = new DbContextOptionsBuilder<MarketContext>();
        Configure(builder);
        Options = builder.Options;
    }

    public void Configure(DbContextOptionsBuilder builder)
    {
        if (Provider == Provider.Postgres)
            builder.UseNpgsql(_connection, o => o.UseParadeDb());
        else
            builder.UseSqlite(_connection)
                .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }

    public static async Task<SchoolDatabase> CreateEmptyAsync(Provider provider)
    {
        if (provider == Provider.Postgres)
        {
            var postgres = await LegacyPostgresDatabase.CreateAsync(migrate: false);
            return new SchoolDatabase(provider, postgres.ConnectionString, null, postgres);
        }

        var directory = Directory.CreateTempSubdirectory("marketours-m1-").FullName;
        return new SchoolDatabase(provider, $"Data Source={Path.Combine(directory, "school.db")};Foreign Keys=True",
            directory, null);
    }

    /// <summary>按 24 个旧迁移建库，并以旧版模型写入合成历史数据。</summary>
    public static async Task<SchoolDatabase> CreateLegacyAsync(Provider provider)
    {
        var database = await CreateEmptyAsync(provider);
        await using var context = database.Legacy();
        await context.Database.MigrateAsync();
        Assert.That((await context.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(24));
        await SyntheticLegacyBaseline.SeedDeterministicSyntheticDataAsync(context);
        return database;
    }

    /// <summary>全新安装：执行全部迁移。</summary>
    public static async Task<SchoolDatabase> CreateCurrentAsync(Provider provider)
    {
        var database = await CreateEmptyAsync(provider);
        await using var context = new MarketContext(database.Options);
        await context.Database.MigrateAsync();
        return database;
    }

    /// <summary>已部署旧版本应用的会话（冻结模型）。</summary>
    public LegacyMarketContext Legacy()
    {
        var builder = new DbContextOptionsBuilder<LegacyMarketContext>()
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        if (Provider == Provider.Postgres) builder.UseNpgsql(_connection, o => o.UseParadeDb());
        else builder.UseSqlite(_connection);
        return new LegacyMarketContext(builder.Options);
    }

    public MarketContext Bound(SchoolContext school, SchoolActor? actor = null) => new MarketContext(Options).Bind(school, actor);
    public MarketContext Platform() => new MarketContext(Options).Bind(SchoolContext.PlatformWrite);
    public SchoolBackfillService Backfill() => new(Options);

    public async Task MigrateToAsync(string migration)
    {
        await using var context = new MarketContext(Options);
        await context.GetService<IMigrator>().MigrateAsync(migration);
    }

    public async Task<DbConnection> OpenAsync()
    {
        DbConnection connection = Provider == Provider.Postgres ? new NpgsqlConnection(_connection) : new SqliteConnection(_connection);
        await connection.OpenAsync();
        return connection;
    }

    public async Task<int> ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<List<string>> QueryAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
            rows.Add(string.Join(" | ", Enumerable.Range(0, reader.FieldCount).Select(i => Format(reader.GetValue(i)))));
        return rows;
    }

    public async Task<long> CountAsync(string sql) => long.Parse((await QueryAsync(sql)).Single());

    public async Task<List<string>> ColumnsAsync(string table)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM \"{table}\" WHERE 1 = 0";
        await using var reader = await command.ExecuteReaderAsync();
        return Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
    }

    /// <summary>导出 14 张旧表指定列的全部内容，用于迁移前后的双向差集。</summary>
    public async Task<Dictionary<string, List<string>>> DumpAsync(IReadOnlyDictionary<string, List<string>> columns)
    {
        var dump = new Dictionary<string, List<string>>();
        foreach (var (table, names) in columns)
            dump[table] = (await QueryAsync($"SELECT {string.Join(", ", names.Select(n => $"\"{n}\""))} FROM \"{table}\""))
                .Order(StringComparer.Ordinal).ToList();
        return dump;
    }

    public async Task<Dictionary<string, List<string>>> LegacyColumnsAsync()
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var table in SyntheticLegacyBaseline.ExpectedLegacyTables) result[table] = await ColumnsAsync(table);
        return result;
    }

    public static List<string> Difference(Dictionary<string, List<string>> before, Dictionary<string, List<string>> after) =>
        before.Keys.Union(after.Keys).SelectMany(table =>
                before.GetValueOrDefault(table, []).Except(after.GetValueOrDefault(table, [])).Select(r => $"- {table}: {r}")
                    .Concat(after.GetValueOrDefault(table, []).Except(before.GetValueOrDefault(table, [])).Select(r => $"+ {table}: {r}"))
                    .Concat(before.GetValueOrDefault(table, []).Count == after.GetValueOrDefault(table, []).Count ? [] : [$"count {table}"]))
            .ToList();

    private static string Format(object value) => value switch
    {
        DBNull => "<null>",
        string[] array => "[" + string.Join(",", array) + "]",
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    public async ValueTask DisposeAsync()
    {
        if (_postgres != null)
        {
            await _postgres.DisposeAsync();
            return;
        }

        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory!, recursive: true);
    }
}
