using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Extensions;
using MarketOurs.WebAPI.Middlewares;
using MarketOurs.WebAPI.Schools;
using MarketOurs.WebAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>会话令牌对。</summary>
public sealed record Tokens(string Access, string Refresh);

/// <summary>响应摘要。</summary>
public sealed record Reply(int Status, JsonNode? Json, string Text)
{
    public JsonNode Data => Json?["data"] ?? throw new AssertionException($"no data: {Status} {Text}");
    public string? Str(string name) => Data[name]?.GetValue<string>();
    public Tokens Tokens => new(Data["tokens"]!["accessToken"]!.GetValue<string>(), Data["tokens"]!["refreshToken"]!.GetValue<string>());
    public Tokens Pair => new(Str("accessToken")!, Str("refreshToken")!);
    public bool HasSession => Text.Contains("accessToken", StringComparison.OrdinalIgnoreCase) && Json?["data"]?["tokens"] is not null and not JsonValue;
}

/// <summary>记录全部外发内容的合成通道，不产生任何真实请求。</summary>
public sealed class FakeDelivery : IEmailService, ISmsService
{
    public ConcurrentQueue<(string To, string Subject, string Model)> Sent { get; } = new();

    public Task<bool> SendEmailAsync(string to, string subject, string body, bool isHtml = false)
    {
        Sent.Enqueue((to, subject, body));
        return Task.FromResult(true);
    }

    public Task<bool> SendEmailWithTemplateAsync(string to, string subject, string templateContent, object model, bool isHtml = true) =>
        SendEmailAsync(to, subject, model.ToString()!);

