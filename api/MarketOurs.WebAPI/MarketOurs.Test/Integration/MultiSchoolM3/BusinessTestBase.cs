using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.DataAPI.Services.Storage;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.Integration.MultiSchoolM2;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration.MultiSchoolM3;

/// <summary>合成推送通道：只记录，不产生网络请求；可按令牌注入故障。</summary>
public sealed class FakePush : IPushService
{
    public ConcurrentQueue<PushSendRequest> Sent { get; } = new();
    public Func<PushSendRequest, Exception?> Fault { get; set; } = _ => null;

    public Task SendPushNotificationAsync(PushSendRequest request)
    {
        if (Fault(request) is { } error) throw error;
        Sent.Enqueue(request);
        return Task.CompletedTask;
    }
}

/// <summary>合成 AI 审核；敏感词过滤使用真实实现。</summary>
public sealed class FakeAi : IAIService
{
    public Func<string, Task<string>> Handler { get; set; } = _ => Task.FromResult("");
    public ConcurrentQueue<string> Seen { get; } = new();

    public Microsoft.SemanticKernel.Kernel GetKernel() => throw new NotSupportedException();
    public Task<string> GetChatResponseAsync(string prompt) => throw new NotSupportedException();

    public Task<string> Review(string text)
    {
        Seen.Enqueue(text);
        return Handler(text);
    }
}

public sealed class CapturedLogs : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Lines { get; } = new();
    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Lines.Enqueue(formatter(state, exception) + " " + exception);
    public void Dispose() { }
}

/// <summary>在真实认证、数据库与 Redis 之上增加：本机私有存储、公开静态目录、合成推送与 AI，以及可控的真实事件消费者。</summary>
public abstract class BusinessTestBase(Provider provider) : AccountTestBase(provider)
{
    protected const string A2Member = A2;
    protected const string B2 = "acct-pilot-b-2";
    protected const string B2Member = "mbr-pilot-b-2";
    protected const string BMod = "acct-pilot-b-mod";
    protected static readonly string AId = XauatSchool.Id;

    protected readonly FakePush Push = new();
    protected readonly FakeAi Ai = new();
    protected readonly CapturedLogs Logs = new();

    /// <summary>用例之间不共享替身状态。</summary>
    [TearDown]
    public void ResetFakes()
    {
        Push.Sent.Clear();
        Push.Fault = _ => null;
        Ai.Seen.Clear();
        Ai.Handler = _ => Task.FromResult("");
        Logs.Lines.Clear();
    }

    protected override void Configure(IServiceCollection services)
    {
        services.AddSingleton(new AIConfig());
        services.Replace(ServiceDescriptor.Singleton<IPushService>(Push));
        services.Replace(ServiceDescriptor.Singleton<IAIService>(Ai));
        services.Replace(ServiceDescriptor.Singleton<IPrivateObjectStore>(p =>
            new LocalPrivateObjectStore(new PrivateStorageConfig { Provider = "Local" }, p.GetRequiredService<IWebHostEnvironment>())));
        services.AddLogging(l => l.AddProvider(Logs).SetMinimumLevel(LogLevel.Debug));
        services.AddSingleton<IStartupFilter, PublicFiles>();
    }

