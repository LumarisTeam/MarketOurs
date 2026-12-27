using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Middlewares;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using StackExchange.Redis;

// 使用同一套经过验证的临时 Testcontainers Redis，因此置于 Integration 的 SetUpFixture 命名空间。
namespace MarketOurs.Test.Integration;

/// <summary>真实 API Kestrel、真实 Redis 与可阻塞的 loopback 假供应商；锁和门禁全部由产品自身持有。</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class ReviewFindingAnonymousConcurrencyTests : IntegrationTestBase
{
    private const string Known = AnonymousRecoveryHost.Known;
    private const string Missing = AnonymousRecoveryHost.Missing;
    private const string Scene = VerificationScenes.PasswordReset;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private IConnectionMultiplexer _redis = null!;

    [SetUp]
    public void Setup()
    {
        _redis = CreateRedisConnection();
        _redis.GetDatabase().Execute("FLUSHDB");
    }

    [TearDown]
    public void TearDown() => _redis?.Dispose();

    [TestCase(false, HttpStatusCode.BadRequest)]
    [TestCase(true, HttpStatusCode.TooManyRequests)]
    public async Task ReviewFindingAnonymousConcurrency_SecondRequestWhileProviderBlocks_IsIndistinguishable(
        bool validProof, HttpStatusCode expected)
    {
        await using var host = await Start();
        await Seed("a-known", "a-missing", "b-known", "b-missing");

        var knownFirst = host.Forgot(Known, "a-known");
        await host.SendEntered.Task.WaitAsync(Wait);
        var missingFirst = await host.Forgot(Missing, "a-missing");
        Assert.That(missingFirst.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(host.SendCalls, Is.EqualTo(1), "only the known account may reach the provider");

        var knownSecond = await host.Forgot(Known, validProof ? "b-known" : "absent");
        var missingSecond = await host.Forgot(Missing, validProof ? "b-missing" : "absent");
        Assert.That(knownFirst.IsCompleted, Is.False, "the provider must still be holding the first request");
        Assert.Multiple(() =>
        {
            Assert.That(knownSecond, Is.EqualTo(missingSecond), "public status and body must not reveal account existence");
            Assert.That(knownSecond.Status, Is.EqualTo(expected));
            Assert.That(missingSecond.Status, Is.EqualTo(expected));
        });

        host.ReleaseSend();
        Assert.That(await knownFirst, Is.EqualTo(missingFirst));

        // 门禁不随发送完成而释放，且被门禁拒绝的 proof 不会被消费。
        var knownLater = await host.Forgot(Known, "b-known");
        var missingLater = await host.Forgot(Missing, "b-missing");
        var db = _redis.GetDatabase();
        Assert.Multiple(() =>
        {
            Assert.That(knownLater.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(knownLater, Is.EqualTo(missingLater));
            Assert.That(db.KeyExists(CacheKeys.LuckyVerifyProof(Scene, "a-known")), Is.False);
            Assert.That(db.KeyExists(CacheKeys.LuckyVerifyProof(Scene, "a-missing")), Is.False);
            Assert.That(db.KeyExists(CacheKeys.LuckyVerifyProof(Scene, "b-known")), Is.True);
            Assert.That(db.KeyExists(CacheKeys.LuckyVerifyProof(Scene, "b-missing")), Is.True);
            Assert.That(db.StringGet(CacheKeys.LuckyVerifyBinding(Scene, Known)).ToString(),
                Is.EqualTo(AnonymousRecoveryHost.KnownId));
            Assert.That(db.KeyExists(CacheKeys.LuckyVerifyBinding(Scene, Missing)), Is.False);
            Assert.That(host.SendCalls, Is.EqualTo(1));
            Assert.That(host.Deliveries, Is.Zero);
        });
    }

    [Test]
    public async Task ReviewFindingAnonymousConcurrency_AccountCaseVariant_SharesGateWhileProviderBlocks()
    {
        await using var host = await Start();
        await Seed("a-known", "a-missing", "b-known", "b-missing");
        var knownFirst = host.Forgot(Known, "a-known");
        await host.SendEntered.Task.WaitAsync(Wait);
        await host.Forgot(Missing, "a-missing");

        var known = await host.Forgot(Known.ToUpperInvariant(), "b-known");
        var missing = await host.Forgot(Missing.ToUpperInvariant(), "b-missing");
        Assert.That(knownFirst.IsCompleted, Is.False);
        Assert.That(known, Is.EqualTo(missing));
        Assert.That(known.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        host.ReleaseSend();
        await knownFirst;
    }

    [TestCase(Known)]
    [TestCase(Missing)]
    public async Task ReviewFindingAnonymousConcurrency_InvalidOrReplayedProof_NeverOccupiesGate(string account)
    {
        await using var host = await Start();
        host.ReleaseSend();
        await Seed("spent", "owner");
        Assert.That((await host.Forgot("other@synthetic.invalid", "spent")).Status, Is.EqualTo(HttpStatusCode.OK));

        var invalid = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => host.Forgot(account, i % 2 == 0 ? "absent" : "spent")));
        Assert.That(invalid.Select(r => r.Status), Is.All.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(host.SendCalls, Is.Zero);
        Assert.That((await host.Forgot(account, "owner")).Status, Is.EqualTo(HttpStatusCode.OK),
            "an invalid proof must not block the account owner");
    }

    [TestCase(Known)]
    [TestCase(Missing)]
    public async Task ReviewFindingAnonymousConcurrency_ParallelProofs_AcceptOnceAndGateExpires(string account)
    {
        await using var host = await Start();
        host.ReleaseSend();
        var proofs = Enumerable.Range(0, 8).Select(i => $"parallel-{i}").ToArray();
        await Seed(proofs);

        var results = await Task.WhenAll(proofs.Select(proof => host.Forgot(account, proof)));
        var db = _redis.GetDatabase();
        var gate = CacheKeys.LuckyVerifyBinding(Scene, account) + ":recovery-gate";
        var ttl = await db.KeyTimeToLiveAsync(gate);
        Assert.Multiple(() =>
        {
            Assert.That(results.Count(r => r.Status == HttpStatusCode.OK), Is.EqualTo(1));
            Assert.That(results.Count(r => r.Status == HttpStatusCode.TooManyRequests), Is.EqualTo(7));
            Assert.That(proofs.Count(p => db.KeyExists(CacheKeys.LuckyVerifyProof(Scene, p))), Is.EqualTo(7));
            Assert.That(host.SendCalls, Is.EqualTo(account == Known ? 1 : 0));
            Assert.That(ttl, Is.GreaterThan(TimeSpan.FromSeconds(15)).And.LessThanOrEqualTo(TimeSpan.FromSeconds(30)));
        });

        // 合成到期：仅删除临时 Redis 中的门禁键，不用 sleep。
        await db.KeyDeleteAsync(gate);
        var retained = proofs.First(p => db.KeyExists(CacheKeys.LuckyVerifyProof(Scene, p)));
        Assert.That((await host.Forgot(account, retained)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ReviewFindingAnonymousConcurrency_SameProofAcrossAccounts_IsConsumedExactlyOnce()
    {
        await using var host = await Start();
        host.ReleaseSend();
        await Seed("shared");
        var accounts = Enumerable.Range(0, 7).Select(i => $"missing{i}@synthetic.invalid").Append(Known);
        var results = await Task.WhenAll(accounts.Select(account => host.Forgot(account, "shared")));
        Assert.That(results.Count(r => r.Status == HttpStatusCode.OK), Is.EqualTo(1));
        Assert.That(results.Count(r => r.Status == HttpStatusCode.BadRequest), Is.EqualTo(7));
        Assert.That(host.SendCalls, Is.LessThanOrEqualTo(1));
    }

    [Test]
    public async Task ReviewFindingAnonymousConcurrency_KnownOnlyVerifyLock_IsNotPublic()
    {
        await using var host = await Start();
        host.ReleaseSend();
        await Seed("known", "missing");
        await _redis.GetDatabase().StringSetAsync(CacheKeys.LuckyVerifyBinding(Scene, Known),
            AnonymousRecoveryHost.KnownId, TimeSpan.FromMinutes(5));

        // 真实的重置请求在供应商校验期间持有产品自身的绑定锁。
        var reset = host.Reset(Known);
        await host.VerifyEntered.Task.WaitAsync(Wait);
        var known = await host.Forgot(Known, "known");
        var missing = await host.Forgot(Missing, "missing");
        Assert.That(reset.IsCompleted, Is.False);
        Assert.Multiple(() =>
        {
            Assert.That(known, Is.EqualTo(missing));
            Assert.That(known.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(host.SendCalls, Is.Zero);
        });
        host.ReleaseVerify();
        await reset;
    }

    [Test]
    public async Task ReviewFindingAnonymousConcurrency_KnownOnlyBindingStorageFault_IsNotPublic()
    {
        await using var host = await Start();
        host.ReleaseSend();
        await Seed("known", "missing");
        // 真实 Redis WRONGTYPE：绑定键不是字符串，GETDEL 必然失败。
        foreach (var email in new[] { Known, Missing })
            await _redis.GetDatabase().ListRightPushAsync(CacheKeys.LuckyVerifyBinding(Scene, email), "synthetic");
        var known = await host.Forgot(Known, "known");
        var missing = await host.Forgot(Missing, "missing");
        Assert.Multiple(() =>
        {
            Assert.That(known, Is.EqualTo(missing));
            Assert.That(known.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(host.SendCalls, Is.Zero);
        });
    }

    private Task<AnonymousRecoveryHost> Start() =>
        AnonymousRecoveryHost.StartAsync([_redis], luckyVerify: true, new Mock<ICaptchaService>(MockBehavior.Strict).Object);

    private Task Seed(params string[] proofs) => Task.WhenAll(proofs.Select(proof =>
        _redis.GetDatabase().StringSetAsync(CacheKeys.LuckyVerifyProof(Scene, proof), "1", TimeSpan.FromMinutes(3))));
}

/// <summary>未配置 Redis 且不走 LuckyVerify 时，使用产品真实的 CaptchaService fallback。</summary>
[TestFixture]
[NonParallelizable]
public class ReviewFindingAnonymousNoRedisTests
{
    [TestCase(AnonymousRecoveryHost.Known, AnonymousRecoveryHost.Missing)]
    [TestCase(AnonymousRecoveryHost.KnownPhone, AnonymousRecoveryHost.MissingPhone)]
    public async Task ReviewFindingAnonymousNoRedis_KnownAndUnknown_AreIndistinguishable(string known, string missing)
    {
        await using var host = await AnonymousRecoveryHost.StartAsync([], luckyVerify: false, RealCaptcha());
        var missingResult = await host.Forgot(missing, "any-token");
        var knownResult = await host.Forgot(known, "any-token");
        Assert.Multiple(() =>
        {
            Assert.That(knownResult, Is.EqualTo(missingResult), "public status and body must not reveal account existence");
            Assert.That(knownResult.Status, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(JsonNode.Parse(knownResult.Body)!["errorCode"]!.GetValue<int>(),
                Is.EqualTo(ErrorCode.CacheOperationFailed));
            Assert.That(host.Deliveries, Is.Zero);
            Assert.That(host.SendCalls, Is.Zero);
        });
    }

    [TestCase(AnonymousRecoveryHost.Known, AnonymousRecoveryHost.Missing)]
    [TestCase(AnonymousRecoveryHost.KnownPhone, AnonymousRecoveryHost.MissingPhone)]
    public async Task ReviewFindingAnonymousNoRedis_ResetCodeWriteFault_IsNotPublicAndNeverDelivers(string known, string missing)
    {
        var db = new Mock<IDatabase>();
        db.SetReturnsDefault(Task.FromException<bool>(
            new RedisConnectionException(ConnectionFailureType.UnableToConnect, "synthetic storage fault")));
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(db.Object);
        // 仅重置码存储失败；captcha 使用真实 fallback。
        await using var host = await AnonymousRecoveryHost.StartAsync([redis.Object], luckyVerify: false, RealCaptcha());
        var missingResult = await host.Forgot(missing, "any-token");
        Assert.That(db.Invocations, Is.Empty, "unknown account must not write a token");
        var knownResult = await host.Forgot(known, "any-token");
        Assert.Multiple(() =>
        {
            Assert.That(db.Invocations, Is.Not.Empty, "the known account must really reach the failing store");
            Assert.That(knownResult, Is.EqualTo(missingResult));
            Assert.That(knownResult.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(host.Deliveries, Is.Zero, "a code that was not stored must not be delivered");
        });
    }

    private static CaptchaService RealCaptcha()
    {
        var environment = new Mock<IHostEnvironment>();
        environment.Setup(e => e.ContentRootPath).Returns(Path.GetTempPath());
        return new CaptchaService([], environment.Object, NullLogger<CaptchaService>.Instance);
    }
}

internal sealed class AnonymousRecoveryHost : IAsyncDisposable
{
    public const string Known = "known@synthetic.invalid";
    public const string Missing = "missing@synthetic.invalid";
    public const string KnownPhone = "13800138000";
    public const string MissingPhone = "13900139000";
    public const string KnownId = "synthetic-known-id";

    private readonly TaskCompletionSource _sendRelease = NewSignal();
    private readonly TaskCompletionSource _verifyRelease = NewSignal();
    private WebApplication? _provider;
    private WebApplication? _api;
    private HttpClient? _client;
    private HttpClient? _outbound;
    private int _sendCalls;
    private int _deliveries;

    public TaskCompletionSource SendEntered { get; } = NewSignal();
    public TaskCompletionSource VerifyEntered { get; } = NewSignal();
    public int SendCalls => Volatile.Read(ref _sendCalls);
    public int Deliveries => Volatile.Read(ref _deliveries);

    public void ReleaseSend() => _sendRelease.TrySetResult();
    public void ReleaseVerify() => _verifyRelease.TrySetResult();

    public static async Task<AnonymousRecoveryHost> StartAsync(
        IConnectionMultiplexer[] redis, bool luckyVerify, ICaptchaService captcha)
    {
        var host = new AnonymousRecoveryHost();
        await host.StartCoreAsync(redis, luckyVerify, captcha);
        return host;
    }

    private async Task StartCoreAsync(IConnectionMultiplexer[] redis, bool luckyVerify, ICaptchaService captcha)
    {
        var providerBuilder = NewBuilder();
        _provider = providerBuilder.Build();
        _provider.MapPost("/api/server/email/send", async (HttpContext context) =>
        {
            Interlocked.Increment(ref _sendCalls);
            SendEntered.TrySetResult();
            await _sendRelease.Task;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"sent\":true}");
        });
        _provider.MapPost("/api/server/email/verify", async (HttpContext context) =>
        {
            VerifyEntered.TrySetResult();
            await _verifyRelease.Task;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{\"valid\":false}");
        });
        await _provider.StartAsync();

        var user = new UserModel { Id = KnownId, Name = "Synthetic", Email = Known, Phone = KnownPhone, IsActive = true };
        var repo = new Mock<IUserRepo>();
        repo.Setup(r => r.GetByAccountAsync(It.IsAny<string>())).ReturnsAsync((UserModel?)null);
        repo.Setup(r => r.GetByAccountAsync(Known)).ReturnsAsync(user);
        repo.Setup(r => r.GetByAccountAsync(KnownPhone)).ReturnsAsync(user);
        var email = new Mock<IEmailService>(MockBehavior.Strict);
        email.Setup(e => e.SendEmailWithTemplateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<object>(), It.IsAny<bool>())).Returns(() =>
        {
            Interlocked.Increment(ref _deliveries);
            return Task.FromResult(true);
        });
        var sms = new Mock<ISmsService>(MockBehavior.Strict);
        sms.Setup(s => s.RequestAsync(It.IsAny<string>(), It.IsAny<SmsModel>())).Returns(() =>
        {
            Interlocked.Increment(ref _deliveries);
            return Task.FromException<SmsResponse>(new HttpRequestException("synthetic"));
        });

        _outbound = new HttpClient(new HttpClientHandler { UseProxy = false })
            { BaseAddress = new Uri(_provider.Urls.Single()), Timeout = TimeSpan.FromSeconds(15) };
        var lucky = new LuckyVerifyClient(_outbound, luckyVerify ? Options() : new LuckyVerifyOptions(),
            redis, NullLogger<LuckyVerifyClient>.Instance);
        var users = new UserService(repo.Object, email.Object, sms.Object, new SmsConfig { Signature = "Synthetic" },
            redis, NullLogger<UserService>.Instance, lucky);

        var builder = NewBuilder();
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IUserService>(users);
        builder.Services.AddSingleton(new Mock<ILoginService>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(captcha);
        builder.Services.AddSingleton(lucky);
        _api = builder.Build();
        _api.UseMiddleware<GlobalExceptionMiddleware>();
        _api.MapControllers();
        await _api.StartAsync();
        _client = new HttpClient(new HttpClientHandler { UseProxy = false })
            { BaseAddress = new Uri(_api.Urls.Single()), Timeout = TimeSpan.FromSeconds(20) };
    }

    public Task<(HttpStatusCode Status, string Body)> Forgot(string account, string proof) =>
        Post("/Auth/forgot-password", new { Account = account, CaptchaToken = proof });

    public Task<(HttpStatusCode Status, string Body)> Reset(string account) =>
        Post("/Auth/reset-password", new { Account = account, Token = "000000", NewPassword = "synthetic-new-value" });

    private async Task<(HttpStatusCode Status, string Body)> Post(string path, object body)
    {
        using var response = await _client!.PostAsJsonAsync(path, body);
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        // 仅移除逐请求变化的字段，其余语义字段全部参与比较。
        json.Remove("requestId");
        json.Remove("timestamp");
        return (response.StatusCode, json.ToJsonString());
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static WebApplicationBuilder NewBuilder()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        return builder;
    }

    /// <summary>选项只能由环境变量构造；仅在构造期间设置合成值并立即还原。</summary>
    private static LuckyVerifyOptions Options()
    {
        var values = new Dictionary<string, string>
        {
            ["LUCKYVERIFY_SCENES"] = VerificationScenes.PasswordReset,
            ["LUCKYVERIFY_APP_ID"] = "synthetic-app",
            ["LUCKYVERIFY_APP_SECRET"] = "synthetic-app-secret",
            ["LUCKYVERIFY_BASE_URL"] = "https://provider.invalid"
        };
        var previous = values.Keys.ToDictionary(key => key, key => Environment.GetEnvironmentVariable(key));
        try
        {
            foreach (var (key, value) in values) Environment.SetEnvironmentVariable(key, value);
            return LuckyVerifyOptions.FromEnvironment(isDevelopment: false);
        }
        finally
        {
            foreach (var (key, value) in previous) Environment.SetEnvironmentVariable(key, value);
        }
    }

    public async ValueTask DisposeAsync()
    {
        ReleaseSend();
        ReleaseVerify();
        _client?.Dispose();
        if (_api != null) await _api.DisposeAsync();
        _outbound?.Dispose();
        if (_provider != null) await _provider.DisposeAsync();
    }
}
