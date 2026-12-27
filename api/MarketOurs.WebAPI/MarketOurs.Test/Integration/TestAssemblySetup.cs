using System.Net.Sockets;
using MarketOurs.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;
using StackExchange.Redis;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace MarketOurs.Test.Integration;

[SetUpFixture]
public class TestAssemblySetup
{
    public const string DefaultPostgresImage = "paradedb/paradedb:latest";
    public const string DefaultRedisImage = "redis:alpine";

    private static RedisContainer? _redisContainer;
    private static PostgreSqlContainer? _postgreSqlContainer;

    public static IntegrationEnvironmentState EnvironmentState { get; private set; } =
        IntegrationEnvironmentState.NotInitialized();

    public static bool IsDockerAvailable => EnvironmentState.IsReady;
    public static IntegrationSetupFailureKind FailureKind => EnvironmentState.FailureKind;
    public static string? FailureMessage => EnvironmentState.FailureMessage;
    public static IntegrationContainerMetadata? ContainerMetadata => EnvironmentState.ContainerMetadata;
    public static bool IsStrictGateEnabled => IntegrationGateEvaluator.IsStrictGateEnabled();

    // Administrative cleanup is permitted only on this fixture's own verified ephemeral Redis.
    // Never accept an environment/configuration Redis endpoint here.
    public static string? RedisConnectionString
    {
        get
        {
            if (!EnvironmentState.IsReady)
                return null;

            var container = _redisContainer
                ?? throw new InvalidOperationException("Ready integration environment has no Redis container.");
            var metadata = ContainerMetadata
                ?? throw new InvalidOperationException("Ready integration environment has no container metadata.");
            var options = ConfigurationOptions.Parse(container.GetConnectionString());
            var mappedPort = container.GetMappedPublicPort(6379);
            if (mappedPort == 6379 || mappedPort != metadata.RedisHostPort ||
                options.EndPoints.Count != 1 || options.Ssl || options.AllowAdmin ||
                !string.IsNullOrEmpty(options.User) || !string.IsNullOrEmpty(options.Password))
            {
                throw new InvalidOperationException("Redis administrative cleanup requires the fixture's own verified ephemeral endpoint.");
            }

            var endpointMatches = options.EndPoints.Single() switch
            {
                System.Net.DnsEndPoint dns => dns.Port == mappedPort &&
                    string.Equals(dns.Host, container.Hostname, StringComparison.OrdinalIgnoreCase),
                System.Net.IPEndPoint ip => ip.Port == mappedPort &&
                    System.Net.IPAddress.TryParse(container.Hostname, out var containerAddress) &&
                    ip.Address.Equals(containerAddress),
                _ => false
            };
            if (!endpointMatches)
                throw new InvalidOperationException("Redis administrative cleanup endpoint does not match the fixture container.");

            options.AllowAdmin = true;
            return options.ToString();
        }
    }
    public static string? DbConnectionString => EnvironmentState.IsReady ? _postgreSqlContainer?.GetConnectionString() : null;

    [OneTimeSetUp]
    public async Task GlobalSetup()
    {
        var strictGate = IsStrictGateEnabled;

        // On macOS, the Docker Desktop socket path might not be automatically picked up by Testcontainers
        // if DOCKER_HOST is not set. We try to provide a hint if a standard socket exists.
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX) &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOCKER_HOST")))
        {
            var socketPath = "/var/run/docker.sock";
            if (File.Exists(socketPath))
            {
                Environment.SetEnvironmentVariable("DOCKER_HOST", $"unix://{socketPath}");
                TestContext.Progress.WriteLine($"##### AUTO-DETECTED DOCKER SOCKET AT {socketPath} #####");
            }
        }

        // Phase 1: Start dedicated ephemeral Testcontainers (random host ports, never shared instances)
        string dbConn;
        string redisConn;
        int postgresHostPort;
        int redisHostPort;

