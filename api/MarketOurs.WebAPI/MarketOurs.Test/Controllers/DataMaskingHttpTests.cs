using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using MarketOurs.DataAPI.Attributes;
using MarketOurs.DataAPI.Configs;
using MarketOurs.WebAPI.Filters;
using MarketOurs.WebAPI.Middlewares;
using MarketOurs.WebAPI.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MarketOurs.Test.Controllers;

[TestFixture]
public class DataMaskingHttpTests
{
    private const string Email = "secret@synthetic.invalid";
    private const string Phone = "13800138000";
    private const string Payload = "{\"user\":{\"email\":\"" + Email + "\",\"phone\":\"" + Phone + "\"}}";

    [TestCase("identity")]
    [TestCase("gzip")]
    [TestCase("br")]
    [TestCase("identity", "application/problem+json")]
    public async Task MarkedJson_RealHttp_MaskedBeforeCompression(string encoding, string mediaType = "application/json")
    {
        var logs = new CaptureLogger();
        await using var app = Build(logs, mediaType);
        await app.StartAsync();
        using var client = Client(app);
        using var req = Request("/marked", encoding);
        using var response = await client.SendAsync(req);
        var raw = await response.Content.ReadAsByteArrayAsync();
        var actual = await Decode(raw, response.Content.Headers.ContentEncoding.SingleOrDefault());
        var json = JsonNode.Parse(actual)!;
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentEncoding.SingleOrDefault(), Is.EqualTo(encoding == "identity" ? null : encoding));
            Assert.That(json["user"]!["email"]!.GetValue<string>(), Is.EqualTo("se****@synthetic.invalid"));
            Assert.That(json["user"]!["phone"]!.GetValue<string>(), Is.EqualTo("138****8000"));
            Assert.That(actual, Does.Not.Contain(Email).And.Not.Contain(Phone));
            Assert.That(response.Content.Headers.ContentLength is null || response.Content.Headers.ContentLength == raw.Length, Is.True);
        });
    }

    [TestCase("/invalid", "identity")]
    [TestCase("/invalid", "gzip")]
    [TestCase("/invalid", "br")]
    [TestCase("/throw", "identity")]
    [TestCase("/nonjson", "identity")]
    public async Task MarkedBrokenBody_RealHttp_FailsClosed(string path, string encoding)
    {
        var logs = new CaptureLogger();
        await using var app = Build(logs);
        await app.StartAsync();
        using var client = Client(app);
        using var req = Request(path, encoding);
        using var response = await client.SendAsync(req);
        var raw = await response.Content.ReadAsByteArrayAsync();
        var actual = await Decode(raw, response.Content.Headers.ContentEncoding.SingleOrDefault());
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(actual, Does.Not.Contain(Email).And.Not.Contain(Phone));
            Assert.That(JsonNode.Parse(actual)!["error"]!.GetValue<string>(), Is.EqualTo("Response masking failed"));
            Assert.That(response.Content.Headers.ContentLength is null || response.Content.Headers.ContentLength == raw.Length, Is.True);
            Assert.That(string.Join("\n", logs.Events), Does.Not.Contain(Email).And.Not.Contain(Phone));
        });
    }

    [TestCase("/unmarked", 200)]
    [TestCase("/ignored", 200)]
    [TestCase("/empty", 204)]
    public async Task ExistingOptInAndEmptySemantics_Preserved(string path, int status)
    {
        await using var app = Build(new CaptureLogger());
        await app.StartAsync();
        using var client = Client(app);
        using var response = await client.GetAsync(path);
        var actual = await response.Content.ReadAsStringAsync();
        Assert.That((int)response.StatusCode, Is.EqualTo(status));
        Assert.That(actual, status == 204 ? Is.Empty : Is.EqualTo(Payload));
    }

    [Test]
    public async Task FailureRestoresOriginalBody_AndNeverLeaksException()
    {
        using var original = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Response.Body = original;
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new DataMaskingAttribute()), "synthetic"));
        var logs = new CaptureLogger();
        var middleware = new DataMaskingMiddleware(async ctx =>
        {
            ctx.Response.ContentType = "application/json";
            ctx.Response.ContentLength = Encoding.UTF8.GetByteCount(Payload);
            await ctx.Response.WriteAsync(Payload);
            throw new InvalidOperationException(Email);
        }, new TypedLogger(logs),
            new DataMaskingService(new MaskingConfig()));
        await middleware.InvokeAsync(context);
        Assert.Multiple(() =>
        {
            Assert.That(context.Response.Body, Is.SameAs(original));
            Assert.That(context.Response.StatusCode, Is.EqualTo(500));
            Assert.That(Encoding.UTF8.GetString(original.ToArray()), Does.Not.Contain(Email).And.Not.Contain(Phone));
            Assert.That(string.Join("\n", logs.Events), Does.Not.Contain(Email).And.Not.Contain(Phone));
        });
    }

    private static WebApplication Build(CaptureLogger logs, string mediaType = "application/json")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton(new MaskingConfig());
        builder.Services.AddSingleton<DataMaskingService>();
        builder.Services.AddResponseCompression(options =>
        {
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });
        var app = builder.Build();
        app.UseRouting();
        // Match production response order: buffer/mask first, compress afterwards.
        app.UseResponseCompression();
        app.UseMiddleware<DataMaskingMiddleware>();
        app.MapGet("/marked", async (HttpContext ctx) =>
        {
            ctx.Response.ContentType = mediaType + "; charset=utf-8";
            ctx.Response.ContentLength = Encoding.UTF8.GetByteCount(Payload);
            await ctx.Response.WriteAsync(Payload);
        }).WithMetadata(new DataMaskingAttribute());
        app.MapGet("/invalid", async (HttpContext ctx) =>
        {
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync("{\"email\":\"" + Email);
        }).WithMetadata(new DataMaskingAttribute());
        app.MapGet("/throw", async (HttpContext ctx) =>
        {
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(Payload);
            throw new InvalidOperationException(Email);
        }).WithMetadata(new DataMaskingAttribute());
        app.MapGet("/nonjson", async (HttpContext ctx) =>
        {
            ctx.Response.ContentType = "text/plain";
            await ctx.Response.WriteAsync(Email);
        }).WithMetadata(new DataMaskingAttribute());
        app.MapGet("/unmarked", WritePayload);
        app.MapGet("/ignored", WritePayload).WithMetadata(new DataMaskingAttribute(), new IgnoreDataMaskingAttribute());
        app.MapGet("/empty", () => Results.NoContent()).WithMetadata(new DataMaskingAttribute());
        return app;

        static async Task WritePayload(HttpContext ctx)
        {
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(Payload);
        }
    }

    private static HttpClient Client(WebApplication app) => new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None, UseProxy = false })
    {
        BaseAddress = new Uri(app.Urls.Single()), Timeout = TimeSpan.FromSeconds(10)
    };

    private static HttpRequestMessage Request(string path, string encoding)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        if (encoding != "identity") req.Headers.AcceptEncoding.ParseAdd(encoding);
        return req;
    }

    private static async Task<string> Decode(byte[] raw, string? encoding)
    {
        using var input = new MemoryStream(raw);
        using Stream stream = encoding switch
        {
            "gzip" => new GZipStream(input, CompressionMode.Decompress),
            "br" => new BrotliStream(input, CompressionMode.Decompress),
            null => input,
            _ => throw new InvalidOperationException("Unexpected Content-Encoding"),
        };
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private sealed class CaptureLogger : ILoggerProvider
    {
        public ConcurrentQueue<string> Events { get; } = new();
        public ILogger CreateLogger(string categoryName) => new TypedLogger(this);
        public void Dispose() { }
    }

    private sealed class TypedLogger(CaptureLogger sink) : ILogger<DataMaskingMiddleware>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            sink.Events.Enqueue(formatter(state, exception) + " " + exception?.ToString());
    }
}