    public async Task<SmsResponse> RequestAsync(string action, SmsModel data)
    {
        var message = (UniSmsModel)data;
        Sent.Enqueue((message.To, "sms", $"token = {message.TemplateData["code"]},"));
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"code":"0","message":"OK","data":{}}""") };
        return await UniResponse.CreateAsync(response);
    }

    public string LastCode(string to) => Regex.Match(Sent.Last(m => m.To.Equals(to, StringComparison.OrdinalIgnoreCase)).Model, @"token = (\w+)").Groups[1].Value;
    public string LastInvite(string to) => Regex.Match(Sent.Last(m => m.To.Equals(to, StringComparison.OrdinalIgnoreCase)).Model, @"code = (\w+)").Groups[1].Value;
}

/// <summary>可注入故障的合成存储。PrivateReady 仅用于验证状态机；生产实现始终报告 T13 未完成。</summary>
public sealed class SyntheticSchoolStorage : ISchoolStorageProvisioner
{
    public bool Broken { get; set; }
    public bool PrivateReady { get; set; } = true;
    public ConcurrentQueue<string> Prepared { get; } = new();

    public Task PrepareAsync(string schoolId, CancellationToken ct)
    {
        if (Broken) throw new IOException("synthetic storage outage");
        Prepared.Enqueue(schoolId);
        return Task.CompletedTask;
    }

    public Task<PrivateStorageReadiness> VerifyPrivateAccessAsync(string schoolId, CancellationToken ct) =>
        Task.FromResult(new PrivateStorageReadiness(PrivateReady, PrivateReady ? "synthetic" : "synthetic private storage is not ready"));
}

/// <summary>到测试 Redis 容器的本机转发，可真实中断并恢复连接。</summary>
public sealed class RedisLink : IAsyncDisposable
{
    private readonly EndPoint _target;
    private readonly ConcurrentBag<TcpClient> _clients = [];
    private TcpListener? _listener;
    public int Port { get; }

    public RedisLink(string host, int port)
    {
        _target = new DnsEndPoint(host, port);
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptAsync(_listener);
    }

    public void Break()
    {
        _listener?.Stop();
        _listener = null;
        while (_clients.TryTake(out var client)) client.Dispose();
    }

    public void Restore()
    {
        _listener = new TcpListener(IPAddress.Loopback, Port);
        _listener.Start();
        _ = AcceptAsync(_listener);
    }

    private async Task AcceptAsync(TcpListener listener)
    {
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                var upstream = new TcpClient();
                _clients.Add(client);
                _clients.Add(upstream);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await upstream.Client.ConnectAsync(_target);
                        await Task.WhenAny(client.GetStream().CopyToAsync(upstream.GetStream()), upstream.GetStream().CopyToAsync(client.GetStream()));
                    }
                    catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { }
                    finally
                    {
                        client.Dispose();
                        upstream.Dispose();
                    }
                });
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException) { }
    }

    public ValueTask DisposeAsync()
    {
        Break();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// 进程内真实 Kestrel，认证链与生产一致：JwtService 签发、SchoolSessionAuthentication 验签与会话核对、真实 Redis 与数据库。
/// 第三方登录使用框架的 OAuthHandler 指向本机合成提供方；邮件、短信、滑块与存储为模拟。不执行 Program，不读取 .env。
/// </summary>
public sealed class AccountTestHost : IAsyncDisposable
{
    public const string Password = "Synthetic-Pass-1";
    private static readonly string PasswordHash = Password.StringToHash();

    private readonly WebApplication _app;
    private readonly WebApplication _provider;
    private readonly IConnectionMultiplexer _redis;
    private readonly string _keys;

    public SchoolDatabase Database { get; }
    public HttpClient Http { get; }
    public RedisLink Redis { get; }
    public FakeDelivery Delivery { get; }
    public SyntheticSchoolStorage Storage { get; }
    public FakeProvider Provider { get; }
    public IServiceProvider Services => _app.Services;
    public string ContentRoot => _keys;
    private Action<IServiceCollection>? _configure;

    /// <summary>同一数据库、Redis 与签名密钥上的第二个应用实例，拥有独立的进程内缓存。</summary>
    public async Task<WebApplication> StartPeerAsync()
    {
        var peer = Build(Database, _redis, Redis.Port, _keys, Delivery, Storage, Address(_provider), _configure);
        await peer.StartAsync();
        return peer;
    }

    public ReviewMessageQueue ReviewQueue => Services.GetRequiredService<ReviewMessageQueue>();

    private AccountTestHost(SchoolDatabase database, WebApplication app, WebApplication provider, IConnectionMultiplexer redis,
        RedisLink link, string keys, FakeDelivery delivery, SyntheticSchoolStorage storage, FakeProvider fake)
    {
        (Database, _app, _provider, _redis, Redis, _keys, Delivery, Storage, Provider) = (database, app, provider, redis, link, keys, delivery, storage, fake);
        Http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false }) { BaseAddress = new Uri(Address(app)) };
    }

    public static async Task<AccountTestHost> StartAsync(Provider provider, bool publicB = false, Action<IServiceCollection>? configure = null, SchoolDatabase? existing = null, bool verifyContacts = true)
    {
        var database = existing ?? await SchoolDatabase.CreateCurrentAsync(provider);
        if (existing == null) await DualSchoolDatabase.SeedAsync(database, publicB);
        await database.ExecuteAsync($"UPDATE \"users\" SET \"Password\" = '{PasswordHash}', \"IsEmailVerified\" = {(verifyContacts ? "(1 = 1)" : "\"IsEmailVerified\"")}");

        var admin = ConfigurationOptions.Parse(TestAssemblySetup.RedisConnectionString!);
        await using (var direct = await ConnectionMultiplexer.ConnectAsync(admin)) await direct.GetDatabase().ExecuteAsync("FLUSHDB");
        var endpoint = (DnsEndPoint)(admin.EndPoints[0] is DnsEndPoint dns ? dns : new DnsEndPoint(((IPEndPoint)admin.EndPoints[0]).Address.ToString(), ((IPEndPoint)admin.EndPoints[0]).Port));
        var link = new RedisLink(endpoint.Host, endpoint.Port);
        var redis = await ConnectionMultiplexer.ConnectAsync(new ConfigurationOptions
        {
            EndPoints = { { "127.0.0.1", link.Port } }, AbortOnConnectFail = false, SyncTimeout = 1500, AsyncTimeout = 1500, ConnectTimeout = 1500, AllowAdmin = true
        });

        var fake = new FakeProvider();
        var oauth = await fake.StartAsync();
        var keys = Directory.CreateTempSubdirectory("marketours-m2-keys-").FullName;
        var delivery = new FakeDelivery();
        var storage = new SyntheticSchoolStorage();
        var app = Build(database, redis, link.Port, keys, delivery, storage, Address(oauth), configure);
        await app.StartAsync();
        return new AccountTestHost(database, app, oauth, redis, link, keys, delivery, storage, fake) { _configure = configure };
    }

    private static WebApplication Build(SchoolDatabase database, IConnectionMultiplexer redis, int redisPort, string keys, FakeDelivery delivery,
        SyntheticSchoolStorage storage, string oauth, Action<IServiceCollection>? configure)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { EnvironmentName = "Testing", ContentRootPath = keys });
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        var services = builder.Services;
        services.AddRoutingCore();
        services.AddLogging();
        services.AddHttpClient();
        services.AddSchoolIsolation((_, options) => database.Configure(options), 16);
        services.RegisterRepositoriesAndServices();
        services.RegisterSecurityServices();
        services.RemoveAll<IHostedService>();
        services.AddSingleton(redis);
        services.AddStackExchangeRedisCache(o => o.Configuration = $"127.0.0.1:{redisPort},abortConnect=false");
        services.AddMemoryCache(o => o.SizeLimit = 1000);
        services.AddSingleton(new HotListConfig());
        services.AddSingleton(new SmsConfig { Signature = "Synthetic", Endpoint = "invalid.invalid" });
        services.AddSingleton(new JwtConfig
        {
            Issuer = "synthetic", Audience = "synthetic",
            RsaPrivateKeyPath = Path.Combine(keys, "private.pem"), RsaPublicKeyPath = Path.Combine(keys, "public.pem")
        });
        services.AddSingleton<RsaKeyManager>();
        services.AddSingleton(LuckyVerifyOptions.FromEnvironment(false));
        services.AddHttpClient<LuckyVerifyClient>();

        services.Replace(ServiceDescriptor.Singleton<IEmailService>(delivery));
        services.Replace(ServiceDescriptor.Singleton<ISmsService>(delivery));
        services.Replace(ServiceDescriptor.Scoped<ISchoolStorageProvisioner>(_ => storage));
        // 部署默认锁定开校；合成宿主显式打开，锁定行为由 M5M6 用例验证。
        services.Replace(ServiceDescriptor.Singleton(new MarketOurs.DataAPI.Services.Schools.SchoolCreationGate("synthetic-approval")));
        services.RemoveAll<IStorageService>();
        services.AddSingleton(new Mock<IStorageService>(MockBehavior.Strict).Object);
        var captcha = new Mock<ICaptchaService>();
        captcha.Setup(c => c.ValidateCaptchaTokenAsync("synthetic-captcha")).ReturnsAsync(true);
        services.Replace(ServiceDescriptor.Singleton(captcha.Object));
        var location = new Mock<IIpLocationService>();
        string? ip = null;
        location.Setup(l => l.GetClientIpAndLocation(It.IsAny<HttpContext>(), out ip)).Returns("未知");
        services.Replace(ServiceDescriptor.Singleton(location.Object));

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<RsaKeyManager, JwtConfig>(SchoolSessionAuthentication.Configure);
        var authentication = services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer().AddCookie("OAuth2");
        foreach (var name in new[] { "Ours", "Google" })
            authentication.AddOAuth(name, options =>
            {
                options.ClientId = options.ClientSecret = "synthetic";
                options.SignInScheme = "OAuth2";
                options.CallbackPath = "/Auth/signin-" + name.ToLowerInvariant();
                options.AuthorizationEndpoint = oauth + "/authorize";
                options.TokenEndpoint = oauth + "/token";
                options.UserInformationEndpoint = oauth + "/user";
                options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.Events.OnCreatingTicket = async context =>
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
                    using var response = await context.Backchannel.SendAsync(request);
                    foreach (var (key, value) in (await response.Content.ReadFromJsonAsync<Dictionary<string, string>>())!)
                        context.Identity!.AddClaim(new Claim(key switch
                        {
                            "id" => ClaimTypes.NameIdentifier, "email" => ClaimTypes.Email, "name" => ClaimTypes.Name, _ => key
                        }, value));
                };
            });
        services.AddAuthorization();
        services.AddControllers().AddApplicationPart(typeof(SchoolsController).Assembly);
        configure?.Invoke(services);

        var app = builder.Build();
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseRouting();
        app.UseSchoolResolution();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }

    public static string Address(WebApplication app) =>
        app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();

    public Task<Reply> SendAsync(HttpMethod method, string path, string? token = null, object? body = null, string? idempotencyKey = null) =>
        SendAsync(Http, method, path, token, body, idempotencyKey);

    public static async Task<Reply> SendAsync(HttpClient http, HttpMethod method, string path, string? token = null, object? body = null, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (idempotencyKey != null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return new Reply((int)response.StatusCode, text.StartsWith('{') ? JsonNode.Parse(text) : null, text);
    }

    public Task<Reply> PostAsync(string path, object? body = null, string? token = null, string? key = null) => SendAsync(HttpMethod.Post, path, token, body, key);
    public Task<Reply> PutAsync(string path, object? body, string? token) => SendAsync(HttpMethod.Put, path, token, body);
    public Task<Reply> GetAsync(string path, string? token = null) => SendAsync(HttpMethod.Get, path, token);

    public static string Email(string account) => account + "@synthetic.invalid";

    public Task<Reply> LoginAsync(string slug, string account, string device = "Web") =>
        PostAsync($"/v2/s/{slug}/Auth/login", new { account = Email(account), password = Password, deviceType = device });

    public async Task<Tokens> SchoolSessionAsync(string slug, string account, string device = "Web")
    {
        var reply = await LoginAsync(slug, account, device);
        Assert.That((reply.Status, reply.Str("status")), Is.EqualTo((200, "Authenticated")), reply.Text);
        return reply.Tokens;
    }

    public async Task<string> PlatformAsync(string account = "acct-platform-only-admin")
    {
        var reply = await PostAsync("/v2/platform/auth/login", new { account = Email(account), password = Password });
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
        return reply.Pair.Access;
    }

    public async Task<string> AccountSessionAsync(string account)
    {
        var reply = await PostAsync("/v2/account/login", new { account = Email(account), password = Password });
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
        return reply.Pair.Access;
    }

    /// <summary>注册到取得入校凭证为止。</summary>
    public async Task<string> RegisterTicketAsync(string slug, string contact)
    {
        var started = await PostAsync($"/v2/s/{slug}/Auth/register", new { account = contact, password = Password, name = "new", captchaToken = "synthetic-captcha" });
        Assert.That(started.Status, Is.EqualTo(200), started.Text);
        var verified = await PostAsync($"/v2/s/{slug}/Auth/register/verify",
            new { flowId = started.Str("flowId"), account = contact, code = Delivery.LastCode(contact) });
        Assert.That((verified.Status, verified.Str("status")), Is.EqualTo((200, "EnrollmentRequired")), verified.Text);
        Assert.That(verified.HasSession, Is.False);
        return verified.Str("ticket")!;
    }

    public Task<Reply> ConfirmAsync(string slug, string ticket, string? inviteCode = null) =>
        PostAsync($"/v2/s/{slug}/memberships/confirm", new { ticket, inviteCode });

    /// <summary>由本校管理员签发普通邀请。</summary>
    public async Task<string> InviteAsync(string slug, string adminAccount, int maxUses = 1, string? recipient = null)
    {
        var token = (await SchoolSessionAsync(slug, adminAccount)).Access;
        var reply = await PostAsync($"/v2/s/{slug}/invitations", new { maxUses, recipient, validDays = 7 }, token);
        Assert.That(reply.Status, Is.EqualTo(200), reply.Text);
        return reply.Str("code")!;
    }

    /// <summary>走完整的第三方授权：真实 OAuthHandler、关联 Cookie 与合成提供方，返回最终回跳地址。</summary>
    public async Task<(Uri Location, string LastCallback, string Cookies)> OAuthAsync(string start, string? token = null, Func<string, string>? tamperCallback = null)
    {
        var jar = new Dictionary<string, string>();
        var (url, last) = (start, "");
        for (var hop = 0; hop < 8; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            var own = !Uri.TryCreate(url, UriKind.Absolute, out var absolute) || absolute.Scheme == "file" || absolute.Authority == Http.BaseAddress!.Authority;
            if (own && jar.Count > 0) request.Headers.Add("Cookie", string.Join("; ", jar.Select(c => $"{c.Key}={c.Value}")));
            if (token != null && hop == 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await Http.SendAsync(request);
            if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
                foreach (var cookie in cookies)
                {
                    var pair = cookie.Split(';')[0].Split('=', 2);
                    if (pair[1].Length == 0) jar.Remove(pair[0]);
                    else jar[pair[0]] = pair[1];
                }

            if ((int)response.StatusCode is < 300 or >= 400)
                return (new Uri("status:" + (int)response.StatusCode + ":" + Uri.EscapeDataString(await response.Content.ReadAsStringAsync())), last, "");
            url = response.Headers.Location!.OriginalString;
            if (url.StartsWith("marketours://")) return (new Uri(url), last, string.Join("; ", jar.Select(c => $"{c.Key}={c.Value}")));
            if (url.Contains("callback", StringComparison.OrdinalIgnoreCase))
            {
                if (tamperCallback != null) url = tamperCallback(url);
                last = url + "\n" + string.Join("; ", jar.Select(c => $"{c.Key}={c.Value}"));
            }
        }

        throw new AssertionException("OAuth flow did not finish");
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _app.DisposeAsync();
        await _provider.DisposeAsync();
        await _redis.DisposeAsync();
        await Redis.DisposeAsync();
        await Database.DisposeAsync();
        Directory.Delete(_keys, recursive: true);
    }
}

/// <summary>本机合成身份提供方。用例设置下一次授权返回的用户。</summary>
public sealed class FakeProvider
{
    public Dictionary<string, string> User { get; set; } = new() { ["id"] = "none" };

    public async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        builder.Services.AddRoutingCore();
        var app = builder.Build();
        app.UseRouting();
        app.MapGet("/authorize", (HttpContext http) => Results.Redirect(
            $"{http.Request.Query["redirect_uri"]}?code=synthetic&state={Uri.EscapeDataString(http.Request.Query["state"]!)}"));
        app.MapPost("/token", () => Results.Text("""{"access_token":"synthetic","token_type":"Bearer"}""", "application/json"));
        app.MapGet("/user", () => Results.Text(JsonSerializer.Serialize(User), "application/json"));
        await app.StartAsync();
        return app;
    }
}