        try
        {
            TestContext.Progress.WriteLine(
                $"##### STARTING DEDICATED TESTCONTAINERS (Postgres={DefaultPostgresImage}, Redis={DefaultRedisImage}) #####");

            _redisContainer = new RedisBuilder()
                .WithImage(DefaultRedisImage)
                .Build();

            _postgreSqlContainer = new PostgreSqlBuilder()
                .WithImage(DefaultPostgresImage)
                .WithUsername("postgres")
                .WithPassword("postgres")
                .Build();

            await _redisContainer.StartAsync();
            redisHostPort = _redisContainer.GetMappedPublicPort(6379);
            redisConn = _redisContainer.GetConnectionString();
            TestContext.Progress.WriteLine($"##### REDIS STARTED ON EPHEMERAL PORT {redisHostPort} #####");

            await _postgreSqlContainer.StartAsync();
            postgresHostPort = _postgreSqlContainer.GetMappedPublicPort(5432);
            dbConn = _postgreSqlContainer.GetConnectionString();
            TestContext.Progress.WriteLine($"##### POSTGRES+PARADEDB STARTED ON EPHEMERAL PORT {postgresHostPort} #####");

            if (string.IsNullOrWhiteSpace(dbConn))
            {
                throw new InvalidOperationException("PostgreSQL connection string is empty after container startup.");
            }

            if (string.IsNullOrWhiteSpace(redisConn))
            {
                throw new InvalidOperationException("Redis connection string is empty after container startup.");
            }
        }
        catch (Exception ex)
        {
            EnvironmentState = IntegrationEnvironmentState.DockerUnavailable(ex.Message, ex.GetType().FullName);
            TestContext.Progress.WriteLine($"##### [DOCKER_UNAVAILABLE] {ex.GetType().Name}: {ex.Message} #####");
            await DisposeContainersSafeAsync();

            // 严格模式下即使没有任何派生类 SetUp 执行也必须直接 Fail；普通开发模式允许后续由派生类 Ignore
            if (strictGate)
            {
                IntegrationGateEvaluator.Enforce(EnvironmentState, requireIntegration: true);
            }

            return;
        }

        // Phase 2: Wait for PostgreSQL readiness, run real EF Core migrations, and verify Postgres + ParadeDB versions
        List<string> appliedMigrations;
        string pgVersion;
        string paradeDbVersion;

        try
        {
            await WaitForPostgresReadyAsync(dbConn);

            var options = new DbContextOptionsBuilder<MarketContext>()
                .UseNpgsql(dbConn, o => o.UseParadeDb())
                .Options;

            await using var context = new MarketContext(options);
            await context.Database.MigrateAsync();

            appliedMigrations = (await context.Database.GetAppliedMigrationsAsync()).ToList();
            if (appliedMigrations.Count == 0)
            {
                throw new InvalidOperationException("No EF Core migrations were applied to the ephemeral PostgreSQL database.");
            }

            (pgVersion, paradeDbVersion) = await QueryPostgresVersionsAsync(dbConn);
        }
        catch (Exception ex)
        {
            EnvironmentState = IntegrationEnvironmentState.DatabaseMigrationFailed(ex.Message, ex.GetType().FullName);
            TestContext.Progress.WriteLine($"##### [MIGRATION_FAILED] {ex.GetType().Name}: {ex.Message} #####");
            await DisposeContainersSafeAsync();

            // 数据库迁移失败在任何模式下都直接 Fail，避免零执行/无派生 SetUp 时静默通过
            IntegrationGateEvaluator.Enforce(EnvironmentState, strictGate);
            return;
        }

        // Phase 2b: Verify ParadeDB extension is actually installed with a valid version
        if (string.IsNullOrWhiteSpace(paradeDbVersion) ||
            paradeDbVersion.Equals("not-installed", StringComparison.OrdinalIgnoreCase) ||
            paradeDbVersion.Equals("unknown", StringComparison.OrdinalIgnoreCase))
        {
            EnvironmentState = IntegrationEnvironmentState.ParadeDbExtensionMissing(
                $"ParadeDB extension check failed after migration: observed '{paradeDbVersion}'.");
            TestContext.Progress.WriteLine($"##### [PARADEDB_EXTENSION_MISSING] {EnvironmentState.FailureMessage} #####");
            await DisposeContainersSafeAsync();

            IntegrationGateEvaluator.Enforce(EnvironmentState, strictGate);
            return;
        }

