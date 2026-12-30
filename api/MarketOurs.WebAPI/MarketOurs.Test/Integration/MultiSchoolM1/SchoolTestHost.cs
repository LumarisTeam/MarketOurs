using System.Collections.Concurrent;
using System.Data.Common;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Extensions;
using MarketOurs.WebAPI.Middlewares;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration.MultiSchoolM1;

/// <summary>合成身份：账号、声明的学校与成员、声明的角色。声明可以故意伪造。</summary>
public sealed record TestIdentity(string AccountId, string? SchoolId = null, string? MemberId = null, string? Role = null)
{
    public static TestIdentity A(string id) => new(id, XauatSchool.Id, id);
    public static TestIdentity B(string suffix) => new("acct-pilot-b-" + suffix, "school-pilot-b", "mbr-pilot-b-" + suffix);
}

/// <summary>记录实际执行的 SQL，用于核对学校条件。</summary>
public sealed class SqlRecorder : DbCommandInterceptor
{
    public ConcurrentQueue<string> Commands { get; } = new();
    public ConcurrentQueue<(string Text, (string Name, object? Value)[] Parameters)> Raw { get; } = new();

    private void Record(DbCommand command)
    {
        var parameters = command.Parameters.Cast<DbParameter>().Select(p => (p.ParameterName, p.Value)).ToArray();
        Raw.Enqueue((command.CommandText, parameters));
        Commands.Enqueue(command.CommandText + "\n-- " + string.Join(", ", parameters.Select(p => $"{p.ParameterName}={p.Value}")));
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(command);
        return ValueTask.FromResult(result);
    }
}

/// <summary>
/// 进程内真实 Kestrel：使用生产的隔离注册、异常中间件、学校解析、控制器与服务；
/// 只把认证方案替换为仅存在于测试程序集的合成方案，外部依赖为模拟对象。不执行 Program，也不读取 .env。
/// </summary>
public sealed class SchoolTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly IConnectionMultiplexer _redis;
    public HttpClient Http { get; }
    public SqlRecorder Sql { get; }
    public IServiceProvider Services => _app.Services;

    private SchoolTestHost(WebApplication app, IConnectionMultiplexer redis, SqlRecorder sql)
    {
        (_app, _redis, Sql) = (app, redis, sql);
        var address = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        Http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(address) };
    }

    public static async Task<SchoolTestHost> StartAsync(SchoolDatabase database, int poolSize = 8)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing", ContentRootPath = Directory.GetCurrentDirectory()
        });
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        var services = builder.Services;
        services.AddRoutingCore();
        services.AddLogging();
        var sql = new SqlRecorder();
        services.AddSchoolIsolation((_, options) =>
        {
            database.Configure(options);
            options.AddInterceptors(sql);
        }, poolSize);

        var redis = await ConnectionMultiplexer.ConnectAsync(TestAssemblySetup.RedisConnectionString!);
        services.RegisterRepositoriesAndServices();
        services.RemoveAll<IHostedService>(); // 后台消费者由用例显式启动
        services.AddSingleton<IConnectionMultiplexer>(redis);
        services.AddStackExchangeRedisCache(o => o.Configuration = TestAssemblySetup.RedisConnectionString);
        services.AddMemoryCache(o => o.SizeLimit = 1000);
        services.AddSingleton(new HotListConfig());
        services.AddSingleton(new Mock<IStorageService>(MockBehavior.Strict).Object);
        var location = new Mock<IIpLocationService>();
        string? ip = null;
        location.Setup(l => l.GetClientIpAndLocation(It.IsAny<HttpContext>(), out ip)).Returns("未知");
        services.Replace(ServiceDescriptor.Singleton(location.Object));

        services.AddAuthentication(SyntheticAuthentication.Scheme)
            .AddScheme<AuthenticationSchemeOptions, SyntheticAuthentication>(SyntheticAuthentication.Scheme, null);
        services.AddAuthorization();
        services.AddControllers().AddApplicationPart(typeof(SchoolsController).Assembly);

        var app = builder.Build();
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseRouting();
        app.UseSchoolResolution();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return new SchoolTestHost(app, redis, sql);
    }

    public async Task<(int Status, JsonNode? Json, string Text)> SendAsync(HttpMethod method, string path,
        TestIdentity? identity = null, object? body = null, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(method, path);
        if (identity != null)
            request.Headers.Authorization = new AuthenticationHeaderValue(SyntheticAuthentication.Scheme,
                string.Join('|', identity.AccountId, identity.SchoolId, identity.MemberId, identity.Role));
        foreach (var (name, value) in headers) request.Headers.Add(name, value);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        JsonNode? json = null;
        if (text.StartsWith('{')) json = JsonNode.Parse(text);
        return ((int)response.StatusCode, json, text);
    }

    public ReviewMessageQueue ReviewQueue => Services.GetRequiredService<ReviewMessageQueue>();

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _app.DisposeAsync();
        await _redis.DisposeAsync();
    }

    /// <summary>仅存在于测试程序集的认证方案；按请求头原样产生声明，权限仍由生产代码核对数据库。</summary>
    private sealed class SyntheticAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public new const string Scheme = "SyntheticTest";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header) || header.Scheme != Scheme)
                return Task.FromResult(AuthenticateResult.NoResult());
            var parts = header.Parameter!.Split('|');
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, parts[0]) };
            if (parts[1].Length > 0) claims.Add(new Claim(SchoolClaims.SchoolId, parts[1]));
            if (parts[2].Length > 0) claims.Add(new Claim(SchoolClaims.MemberId, parts[2]));
            if (parts[3].Length > 0) claims.Add(new Claim(ClaimTypes.Role, parts[3]));
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme)));
        }
    }
}
