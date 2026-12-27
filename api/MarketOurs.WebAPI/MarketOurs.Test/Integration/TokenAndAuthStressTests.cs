using System.Diagnostics;
using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration;

/// <summary>
/// Stress tests for token management and authentication operations under high concurrency.
/// </summary>
[TestFixture]
[Category("Integration")]
public class TokenAndAuthStressTests : MarketOurs.Test.Integration.IntegrationTestBase
{
    private ServiceProvider _serviceProvider;
    private ILoginService _loginService;
    private IUserService _userService;
    private IUserRepo _userRepo;
    private IConnectionMultiplexer _redis;

    [SetUp]
    public async Task Setup()
    {
        if (!MarketOurs.Test.Integration.TestAssemblySetup.IsDockerAvailable)
        {
            return;
        }

        var services = new ServiceCollection();

        var fixtureConnection = TestAssemblySetup.DbConnectionString!;
        if (TestContext.CurrentContext.Test.Name == nameof(ConcurrentLogins_200DifferentUsers_AllReceiveTokens))
            fixtureConnection = await BuildBoundedStressConnectionAsync();
        var options = new DbContextOptionsBuilder<MarketContext>()
            .UseNpgsql(fixtureConnection)
            .Options;
        services.AddSingleton<IDbContextFactory<MarketContext>>(new TestDbContextFactory(options));
        services.AddScoped<IUserRepo, UserRepo>();
        services.AddSingleton(new HotListConfig { MaxPostAge = TimeSpan.FromDays(30) });
        services.AddScoped<IPostRepo, PostRepo>();
        services.AddScoped<ICommentRepo, CommentRepo>();

        _redis = ConnectionMultiplexer.Connect(MarketOurs.Test.Integration.TestAssemblySetup.RedisConnectionString!);
        _redis.GetDatabase().Execute("FLUSHDB");
        services.AddSingleton(_redis);
        services.AddSingleton<IEnumerable<IConnectionMultiplexer>>([_redis]);

        var mockEmail = new Mock<IEmailService>();
        services.AddSingleton(mockEmail.Object);

        // Use real-ish JWT mock that returns unique tokens per user
        var mockJwt = new Mock<IJwtService>();
        mockJwt.Setup(x => x.GetAccessToken(It.IsAny<UserDto>(), It.IsAny<DeviceType>()))
            .ReturnsAsync((UserDto u, DeviceType _) => $"token-{u.Id}");
        mockJwt.Setup(x => x.GetRefreshToken(It.IsAny<DeviceType>()))
            .ReturnsAsync(() => $"refresh-{Guid.NewGuid():N}");
        services.AddSingleton(mockJwt.Object);

        services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ILoginService, LoginService>();

        services.AddOfflineLegacyTestDependencies();
        _serviceProvider = services.BuildServiceProvider();
        _loginService = _serviceProvider.GetRequiredService<ILoginService>();
        _userService = _serviceProvider.GetRequiredService<IUserService>();
        _userRepo = _serviceProvider.GetRequiredService<IUserRepo>();

        using var scope = _serviceProvider.CreateScope();
        await using var ctx = await scope.ServiceProvider
            .GetRequiredService<IDbContextFactory<MarketContext>>().CreateDbContextAsync();
        ctx.Database.ExecuteSqlRaw("TRUNCATE TABLE \"users\" CASCADE");
        ctx.Database.ExecuteSqlRaw("TRUNCATE TABLE \"posts\" CASCADE");
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_serviceProvider != null) await _serviceProvider.DisposeAsync();
        _redis?.Dispose();
    }

    [Test]
    public async Task ConcurrentTokenValidation_1000ValidTokens_AllPass()
    {
        // Create 100 users and log them in
        const int userCount = 100;
        var tokenData = new List<(string userId, string token)>();

        for (int i = 0; i < userCount; i++)
        {
            var user = new UserModel
                { Name = $"U{i}", Email = $"val{i}@stress.com", Password = "hash".StringToHash(), IsActive = true };
            await _userRepo.CreateAsync(user);
            var tokenDto = await _loginService.Login(user.Email, "hash", "Web");
            tokenData.Add((user.Id, tokenDto.AccessToken));
        }

        // 1000 concurrent validations (10 per user)
        var sw = Stopwatch.StartNew();
        var results = await Task.WhenAll(
            Enumerable.Range(0, 1000).Select(i =>
            {
                var (userId, token) = tokenData[i % userCount];
                return _loginService.ValidateToken(userId, token, "Web");
            })
        );
        sw.Stop();

        var allValid = results.All(r => r);
        var p99Ms = sw.ElapsedMilliseconds; // Total / 1000 = average, P99 not directly measurable here

        await TestContext.Out.WriteLineAsync(
            $"1000 concurrent validations in {sw.ElapsedMilliseconds}ms, all passed: {allValid}");

        Assert.That(allValid, Is.True, "All valid tokens should pass validation under concurrent load");
        Assert.That(sw.ElapsedMilliseconds, Is.LessThan(5000),
            "1000 concurrent validations should complete in under 5 seconds");
    }

    [Test]
    public async Task ConcurrentLogins_200DifferentUsers_AllReceiveTokens()
    {
        const int userCount = 200;
        var users = new List<UserModel>();

        for (int i = 0; i < userCount; i++)
        {
            var u = new UserModel
            {
                Name = $"Login{i}", Email = $"login{i}@stress.com", Password = "hash".StringToHash(), IsActive = true
            };
            await _userRepo.CreateAsync(u);
            users.Add(u);
        }

        // Keep all 200 logical requests in flight together; only the fixture's
        // physical SQL pool is bounded by the actual isolated PostgreSQL capacity.
        await using var observer = CreateEphemeralObserver();
        await observer.OpenAsync();
        var before = await ReadConnectionCountsAsync(observer);
        await WriteConnectionCountsAsync("before", before);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = users.Select(async user =>
        {
            await start.Task;
            return await _loginService.Login(user.Email, "hash", "Web");
        }).ToArray();
        Assert.That(tasks.Length, Is.EqualTo(userCount));
        var sw = Stopwatch.StartNew();
        var results = Task.WhenAll(tasks);
        start.SetResult();
        var peak = before;
        var samples = 0;
        TokenDto[] tokenDtos;
        try
        {
            while (!results.IsCompleted)
            {
                var sample = await ReadConnectionCountsAsync(observer);
                if (sample.Clients > peak.Clients) peak = sample;
                samples++;
                await Task.WhenAny(results, Task.Delay(20));
            }

            tokenDtos = await results;
        }
        finally
        {
            sw.Stop();
            await WriteConnectionCountsAsync($"peak ({samples} samples)", peak);
            await WriteConnectionCountsAsync("after", await ReadConnectionCountsAsync(observer));
        }

        await TestContext.Out.WriteLineAsync(
            $"200 concurrent logins in {sw.ElapsedMilliseconds}ms");

        Assert.That(tokenDtos, Has.All.Not.Null);
        Assert.That(tokenDtos.Select(t => t.AccessToken).Distinct().Count(), Is.EqualTo(userCount),
            "Each user should receive a unique access token");

        // Verify Redis has correct number of access token keys
        var db = _redis.GetDatabase();
        int foundKeys = 0;
        foreach (var user in users)
        {
            var key = CacheKeys.UserAccessToken(user.Id, "Web");
            if (await db.KeyExistsAsync(key)) foundKeys++;
        }

        Assert.That(foundKeys, Is.EqualTo(userCount),
            "Each login should store an access token in Redis");
    }

    [Test]
    public async Task TokenBlacklist_WriteAndConcurrentRead_100PercentHitRate()
    {
        // Arrange: log in users, then log them out to blacklist tokens
        const int userCount = 50;
        var loggedOutUsers = new List<(string userId, string token)>();

        for (int i = 0; i < userCount; i++)
        {
            var u = new UserModel
                { Name = $"BL{i}", Email = $"bl{i}@stress.com", Password = "hash".StringToHash(), IsActive = true };
            await _userRepo.CreateAsync(u);
            var tokenDto = await _loginService.Login(u.Email, "hash", "Web");
            await _loginService.Logout(u.Id, "Web");
            loggedOutUsers.Add((u.Id, tokenDto.AccessToken));
        }

        // Concurrently validate all blacklisted tokens
        var results = await Task.WhenAll(
            loggedOutUsers.Select(x => _loginService.ValidateToken(x.userId, x.token, "Web"))
        );

        var hitRate = results.Count(r => !r) * 100.0 / results.Length;
        await TestContext.Out.WriteLineAsync(
            $"Blacklist hit rate: {hitRate:F1}% ({results.Count(r => !r)}/{results.Length} rejected)");

        Assert.That(results, Has.All.False,
            "All logged-out users' tokens should be rejected (blacklist hit rate 100%)");
    }

    [Test]
    public async Task ExpiredTokens_BatchValidation_AllRejected()
    {
        // Simulate expired tokens: tokens stored in Redis with very short TTL
        var db = _redis.GetDatabase();
        const int count = 50;

        for (int i = 0; i < count; i++)
        {
            // Manually store tokens with 1ms TTL to simulate expiry
            await db.StringSetAsync(CacheKeys.UserAccessToken($"user-{i}", "Web"),
                $"expired-token-{i}", TimeSpan.FromMilliseconds(1));
        }

        await Task.Delay(50); // Let them expire (increased delay slightly for reliability)

        // Validate — all should fail because Redis keys are gone
        var results = await Task.WhenAll(
            Enumerable.Range(0, count).Select(i =>
                _loginService.ValidateToken($"user-{i}", $"expired-token-{i}", "Web"))
        );

        Assert.That(results, Has.All.False,
            "Expired tokens (TTL elapsed) should all be rejected");
    }

    [Test]
    public async Task RefreshToken_MultipleSimultaneousRefreshes_AllSucceed()
    {
        // Create a user and log in from multiple devices simultaneously
        var user = new UserModel
            { Name = "MultiRefresh", Email = "refresh@stress.com", Password = "hash".StringToHash(), IsActive = true };
        await _userRepo.CreateAsync(user);

        // Create 10 refresh tokens for the user
        const int deviceCount = 10;
        var refreshTokens = new List<string>();
        for (int i = 0; i < deviceCount; i++)
        {
            var tokenDto = await _loginService.Login(user.Email, "hash", $"Web");
            var db = _redis.GetDatabase();
            // Store unique refresh token per device
            var refreshToken = $"refresh-stress-{i}";
            await db.StringSetAsync(CacheKeys.UserRefreshToken(refreshToken), user.Id, TimeSpan.FromDays(3));
            refreshTokens.Add(refreshToken);
        }

        // Concurrently refresh all tokens
        var newTokens = await Task.WhenAll(
            refreshTokens.Select(rt => _loginService.Login(rt, "Web"))
        );

        Assert.That(newTokens, Has.All.Not.Null);
        var nonEmpty = newTokens.Count(t => !string.IsNullOrEmpty(t?.AccessToken));
        await TestContext.Out.WriteLineAsync(
            $"Successful concurrent refreshes: {nonEmpty}/{deviceCount}");
        Assert.That(nonEmpty, Is.EqualTo(deviceCount),
            "All concurrent refresh operations should succeed");
    }

    private sealed record ConnectionCounts(int Max, int Reserved, long Clients, long Active);

    private static Npgsql.NpgsqlConnection CreateEphemeralObserver()
    {
        var metadata = TestAssemblySetup.ContainerMetadata
            ?? throw new InvalidOperationException("Missing test-container metadata.");
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(TestAssemblySetup.DbConnectionString)
        {
            Pooling = false
        };
        Assert.That(TestAssemblySetup.EnvironmentState.IsReady, Is.True);
        Assert.That(settings.Port, Is.EqualTo(metadata.PostgresHostPort));
        Assert.That(settings.Port, Is.Not.EqualTo(5432));
        return new Npgsql.NpgsqlConnection(settings.ConnectionString);
    }

    private static async Task<ConnectionCounts> ReadConnectionCountsAsync(Npgsql.NpgsqlConnection connection)
    {
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT current_setting('max_connections')::int, current_setting('superuser_reserved_connections')::int, count(*) FILTER (WHERE backend_type='client backend'), count(*) FILTER (WHERE backend_type='client backend' AND state='active') FROM pg_stat_activity",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        return new ConnectionCounts(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt64(2), reader.GetInt64(3));
    }

    private static Task WriteConnectionCountsAsync(string phase, ConnectionCounts counts) =>
        TestContext.Out.WriteLineAsync($"ephemeral pg_stat_activity {phase}: max={counts.Max}, reserved={counts.Reserved}, clients={counts.Clients}, active={counts.Active}");

    private static async Task<string> BuildBoundedStressConnectionAsync()
    {
        await using var observer = CreateEphemeralObserver();
        await observer.OpenAsync();
        var counts = await ReadConnectionCountsAsync(observer);
        const int safetyMargin = 5; // includes the observer and unrelated ephemeral fixture activity
        var available = counts.Max - counts.Reserved - checked((int)counts.Clients) - safetyMargin;
        var settings = new Npgsql.NpgsqlConnectionStringBuilder(TestAssemblySetup.DbConnectionString);
        var originalPoolLimit = settings.MaxPoolSize;
        Assert.That(settings.Port, Is.EqualTo(TestAssemblySetup.ContainerMetadata!.PostgresHostPort));
        Assert.That(settings.Pooling, Is.True);
        Assert.That(available, Is.GreaterThan(0), "Isolated PostgreSQL has no safe connection budget.");
        settings.MaxPoolSize = Math.Min(originalPoolLimit, available);
        await TestContext.Out.WriteLineAsync(
            $"ephemeral stress pool: original={originalPoolLimit}, configured={settings.MaxPoolSize}, max={counts.Max}, reserved={counts.Reserved}, existing={counts.Clients}, margin={safetyMargin}, logicalRequests=200");
        return settings.ConnectionString;
    }

    private class TestDbContextFactory(DbContextOptions<MarketContext> options) : IDbContextFactory<MarketContext>
    {
        public MarketContext CreateDbContext() => new MarketContext(options).Bind(SchoolContext.LegacyXauat);
    }
}