        // Phase 3: Independently verify ephemeral Redis connectivity & version (never misclassified as DB migration failure)
        string redisVersion;
        try
        {
            redisVersion = await QueryRedisVersionAsync(redisConn);
            if (string.IsNullOrWhiteSpace(redisVersion) ||
                redisVersion.Equals("unknown", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Ephemeral Redis returned invalid server version: '{redisVersion}'.");
            }
        }
        catch (Exception ex)
        {
            EnvironmentState = IntegrationEnvironmentState.RedisUnavailable(ex.Message, ex.GetType().FullName);
            TestContext.Progress.WriteLine($"##### [REDIS_UNAVAILABLE] {ex.GetType().Name}: {ex.Message} #####");
            await DisposeContainersSafeAsync();

            IntegrationGateEvaluator.Enforce(EnvironmentState, strictGate);
            return;
        }

        var metadata = new IntegrationContainerMetadata(
            PostgresImage: DefaultPostgresImage,
            RedisImage: DefaultRedisImage,
            PostgresServerVersion: pgVersion,
            ParadeDbExtensionVersion: paradeDbVersion,
            RedisServerVersion: redisVersion,
            PostgresHostPort: postgresHostPort,
            RedisHostPort: redisHostPort,
            AppliedMigrations: appliedMigrations);

        var candidateState = IntegrationEnvironmentState.Ready(metadata);
        var selfCheck = IntegrationGateEvaluator.Evaluate(candidateState, requireIntegration: true);
        if (selfCheck.Action != IntegrationGateAction.Allow)
        {
            EnvironmentState = candidateState;
            TestContext.Progress.WriteLine($"##### [INVALID_METADATA] {selfCheck.Message} #####");
            await DisposeContainersSafeAsync();
            IntegrationGateEvaluator.EnforceDecision(selfCheck);
            return;
        }

        EnvironmentState = candidateState;

        TestContext.Progress.WriteLine(
            $"##### DATABASE MIGRATED SUCCESSFULLY ({appliedMigrations.Count} migrations) #####");
        TestContext.Progress.WriteLine(
            $"##### VERSIONS: Postgres=[{pgVersion}] ParadeDB=[{paradeDbVersion}] Redis=[{redisVersion}] Ports=[pg:{postgresHostPort},redis:{redisHostPort}] #####");
    }

    [OneTimeTearDown]
    public async Task GlobalTearDown()
    {
        await DisposeContainersSafeAsync();
    }

    private static async Task WaitForPostgresReadyAsync(string dbConn)
    {
        const int maxRetries = 10;
        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                await using var conn = new NpgsqlConnection(dbConn);
                await conn.OpenAsync();
                return;
            }
            catch (Exception ex) when (attempt < maxRetries && IsTransientStartupException(ex))
            {
                TestContext.Progress.WriteLine(
                    $"##### WAITING FOR POSTGRES READY ({maxRetries - attempt} RETRIES LEFT) - {ex.Message} #####");
                await Task.Delay(1500);
            }
        }
    }

    private static bool IsTransientStartupException(Exception ex)
    {
        if (ex is TimeoutException or SocketException) return true;
        if (ex is NpgsqlException npgsqlEx && npgsqlEx.IsTransient) return true;
        return ex.InnerException != null && IsTransientStartupException(ex.InnerException);
    }

    private static async Task<(string PostgresVersion, string ParadeDbVersion)> QueryPostgresVersionsAsync(string dbConn)
    {
        await using var conn = new NpgsqlConnection(dbConn);
        await conn.OpenAsync();

        string pgVersion;
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT version();";
            pgVersion = Convert.ToString(await cmd.ExecuteScalarAsync()) ?? "unknown";
        }

        var extensions = new List<string>();
        await using (var extCmd = conn.CreateCommand())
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
                extensions.Add(reader.GetString(0));
            }
        }

        var paradeDbVersion = extensions.Count > 0 ? string.Join(", ", extensions) : "not-installed";
        return (pgVersion, paradeDbVersion);
    }

    private static async Task<string> QueryRedisVersionAsync(string redisConn)
    {
        await using var mux = await ConnectionMultiplexer.ConnectAsync(redisConn);
        var endpoint = mux.GetEndPoints().FirstOrDefault();
        if (endpoint == null) return "unknown";
        var server = mux.GetServer(endpoint);
        return server.Version.ToString();
    }

    private static async Task DisposeContainersSafeAsync()
    {
        if (_redisContainer != null)
        {
            try { await _redisContainer.DisposeAsync(); }
            catch { /* ignore teardown errors */ }
            _redisContainer = null;
        }

        if (_postgreSqlContainer != null)
        {
            try { await _postgreSqlContainer.DisposeAsync(); }
            catch { /* ignore teardown errors */ }
            _postgreSqlContainer = null;
        }
    }
}
