using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketOurs.Test.Integration;

/// <summary>
/// M0 / T02 / V01 真实临时容器环境核验测试：
/// 位于 MarketOurs.Test.Integration（TestAssemblySetup [SetUpFixture] 作用域）内，
/// 继承 IntegrationTestBase 并强制不可跳过（RequireIntegrationGate = true）。
/// 仅读取 Testcontainers 临时容器 metadata 并核验真实 PostgreSQL + ParadeDB + Redis 版本、随机端口与实际 EF Core 迁移，
/// 不虚构版本，不接触生产或共享实例。
/// </summary>
[TestFixture]
[Category("Integration")]
[Category("MultiSchoolEnvironment")]
public class MultiSchoolEnvironmentIntegrationTests : IntegrationTestBase
{
    protected override bool RequireIntegrationGate => true;

    [Test]
    public async Task V01_RealEphemeralContainers_RecordValidVersionsRandomPortsAndMigrations()
    {
        var state = TestAssemblySetup.EnvironmentState;
        var metadata = TestAssemblySetup.ContainerMetadata;

        Assert.That(state.IsReady, Is.True, "临时容器环境必须处于 Ready 状态");
        Assert.That(state.FailureKind, Is.EqualTo(IntegrationSetupFailureKind.None));
        Assert.That(metadata, Is.Not.Null, "TestAssemblySetup.ContainerMetadata 不能为空");

        var gateDecision = IntegrationGateEvaluator.Evaluate(state, requireIntegration: true);

        await using var context = CreateContext();
        var definedMigrations = context.Database.GetMigrations().ToList();
        var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync()).ToList();
        var pendingMigrations = (await context.Database.GetPendingMigrationsAsync()).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(gateDecision.Action, Is.EqualTo(IntegrationGateAction.Allow));
            Assert.That(gateDecision.DiagnosticCode, Is.EqualTo("INTEGRATION_READY"));

            Assert.That(metadata!.PostgresImage, Is.EqualTo(TestAssemblySetup.DefaultPostgresImage));
            Assert.That(metadata.RedisImage, Is.EqualTo(TestAssemblySetup.DefaultRedisImage));

            // 真实 PostgreSQL 版本断言（禁止合成或未知占位符）
            Assert.That(metadata.PostgresServerVersion, Does.Contain("PostgreSQL").IgnoreCase);
            Assert.That(metadata.PostgresServerVersion, Does.Not.Contain("synthetic").IgnoreCase);
            Assert.That(metadata.PostgresServerVersion, Does.Not.EqualTo("unknown").IgnoreCase);

            // 真实 ParadeDB 扩展断言
            Assert.That(metadata.ParadeDbExtensionVersion, Does.Not.EqualTo("not-installed").IgnoreCase);
            Assert.That(metadata.ParadeDbExtensionVersion, Does.Not.EqualTo("unknown").IgnoreCase);
            Assert.That(
                metadata.ParadeDbExtensionVersion.Contains("pg_search=", StringComparison.OrdinalIgnoreCase) ||
                metadata.ParadeDbExtensionVersion.Contains("paradedb=", StringComparison.OrdinalIgnoreCase),
                Is.True,
                $"ParadeDB 扩展版本格式异常: {metadata.ParadeDbExtensionVersion}");

            // 真实 Redis 版本断言
            Assert.That(Version.TryParse(metadata.RedisServerVersion, out var parsedRedisVersion), Is.True,
                $"Redis 版本不可解析: {metadata.RedisServerVersion}");
            Assert.That(parsedRedisVersion!.Major, Is.GreaterThan(0));

            // 随机映射端口断言（不得复用默认 5432/6379）
            Assert.That(metadata.PostgresHostPort, Is.InRange(1, 65535));
            Assert.That(metadata.PostgresHostPort, Is.Not.EqualTo(5432));
            Assert.That(metadata.RedisHostPort, Is.InRange(1, 65535));
            Assert.That(metadata.RedisHostPort, Is.Not.EqualTo(6379));

            // 实际 EF Core 迁移与 metadata 一致
            Assert.That(definedMigrations, Is.Not.Empty);
            Assert.That(pendingMigrations, Is.Empty, "临时容器不应存在未应用的 EF Core 迁移");
            Assert.That(appliedMigrations, Is.EqualTo(definedMigrations));
            Assert.That(metadata.AppliedMigrations, Is.EqualTo(appliedMigrations));
        });
    }

    [Test]
    public async Task V01_RealEphemeralPostgresAndRedis_VerifyLiveConnectivityAndParadeDbExtension()
    {
        var metadata = TestAssemblySetup.ContainerMetadata;
        Assert.That(metadata, Is.Not.Null);

        // 直接查询临时 PostgreSQL 实例，验证与 metadata 一致
        await using var pgConn = new NpgsqlConnection(TestAssemblySetup.DbConnectionString);
        await pgConn.OpenAsync();

        string? livePgVersion;
        await using (var verCmd = pgConn.CreateCommand())
        {
            verCmd.CommandText = "SELECT version();";
            livePgVersion = Convert.ToString(await verCmd.ExecuteScalarAsync());
        }

        var liveExtensions = new List<string>();
        await using (var extCmd = pgConn.CreateCommand())
        {
            extCmd.CommandText = """
                SELECT extname || '=' || extversion
                FROM pg_extension
                WHERE extname IN ('pg_search', 'paradedb')
                ORDER BY extname;
                """;
            await using var reader = await extCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                liveExtensions.Add(reader.GetString(0));
            }
        }

        // 直接探测临时 Redis 实例，验证版本与端口一致
        using var redis = CreateRedisConnection();
        var pingLatency = await redis.GetDatabase().PingAsync();
        var endpoint = redis.GetEndPoints().Single();
        var liveRedisVersion = redis.GetServer(endpoint).Version.ToString();

        Assert.Multiple(() =>
        {
            Assert.That(livePgVersion, Is.EqualTo(metadata!.PostgresServerVersion));
            Assert.That(liveExtensions, Is.Not.Empty, "临时 PostgreSQL 实例未安装 ParadeDB 扩展");
            Assert.That(string.Join(", ", liveExtensions), Is.EqualTo(metadata.ParadeDbExtensionVersion));

            Assert.That(pingLatency, Is.GreaterThanOrEqualTo(TimeSpan.Zero));
            Assert.That(liveRedisVersion, Is.EqualTo(metadata.RedisServerVersion));
            Assert.That(endpoint.ToString(), Does.EndWith($":{metadata.RedisHostPort}"));
        });
    }
}
