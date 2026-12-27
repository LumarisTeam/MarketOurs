using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Attributes;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Filters;
using MarketOurs.WebAPI.Middlewares;
using MarketOurs.WebAPI.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace MarketOurs.Test.Controllers;

/// <summary>真实 Kestrel，中间件顺序与生产一致：全局异常 → 压缩 → 路由/认证 → 脱敏 → 端点。</summary>
[TestFixture]
public class ReviewFindingBusinessMaskingTests
{
    private const string Email = "secret@synthetic.invalid";
    private const string Phone = "13800138000";
    private const string Payload = "{\"user\":{\"email\":\"" + Email + "\",\"phone\":\"" + Phone + "\"}}";

    [TestCase("identity")]
    [TestCase("gzip")]
    [TestCase("br")]
    public async Task ReviewFindingBusiness404_DeletedProfile_KeepsStandardStatusAndSchema(string encoding)
    {
        var logs = new CaptureLogger();
        await using var app = await Start(logs);
        var profile = await Get(app, "/User/profile", encoding);
        // 同一异常在未脱敏端点上由 GlobalExceptionMiddleware 生成的标准契约。
        var standard = await Get(app, "/standard", "identity");
        Assert.Multiple(() =>
        {
            Assert.That(profile.Status, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(profile.MediaType, Is.EqualTo("application/json"));
            Assert.That(profile.Json["errorCode"]?.GetValue<int>(), Is.EqualTo(ErrorCode.UserNotFound));
            Assert.That(profile.Json["requestId"]?.GetValue<string>(), Is.Not.Empty.And.EqualTo(profile.RequestId));
            Assert.That(Stable(profile.Json), Is.EqualTo(Stable(standard.Json)));
        });
    }

    [TestCase("/partial-404", "identity", 404, ErrorCode.UserNotFound)]
    [TestCase("/partial-404", "gzip", 404, ErrorCode.UserNotFound)]
    [TestCase("/partial-404", "br", 404, ErrorCode.UserNotFound)]
    [TestCase("/partial-429", "identity", 429, ErrorCode.TooManyRequests)]
    [TestCase("/partial-503", "identity", 503, ErrorCode.ExternalServiceFailed)]
    public async Task ReviewFindingBusiness404_PartialBufferAndExceptionText_AreNeverDisclosed(
        string path, string encoding, int status, int errorCode)
    {
        var logs = new CaptureLogger();
        await using var app = await Start(logs);
        var actual = await Get(app, path, encoding);
        Assert.Multiple(() =>
        {
            Assert.That((int)actual.Status, Is.EqualTo(status));
            Assert.That(actual.Json["code"]?.GetValue<int>(), Is.EqualTo(status));
            Assert.That(actual.Json["errorCode"]?.GetValue<int>(), Is.EqualTo(errorCode));
            Assert.That(actual.Json["errorName"]?.GetValue<string>(), Is.EqualTo(ErrorCode.GetName(errorCode)));
            Assert.That(actual.Json["message"]?.GetValue<string>(), Is.Not.Empty);
            Assert.That(actual.HasETag, Is.False, "validators of the discarded body must not survive");
            AssertNoLeak(actual, logs);
        });
    }

    [TestCase("/unknown-exception")]
    [TestCase("/invalid-business-status")]
    public async Task ReviewFindingBusiness404_OtherExceptions_KeepFixedSafeResponse(string path)
    {
        var logs = new CaptureLogger();
        await using var app = await Start(logs);
        var actual = await Get(app, path, "identity");
        Assert.Multiple(() =>
        {
            Assert.That(actual.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(actual.Json["error"]?.GetValue<string>(), Is.EqualTo("Response masking failed"));
            AssertNoLeak(actual, logs);
        });
    }

    private static void AssertNoLeak(Result actual, CaptureLogger logs)
    {
        Assert.That(actual.Json.ToJsonString(), Does.Not.Contain(Email).And.Not.Contain(Phone));
        Assert.That(actual.Text, Does.Not.Contain(Email).And.Not.Contain(Phone));
        Assert.That(string.Join("\n", logs.Events), Does.Not.Contain(Email).And.Not.Contain(Phone));
    }

    private static string Stable(JsonNode json)
    {
        var copy = json.DeepClone().AsObject();
        copy.Remove("requestId");
        copy.Remove("timestamp");
        return copy.ToJsonString();
    }

    private static async Task<WebApplication> Start(CaptureLogger logs)
    {
        var users = new Mock<IUserService>(MockBehavior.Strict);
        users.Setup(u => u.GetByIdAsync("synthetic-deleted")).ReturnsAsync((UserDto?)null!);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton(new MaskingConfig());
        builder.Services.AddSingleton<DataMaskingService>();
        builder.Services.AddSingleton(users.Object);
        builder.Services.AddSingleton(new Mock<IFollowService>(MockBehavior.Strict).Object);
        builder.Services.AddControllers().AddApplicationPart(typeof(UserController).Assembly);
        builder.Services.AddAuthentication("Synthetic")
            .AddScheme<AuthenticationSchemeOptions, SyntheticAuth>("Synthetic", null);
        builder.Services.AddAuthorization();
        builder.Services.AddResponseCompression(options =>
        {
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });
        var app = builder.Build();
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseResponseCompression();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<DataMaskingMiddleware>();
        app.MapControllers();
        app.MapGet("/standard", (HttpContext _) =>
            Task.FromException(new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在")));
        Partial("/partial-404", () => new ResourceAccessException(ErrorCode.UserNotFound, "missing " + Email,
            Email, Phone, "detail " + Phone, new InvalidOperationException(Email)));
        Partial("/partial-429", () => new BusinessException(ErrorCode.TooManyRequests, "limited " + Email, 429, Phone));
        Partial("/partial-503", () => new BusinessException(ErrorCode.ExternalServiceFailed, "failed " + Email, 503, Phone));
        Partial("/unknown-exception", () => new InvalidOperationException(Email + Phone));
        Partial("/invalid-business-status", () => new CustomException(ErrorCode.UserNotFound, Email, 200, Phone));
        await app.StartAsync();
        return app;

        void Partial(string path, Func<Exception> failure) => app.MapGet(path, async (HttpContext context) =>
        {
            context.Response.ContentType = "application/json";
            context.Response.Headers.ETag = "\"synthetic\"";
            context.Response.ContentLength = Encoding.UTF8.GetByteCount(Payload);
            await context.Response.WriteAsync(Payload);
            throw failure();
        }).WithMetadata(new DataMaskingAttribute());
    }

    private static async Task<Result> Get(WebApplication app, string path, string encoding)
    {
        using var client = new HttpClient(new HttpClientHandler
            { AutomaticDecompression = DecompressionMethods.None, UseProxy = false })
        {
            BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10)
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (encoding != "identity") request.Headers.AcceptEncoding.ParseAdd(encoding);
        using var response = await client.SendAsync(request);
        await using var raw = await response.Content.ReadAsStreamAsync();
        var actualEncoding = response.Content.Headers.ContentEncoding.SingleOrDefault();
        Assert.That(actualEncoding, Is.EqualTo(encoding == "identity" ? null : encoding));
        await using Stream decoded = actualEncoding switch
        {
            "gzip" => new GZipStream(raw, CompressionMode.Decompress),
            "br" => new BrotliStream(raw, CompressionMode.Decompress),
            _ => raw
        };
        using var reader = new StreamReader(decoded);
        var text = await reader.ReadToEndAsync();
        return new Result(response.StatusCode, response.Content.Headers.ContentType?.MediaType, text, JsonNode.Parse(text)!,
            response.Headers.TryGetValues("X-Request-ID", out var ids) ? ids.First() : null, response.Headers.ETag != null);
    }

    private sealed record Result(HttpStatusCode Status, string? MediaType, string Text, JsonNode Json,
        string? RequestId, bool HasETag);

    private sealed class SyntheticAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "synthetic-deleted")], "Synthetic")), "Synthetic")));
    }

    private sealed class CaptureLogger : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Events { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Events.Enqueue(formatter(state, exception) + " " + exception);
        public void Dispose() { }
    }
}
