using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Middlewares;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using StackExchange.Redis;

// 使用同一套经过验证的临时 Testcontainers Redis，因此置于 Integration 的 SetUpFixture 命名空间。
namespace MarketOurs.Test.Integration;

/// <summary>真实 loopback API Kestrel、真实 Redis，以及可控的 loopback 假 LuckyVerify 服务。</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class ReviewFindingAnonymousRecoveryTests : IntegrationTestBase
{
    private const string Known = "known@synthetic.invalid";
    private const string Missing = "missing@synthetic.invalid";
    private const string KnownPhone = "13800138000";
    private const string MissingPhone = "13900139000";
    private const string KnownId = "synthetic-known-id";
    private const string Secret = "synthetic-app-secret";
    private const string ProviderDetail = "synthetic-provider-detail";
    private const string Scene = VerificationScenes.PasswordReset;

    private IConnectionMultiplexer _redis = null!;

    [SetUp]
    public void Setup()
    {
        _redis = CreateRedisConnection();
        _redis.GetDatabase().Execute("FLUSHDB");
    }

    [TearDown]
    public void TearDown() => _redis?.Dispose();

    [TestCase(429, "{\"error\":\"rate_limited\"}")]
    [TestCase(503, "{\"error\":\"unavailable\"}")]
    [TestCase(400, "{\"error\":\"invalid_proof\"}")]
    [TestCase(400, "{\"error\":\"invalid_email\"}")]
    [TestCase(200, "{\"sent\":false}")]
    [TestCase(200, "not-json")]
    public async Task ReviewFindingAnonymous429_ProviderFailure_IsIndistinguishableFromUnknown(int status, string body)
    {
        await using var fixture = await Start(luckyVerify: true, (status, body));
        await SeedProof("proof-unknown");
        await SeedProof("proof-known");

        var unknown = await fixture.Forgot(Missing, "proof-unknown");
        Assert.That(fixture.ProviderCalls, Is.Zero, "unknown account must not cause a provider request");
        Assert.That(Keys(), Is.EquivalentTo(new[] { CacheKeys.LuckyVerifyProof(Scene, "proof-known"), Gate(Missing) }),
            "unknown account must not create a token or binding");

        var known = await fixture.Forgot(Known, "proof-known");
        Assert.Multiple(() =>
        {
            Assert.That(fixture.ProviderCalls, Is.EqualTo(1), "the known account must really reach the failing provider");
            Assert.That(unknown.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(known, Is.EqualTo(unknown), "public status and body must not reveal account existence");
            Assert.That(Keys(), Is.EquivalentTo(new[] { Gate(Known), Gate(Missing) }),
                "no binding for an OTP that was not accepted, proof consumed, identical gates");
        });
        fixture.AssertWithheldFailureLoggedWithoutPii();
    }

    [Test]
    public async Task ReviewFindingAnonymous429_LocalGateAndProof_RemainPublicAndIdentical()
    {
        await using var fixture = await Start(luckyVerify: true, (200, "{\"sent\":true}"));
        var db = _redis.GetDatabase();
        foreach (var proof in new[] { "proof-known", "proof-unknown", "proof-gated" }) await SeedProof(proof);

        var knownInvalid = await fixture.Forgot(Known, "proof-absent");
        var unknownInvalid = await fixture.Forgot(Missing, "proof-absent");
        Assert.That(fixture.ProviderCalls, Is.Zero);
        // 正常发送仍创建绑定，且公开响应相同；门禁由产品自身持有。
        var knownSent = await fixture.Forgot(Known, "proof-known");
        var unknownSent = await fixture.Forgot(Missing, "proof-unknown");
        var knownGated = await fixture.Forgot(Known, "proof-gated");
        var unknownGated = await fixture.Forgot(Missing, "proof-gated");
        Assert.Multiple(() =>
        {
            Assert.That(knownInvalid.Status, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(knownInvalid, Is.EqualTo(unknownInvalid));
            Assert.That(knownSent.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(knownSent, Is.EqualTo(unknownSent));
            Assert.That(knownGated.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(knownGated, Is.EqualTo(unknownGated));
            Assert.That(fixture.ProviderCalls, Is.EqualTo(1));
            Assert.That(db.StringGet(CacheKeys.LuckyVerifyBinding(Scene, Known)).ToString(), Is.EqualTo(KnownId));
            Assert.That(db.KeyExists(CacheKeys.LuckyVerifyBinding(Scene, Missing)), Is.False);
        });
    }

    [Test]
    public async Task ReviewFindingAnonymous429_OtherScenes_StillReportProviderRateLimit()
    {
        await using var fixture = await Start(luckyVerify: true, (429, "{\"error\":\"rate_limited\"}"));
        await SeedProof("proof-direct");
        var error = Assert.ThrowsAsync<MarketOurs.DataAPI.Exceptions.BusinessException>(() =>
            fixture.Lucky.SendEmailCodeAsync(Scene, Known, "proof-direct", KnownId));
        Assert.That(error!.HttpStatusCode, Is.EqualTo(429));
        Assert.That(error.ErrorCode, Is.EqualTo(MarketOurs.DataAPI.Exceptions.ErrorCode.TooManyRequests));
    }

    [TestCase(Known, Missing, false)]
    [TestCase(Known, Missing, true)]
    [TestCase(KnownPhone, MissingPhone, true)]
    public async Task ReviewFindingAnonymous429_LocalCodeDeliveryFailure_IsIndistinguishableFromUnknown(
        string knownAccount, string missingAccount, bool throws)
    {
        await using var fixture = await Start(luckyVerify: false, (500, ""), throws);
        var unknown = await fixture.Forgot(missingAccount, "synthetic-proof");
        Assert.That(Keys(), Is.Empty);
        Assert.That(fixture.DeliveryAttempts, Is.Zero);
        var known = await fixture.Forgot(knownAccount, "synthetic-proof");
        Assert.Multiple(() =>
        {
            Assert.That(fixture.DeliveryAttempts, Is.EqualTo(1));
            Assert.That(unknown.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(known, Is.EqualTo(unknown));
        });
        fixture.AssertWithheldFailureLoggedWithoutPii();
    }

    private Task SeedProof(string proof) =>
        _redis.GetDatabase().StringSetAsync(CacheKeys.LuckyVerifyProof(Scene, proof), "1", TimeSpan.FromMinutes(3));

    private static string Gate(string email) => CacheKeys.LuckyVerifyBinding(Scene, email) + ":recovery-gate";

    private string[] Keys() => _redis.GetServer(_redis.GetEndPoints().Single()).Keys(pattern: "*")
        .Select(key => key.ToString()).ToArray();

    private async Task<Fixture> Start(bool luckyVerify, (int Status, string Body) provider, bool deliveryThrows = false)
    {
        var fixture = new Fixture();
        var providerBuilder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        providerBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        providerBuilder.Logging.ClearProviders();
        fixture.Provider = providerBuilder.Build();
        fixture.Provider.MapPost("/api/server/email/send", async (HttpContext context) =>
        {
            Interlocked.Increment(ref fixture.ProviderCalls);
            context.Response.StatusCode = provider.Status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(provider.Body);
        });
        await fixture.Provider.StartAsync();

        var user = new UserModel { Id = KnownId, Name = "Synthetic", Email = Known, Phone = KnownPhone, IsActive = true };
        var repo = new Mock<IUserRepo>();
        repo.Setup(r => r.GetByAccountAsync(It.IsAny<string>())).ReturnsAsync((UserModel?)null);
        repo.Setup(r => r.GetByAccountAsync(Known)).ReturnsAsync(user);
        repo.Setup(r => r.GetByAccountAsync(KnownPhone)).ReturnsAsync(user);
        var email = new Mock<IEmailService>(MockBehavior.Strict);
        email.Setup(e => e.SendEmailWithTemplateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<object>(), It.IsAny<bool>())).Returns(() =>
        {
            Interlocked.Increment(ref fixture.DeliveryAttempts);
            return deliveryThrows
                ? Task.FromException<bool>(new HttpRequestException(ProviderDetail + Known))
                : Task.FromResult(false);
        });
        var sms = new Mock<ISmsService>(MockBehavior.Strict);
        sms.Setup(s => s.RequestAsync(It.IsAny<string>(), It.IsAny<SmsModel>())).Returns(() =>
        {
            Interlocked.Increment(ref fixture.DeliveryAttempts);
            return Task.FromException<SmsResponse>(new HttpRequestException(ProviderDetail + KnownPhone));
        });
        var captcha = new Mock<ICaptchaService>(MockBehavior.Strict);
        captcha.Setup(c => c.ValidateCaptchaTokenAsync("synthetic-proof")).ReturnsAsync(true);

        fixture.Outbound = new HttpClient(new HttpClientHandler { UseProxy = false })
            { BaseAddress = new Uri(fixture.Provider.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        var factory = LoggerFactory.Create(logging => logging.AddProvider(fixture.Logs));
        fixture.Lucky = new LuckyVerifyClient(fixture.Outbound, luckyVerify ? Options() : new LuckyVerifyOptions(),
            [_redis], factory.CreateLogger<LuckyVerifyClient>());
        var users = new UserService(repo.Object, email.Object, sms.Object, new SmsConfig { Signature = "Synthetic" },
            [_redis], factory.CreateLogger<UserService>(), fixture.Lucky);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(fixture.Logs);
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IUserService>(users);
        builder.Services.AddSingleton(new Mock<ILoginService>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(captcha.Object);
        builder.Services.AddSingleton(fixture.Lucky);
        fixture.Api = builder.Build();
        fixture.Api.UseMiddleware<GlobalExceptionMiddleware>();
        fixture.Api.MapControllers();
        await fixture.Api.StartAsync();
        fixture.Client = new HttpClient(new HttpClientHandler { UseProxy = false })
            { BaseAddress = new Uri(fixture.Api.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        return fixture;
    }

    /// <summary>选项只能由环境变量构造；仅在构造期间设置合成值并立即还原。</summary>
    private static LuckyVerifyOptions Options()
    {
        var values = new Dictionary<string, string>
        {
            ["LUCKYVERIFY_SCENES"] = Scene,
            ["LUCKYVERIFY_APP_ID"] = "synthetic-app",
            ["LUCKYVERIFY_APP_SECRET"] = Secret,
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

    private sealed class Fixture : IAsyncDisposable
    {
        public int ProviderCalls;
        public int DeliveryAttempts;
        public WebApplication Provider = null!;
        public WebApplication Api = null!;
        public HttpClient Client = null!;
        public HttpClient Outbound = null!;
        public LuckyVerifyClient Lucky = null!;
        public CaptureLogger Logs { get; } = new();

        public async Task<(HttpStatusCode Status, string Body)> Forgot(string account, string proof)
        {
            using var response = await Client.PostAsJsonAsync("/Auth/forgot-password",
                new { Account = account, CaptchaToken = proof });
            var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
            json.Remove("requestId");
            json.Remove("timestamp");
            return (response.StatusCode, json.ToJsonString());
        }

        public void AssertWithheldFailureLoggedWithoutPii()
        {
            var all = string.Join("\n", Logs.Events.Select(e => e.Text));
            Assert.Multiple(() =>
            {
                Assert.That(Logs.Events.Any(e => e.Level >= LogLevel.Warning && e.Text.Contains("Password recovery delivery failed")),
                    Is.True, "a withheld failure must stay observable internally");
                foreach (var sensitive in new[] { Known, Missing, KnownPhone, MissingPhone, KnownId, Secret, ProviderDetail, "proof-known", "proof-unknown" })
                    Assert.That(all, Does.Not.Contain(sensitive));
            });
        }

        public async ValueTask DisposeAsync()
        {
            Client?.Dispose();
            Outbound?.Dispose();
            if (Api != null) await Api.DisposeAsync();
            if (Provider != null) await Provider.DisposeAsync();
        }
    }

    private sealed class CaptureLogger : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<(LogLevel Level, string Text)> Events { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Events.Enqueue((logLevel, formatter(state, exception) + " " + exception));
        public void Dispose() { }
    }
}