    /// <summary>与生产相同，Web 根目录下的文件直接公开。</summary>
    private sealed class PublicFiles(IWebHostEnvironment environment) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            var root = Directory.CreateDirectory(Path.Combine(environment.ContentRootPath, "wwwroot")).FullName;
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(root) });
            next(app);
        };
    }

    protected SchoolEventBackgroundService Consumer(IServiceProvider? services = null) =>
        ActivatorUtilities.CreateInstance<SchoolEventBackgroundService>(services ?? Host.Services);

    protected async Task RunEventsAsync()
    {
        using var consumer = Consumer();
        await consumer.RunOnceAsync();
    }

    protected async Task<string> TokenAsync(string slug, string account) => (await Host.SchoolSessionAsync(slug, account)).Access;
    protected Task<Reply> DeleteAsync(string path, string? token) => Host.SendAsync(HttpMethod.Delete, path, token);
    protected static List<JsonNode> Items(Reply reply) => (reply.Data is JsonArray list ? list : reply.Data["items"]!.AsArray()).Select(n => n!).ToList();
    protected static List<string> Ids(Reply reply) => Items(reply).Select(i => i["id"]!.GetValue<string>()).ToList();

    protected IDatabase RedisDb => Host.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();

    protected async Task<List<string>> RedisKeysAsync(string pattern)
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(TestAssemblySetup.RedisConnectionString!);
        var keys = new List<string>();
        await foreach (var key in redis.GetServers()[0].KeysAsync(pattern: pattern)) keys.Add(key!);
        return keys;
    }

    private static readonly string[] BusinessTables =
    [
        "posts", "comments", "post_tags", "teacher_comments", "PostModelUserModel", "PostModelUserModel1", "CommentModelUserModel", "CommentModelUserModel1",
        "user_follows", "user_blocks", "reports", "notifications", "sensitive_words", "attachments", "attachment_references", "school_events", "audit_events", "device_bindings", "school_members"
    ];

    /// <summary>一校全部业务行与互动集合，用于证明越权请求没有副作用。</summary>
    protected async Task<List<string>> SchoolSnapshotAsync(string schoolId)
    {
        var rows = new List<string>();
        foreach (var table in BusinessTables)
            rows.AddRange((await Host.Database.QueryAsync($"SELECT * FROM \"{table}\" WHERE \"SchoolId\" = '{schoolId}'")).Select(r => table + ": " + r).Order(StringComparer.Ordinal));
        foreach (var key in (await RedisKeysAsync($"mo:v2:s:{schoolId}:*likes")).Order())
            rows.Add($"{key} = {string.Join(',', (await RedisDb.SetMembersAsync(key)).Select(v => v.ToString()).Order())}");
        return rows;
    }

    protected static byte[] Png(int seed = 0)
    {
        using var image = new Image<Rgba32>(8, 8, new Rgba32((byte)seed, 20, 30));
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    protected async Task<Reply> UploadAsync(string slug, string token, string? ticket = null, byte[]? content = null, string name = "a.png", int count = 1)
    {
        ticket ??= (await Host.PostAsync($"/v2/s/{slug}/File/upload/ticket", null, token)).Str("ticket")!;
        using var form = new MultipartFormDataContent();
        for (var i = 0; i < count; i++) form.Add(new ByteArrayContent(content ?? Png(i)), "file", name);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v2/s/{slug}/File/upload") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Upload-Ticket", ticket);
        using var response = await Host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return new Reply((int)response.StatusCode, text.StartsWith('{') ? JsonNode.Parse(text) : null, text);
    }

    protected async Task<string> UploadOneAsync(string slug, string token)
    {
        var reply = await UploadAsync(slug, token);
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
        return Ids(reply).Single();
    }

    protected async Task<(int Status, HttpResponseHeaders Headers, byte[] Body, string? Type)> FileAsync(string path, string? token = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await Host.Http.SendAsync(request);
        return ((int)response.StatusCode, response.Headers, await response.Content.ReadAsByteArrayAsync(), response.Content.Headers.ContentType?.MediaType);
    }

    protected async Task<Reply> TransitionAsync(string platform, string school, string action, string reason = "synthetic")
    {
        var version = (await Host.GetAsync("/v2/platform/schools/" + school, platform)).Data["version"]!.GetValue<int>();
        return await Host.PostAsync($"/v2/platform/schools/{school}/{action}", new { expectedVersion = version, reason }, platform, Guid.NewGuid().ToString("N"));
    }

    protected async Task ConfigureAsync(string platform, string school, JsonObject change)
    {
        change["expectedVersion"] = (await Host.GetAsync("/v2/platform/schools/" + school, platform)).Data["version"]!.GetValue<int>();
        var reply = await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/" + school, platform, change, Guid.NewGuid().ToString("N"));
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
    }
}
