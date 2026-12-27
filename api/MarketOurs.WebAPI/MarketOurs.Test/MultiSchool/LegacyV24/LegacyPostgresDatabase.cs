using MarketOurs.Test.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.Test.MultiSchool.LegacyV24;

/// <summary>在测试程序集自己的临时 PostgreSQL 容器中新建独立数据库，并只执行 24 个旧迁移。</summary>
public sealed class LegacyPostgresDatabase : IAsyncDisposable
{
    private readonly string _name;
    public string ConnectionString { get; }

    private LegacyPostgresDatabase(string name)
    {
        _name = name;
        ConnectionString = new NpgsqlConnectionStringBuilder(TestAssemblySetup.DbConnectionString) { Database = name }.ConnectionString;
    }

    public static async Task<LegacyPostgresDatabase> CreateAsync(bool migrate = true)
    {
        var database = new LegacyPostgresDatabase("legacy_" + Guid.NewGuid().ToString("N"));
        await AdministerAsync($"CREATE DATABASE {database._name}");
        if (migrate)
        {
            await using var context = database.CreateContext();
            await context.Database.MigrateAsync();
        }

        return database;
    }

    public LegacyMarketContext CreateContext() => new(new DbContextOptionsBuilder<LegacyMarketContext>()
        .UseNpgsql(ConnectionString, o => o.UseParadeDb())
        .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)).Options);

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await AdministerAsync($"DROP DATABASE IF EXISTS {_name} WITH (FORCE)");
    }

    private static async Task AdministerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(TestAssemblySetup.DbConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
