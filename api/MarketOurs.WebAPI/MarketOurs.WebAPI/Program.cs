using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO.Compression;
using System.Security.Cryptography;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using MarketOurs.WebAPI.Controllers;
using MarketOurs.WebAPI.Extensions;
using MarketOurs.WebAPI.Filters;
using MarketOurs.WebAPI.IdentityModels;
using MarketOurs.WebAPI.Middlewares;
using MarketOurs.WebAPI.Services;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;
using NpgsqlDataProtection;
using ParadeDB.EntityFrameworkCore.Extensions;
using Prometheus;
using Scalar.AspNetCore;
using Serilog;
using StackExchange.Redis;
using FluentValidation;
using FluentValidation.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

DotNetEnv.Env.Load();

#region 控制器基本设置

// 配置请求大小限制
builder.Services.Configure<FormOptions>(options =>
{
    // 设置请求体大小上限为10MB
    options.MultipartBodyLengthLimit = 100 * 1024 * 1024;
    options.ValueLengthLimit = 100 * 1024 * 1024;
    options.BufferBodyLengthLimit = 100 * 1024 * 1024;
});

// 配置Kestrel服务器的请求大小限制
builder.Services.Configure<KestrelServerOptions>(options =>
{
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10MB
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.RequireHeaderSymmetry = false;
});

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(kvp => kvp.Value?.Errors.Count > 0)
                .SelectMany(kvp => kvp.Value!.Errors.Select(e =>
                    string.IsNullOrWhiteSpace(e.ErrorMessage) ? "请求参数验证失败" : e.ErrorMessage))
                .Distinct()
                .ToList();

            var message = errors.FirstOrDefault() ?? "请求参数验证失败";
            var detail = errors.Count > 1 ? string.Join("；", errors) : message;
            var response = ApiResponse<object>.FailWithExplicitMessage(
                StatusCodes.Status400BadRequest,
                ErrorCode.ParameterValidationFailed,
                message,
                detail,
                context.HttpContext.TraceIdentifier);

            return new BadRequestObjectResult(response);
        };
    });
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddFluentValidationClientsideAdapters();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

builder.Services.AddOpenApi(opt => { opt.AddDocumentTransformer<BearerSecuritySchemeTransformer>(); });

#endregion

#region 配置管理

builder.Services.ConfigServices();
builder.Services.AddSingleton<SlowQueryLoggingInterceptor>();

#endregion

#region 身份验证

builder.Services.AddAuthorization();

// 配置JWT认证 - 注意：在测试环境中，我们将使用服务注入的方式获取RsaKeyManager，
// 而不是直接创建实例，这样可以允许测试代码替换该服务
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<RsaKeyManager, JwtConfig>((options, rsaKeyManager, config) =>
    {
        // 尝试确保密钥有效，但如果失败（例如在测试环境中），我们将使用临时密钥
        RSAParameters rsaParams;
        try
        {
            rsaKeyManager.EnsureKeysValid();
            var publicKey = rsaKeyManager.GetCurrentPublicKey();
            rsaParams = publicKey.ExportParameters(false);
        }
        catch (Exception)
        {
            // 在测试环境或无法访问文件系统的环境中，生成临时密钥
            using var rsa = RSA.Create(2048);
            rsaParams = rsa.ExportParameters(false);
        }

        // 从RSA密钥中导出公钥的SHA256哈希值作为KeyId，与生成令牌时使用的KeyId保持一致
        var publicKeyBytes = RSA.Create(rsaParams).ExportRSAPublicKey();
        var keyId = Convert.ToBase64String(SHA256.HashData(publicKeyBytes))[..16];
        var rsaSecurityKey = new RsaSecurityKey(rsaParams) { KeyId = keyId };

        options.TokenValidationParameters = new TokenValidationParameters()
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = rsaSecurityKey,
            ValidateIssuer = true,
            ValidIssuer = config.Issuer,
            ValidateAudience = true,
            ValidAudience = config.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            RequireExpirationTime = true,
            RequireSignedTokens = true
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // 仅在 OAuth 绑定跳转入口允许通过查询参数传递 access_token，避免全站 URL 暴露 JWT
                if (context.Request.Path.StartsWithSegments("/Auth/external-login", StringComparison.OrdinalIgnoreCase))
                {
                    var token = context.Request.Query["access_token"].FirstOrDefault();
                    if (!string.IsNullOrEmpty(token))
                    {
                        context.Token = token;
                    }
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = context =>
            {
                // 可以在这里添加额外的验证逻辑
                context.Success();
                return Task.CompletedTask;
            },
            OnAuthenticationFailed = context =>
            {
                // 记录认证失败日志
                context.NoResult();
                context.Fail("认证失败");
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
        };
    });

static bool IsOAuthConfigured(string? clientId, string? clientSecret) =>
    !string.IsNullOrWhiteSpace(clientId) &&
    !string.IsNullOrWhiteSpace(clientSecret) &&
    !string.Equals(clientId.Trim(), "default", StringComparison.OrdinalIgnoreCase) &&
    !string.Equals(clientSecret.Trim(), "default", StringComparison.OrdinalIgnoreCase);

static bool IsAllowedOAuthReturnUrl(string? url)
{
    if (string.IsNullOrWhiteSpace(url)) return false;
    if (url.StartsWith('/') && !url.StartsWith("//")) return true;
    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
    if (string.Equals(uri.Scheme, "marketours", StringComparison.OrdinalIgnoreCase)) return true;
    if (uri.Scheme is not ("http" or "https")) return false;
    return uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
           uri.Host.EndsWith(".zeabur.app", StringComparison.OrdinalIgnoreCase) ||
           uri.Host.EndsWith(".xauat.site", StringComparison.OrdinalIgnoreCase) ||
           uri.Host.EndsWith(".luckyfishes.site", StringComparison.OrdinalIgnoreCase);
}

static string? ResolveOAuthReturnUrl(HttpContext httpContext, Microsoft.AspNetCore.Authentication.AuthenticationProperties? properties)
{
    if (properties?.Items != null &&
        properties.Items.TryGetValue("mo_return_url", out var explicitReturn) &&
        IsAllowedOAuthReturnUrl(explicitReturn))
    {
        return explicitReturn;
    }

    if (!string.IsNullOrWhiteSpace(properties?.RedirectUri) &&
        Uri.TryCreate(new Uri("https://placeholder.local"), properties.RedirectUri, out var callbackUri))
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(callbackUri.Query);
        if (query.TryGetValue("returnUrl", out var fromCallback) && IsAllowedOAuthReturnUrl(fromCallback))
        {
            return fromCallback.ToString();
        }
    }

    if (httpContext.Request.Cookies.TryGetValue("mo_oauth_return", out var fromCookie) &&
        IsAllowedOAuthReturnUrl(fromCookie))
    {
        return fromCookie;
    }

    return null;
}

static void ConfigureExternalOAuthOptions(OAuthOptions options, string providerName, bool isDevelopment)
{
    // OAuth2 授权码回调为顶层 GET 重定向，使用 SameSite=Lax 可避免 Safari ITP / 严格隐私模式丢弃 Correlation Cookie
    options.CorrelationCookie.HttpOnly = true;
    options.CorrelationCookie.SameSite = SameSiteMode.Lax;
    options.CorrelationCookie.SecurePolicy = isDevelopment
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;

    options.Events.OnAccessDenied = async context =>
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("ExternalOAuth");
        logger.LogWarning("用户取消了 {Provider} 第三方授权, RequestId={RequestId}",
            providerName, context.HttpContext.TraceIdentifier);

        var returnUrl = ResolveOAuthReturnUrl(context.HttpContext, context.Properties);
        context.HttpContext.Response.Cookies.Delete("mo_oauth_return");
        if (returnUrl != null)
        {
            var sep = returnUrl.Contains('?') ? "&" : "?";
            context.Response.Redirect(
                $"{returnUrl}{sep}error={Uri.EscapeDataString("已取消第三方授权")}&errorCode={ErrorCode.OAuthCodeInvalid}&provider={Uri.EscapeDataString(providerName)}");
            context.HandleResponse();
            return;
        }

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        context.Response.ContentType = "application/json";
        var payload = ApiResponse<object>.FailWithExplicitMessage(
            StatusCodes.Status400BadRequest,
            ErrorCode.OAuthCodeInvalid,
            "已取消第三方授权",
            null,
            context.HttpContext.TraceIdentifier);
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
        context.HandleResponse();
    };

    options.Events.OnRemoteFailure = async context =>
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("ExternalOAuth");
        logger.LogError(context.Failure,
            "第三方登录远程认证失败: Provider={Provider}, RequestId={RequestId}, Path={Path}, Query={Query}, InnerMessage={InnerMessage}",
            providerName,
            context.HttpContext.TraceIdentifier,
            context.Request.Path,
            context.Request.QueryString.ToString(),
            context.Failure?.InnerException?.Message ?? context.Failure?.Message);

        var failureText = $"{context.Failure?.Message} {context.Failure?.InnerException?.Message}";
        var rootEx = context.Failure?.GetBaseException();
        var (errorCode, friendlyMessage) = rootEx switch
        {
            TimeoutException or TaskCanceledException => (ErrorCode.ExternalServiceTimeout, "连接第三方登录服务超时，请稍后重试"),
            HttpRequestException => (ErrorCode.NetworkError, "连接第三方登录服务失败，请稍后重试"),
            _ when failureText.Contains("Correlation failed", StringComparison.OrdinalIgnoreCase) =>
                (ErrorCode.OAuthCodeInvalid, "登录状态校验失败，请重新发起第三方登录"),
            _ when failureText.Contains("state", StringComparison.OrdinalIgnoreCase) =>
                (ErrorCode.OAuthCodeInvalid, "授权状态已过期，请重新发起第三方登录"),
            _ when failureText.Contains("access_denied", StringComparison.OrdinalIgnoreCase) =>
                (ErrorCode.OAuthCodeInvalid, "已取消第三方授权"),
            _ => (ErrorCode.OAuthCodeInvalid, "第三方登录授权失败，请稍后重试")
        };

        var returnUrl = ResolveOAuthReturnUrl(context.HttpContext, context.Properties);
        context.HttpContext.Response.Cookies.Delete("mo_oauth_return");
        if (returnUrl != null)
        {
            var sep = returnUrl.Contains('?') ? "&" : "?";
            context.Response.Redirect(
                $"{returnUrl}{sep}error={Uri.EscapeDataString(friendlyMessage)}&errorCode={errorCode}&provider={Uri.EscapeDataString(providerName)}");
            context.HandleResponse();
            return;
        }

        var statusCode = ErrorCode.ToHttpStatusCode(errorCode);
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        var payload = ApiResponse<object>.FailWithExplicitMessage(
            statusCode,
            errorCode,
            friendlyMessage,
            null,
            context.HttpContext.TraceIdentifier);
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
        context.HandleResponse();
    };
}

var authBuilder = builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer()
    .AddCookie("OAuth2", options =>
    {
        options.LoginPath = "/Auth/login";
        options.LogoutPath = "/Auth/logout";
        options.AccessDeniedPath = "/Auth/access-denied";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly = true;
        // /Auth/signin-* -> /Auth/external-login-callback 为同站跳转，SameSite=Lax 更兼容 Safari / iOS
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
    });

var githubClientId = Environment.GetEnvironmentVariable("GITHUB_CLIENTID", EnvironmentVariableTarget.Process);
var githubClientSecret = Environment.GetEnvironmentVariable("GITHUB_CLIENTSECRET", EnvironmentVariableTarget.Process);
if (IsOAuthConfigured(githubClientId, githubClientSecret))
{
    authBuilder.AddGitHub(options =>
    {
        options.ClientId = githubClientId!;
        options.ClientSecret = githubClientSecret!;
        options.CallbackPath = "/Auth/signin-github";
        options.SignInScheme = "OAuth2";
        options.SaveTokens = true;
        options.Scope.Add("user:email");
        ConfigureExternalOAuthOptions(options, "GitHub", builder.Environment.IsDevelopment());
        options.Events.OnCreatingTicket = async context =>
        {
            var identity = context.Identity;
            if (identity == null) return;

            // 删除 GitHub /user endpoint 返回的空邮箱声明
            var existingEmailClaims = identity.FindAll(ClaimTypes.Email).ToList();
            foreach (var c in existingEmailClaims.Where(c => string.IsNullOrEmpty(c.Value)))
            {
                identity.RemoveClaim(c);
            }

            // 如果已有有效邮箱则跳过
            if (!string.IsNullOrEmpty(identity.FindFirst(ClaimTypes.Email)?.Value))
                return;

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/user/emails");
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", context.AccessToken);
                request.Headers.UserAgent.TryParseAdd("MarketOurs");
                var response = await context.Backchannel.SendAsync(request);
                var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("GitHubOAuth");
                if (response.IsSuccessStatusCode)
                {
                    var emails = await response.Content.ReadFromJsonAsync<List<GitHubEmailItem>>();
                    var primary = emails?.FirstOrDefault(e => e.Primary && e.Verified)
                                  ?? emails?.FirstOrDefault(e => e.Verified);
                    if (primary != null && !string.IsNullOrEmpty(primary.Email))
                    {
                        identity.AddClaim(new Claim(ClaimTypes.Email, primary.Email));
                    }
                    else
                    {
                        logger.LogWarning("GitHub /user/emails 返回列表为空或无可用的已验证邮箱，数量={Count}", emails?.Count ?? 0);
                    }
                }
                else
                {
                    var body = await response.Content.ReadAsStringAsync();
                    logger.LogWarning("GitHub /user/emails 请求失败: {Status}, Body={Body}", response.StatusCode, body);
                }
            }
            catch (Exception ex)
            {
                var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("GitHubOAuth");
                logger.LogError(ex, "GitHub /user/emails 调用异常");
            }
        };
    });
}

var googleClientId = Environment.GetEnvironmentVariable("GOOGLE_CLIENTID", EnvironmentVariableTarget.Process);
var googleClientSecret = Environment.GetEnvironmentVariable("GOOGLE_CLIENTSECRET", EnvironmentVariableTarget.Process);
if (IsOAuthConfigured(googleClientId, googleClientSecret))
{
    authBuilder.AddGoogle(options =>
    {
        options.ClientId = googleClientId!;
        options.ClientSecret = googleClientSecret!;
        options.CallbackPath = "/Auth/signin-google";
        options.SignInScheme = "OAuth2";
        ConfigureExternalOAuthOptions(options, "Google", builder.Environment.IsDevelopment());
    });
}

var weixinClientId = Environment.GetEnvironmentVariable("WEIXIN_CLIENTID", EnvironmentVariableTarget.Process);
var weixinClientSecret = Environment.GetEnvironmentVariable("WEIXIN_CLIENTSECRET", EnvironmentVariableTarget.Process);
if (IsOAuthConfigured(weixinClientId, weixinClientSecret))
{
    authBuilder.AddWeixin(options =>
    {
        options.ClientId = weixinClientId!;
        options.ClientSecret = weixinClientSecret!;
        options.CallbackPath = "/Auth/signin-weixin";
        options.SignInScheme = "OAuth2";
        ConfigureExternalOAuthOptions(options, "Weixin", builder.Environment.IsDevelopment());
    });
}

var oursClientId = Environment.GetEnvironmentVariable("OURS_CLIENTID", EnvironmentVariableTarget.Process);
var oursClientSecret = Environment.GetEnvironmentVariable("OURS_CLIENTSECRET", EnvironmentVariableTarget.Process);
if (IsOAuthConfigured(oursClientId, oursClientSecret))
{
    authBuilder.AddOAuth("Ours", options =>
    {
        options.ClientId = oursClientId!;
        options.ClientSecret = oursClientSecret!;
        options.CallbackPath = "/Auth/signin-ours";
        options.AuthorizationEndpoint = "https://ids.xauat.edu.cn/authserver/oauth2.0/authorize";
        options.TokenEndpoint = "https://ids.xauat.edu.cn/authserver/oauth2.0/accessToken";
        options.UserInformationEndpoint = "https://ids.xauat.edu.cn/authserver/oauth2.0/profile";
        options.SignInScheme = "OAuth2";
        options.SaveTokens = true;
        options.Events = new OAuthEvents
        {
            OnCreatingTicket = async context =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
                request.Headers.Accept.Add(
                    new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", context.AccessToken);

                var response = await context.Backchannel.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                    context.HttpContext.RequestAborted);
                response.EnsureSuccessStatusCode();

                var user = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                // OURS 返回的通常是学工号 id 和姓名 name
                var root = user.RootElement;
                var id = root.GetProperty("id").GetString();
                var name = root.GetProperty("name").GetString();

                if (!string.IsNullOrEmpty(id))
                {
                    context.Identity?.AddClaim(new Claim(ClaimTypes.NameIdentifier, id));
                }

                if (!string.IsNullOrEmpty(name))
                {
                    context.Identity?.AddClaim(new Claim(ClaimTypes.Name, name));
                }
            }
        };
        ConfigureExternalOAuthOptions(options, "Ours", builder.Environment.IsDevelopment());
    });
}

#endregion

#region 会话支持

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    // 开发环境使用 Lax (支持 HTTP)，生产环境使用 None + Secure (支持跨站 HTTPS)
    if (builder.Environment.IsDevelopment())
    {
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    }
    else
    {
        options.Cookie.SameSite = SameSiteMode.None;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    }
});

// 使用Redis分布式缓存
builder.Services.AddStackExchangeRedisCache(options =>
{
    var redis = Environment.GetEnvironmentVariable("REDIS", EnvironmentVariableTarget.Process);
    if (!string.IsNullOrEmpty(redis))
    {
        options.Configuration = redis;
        options.InstanceName = null; // 设置实例名称为空，避免key前缀导致与IConnectionMultiplexer不一致
    }
});

// 添加内存缓存（用于本地缓存层）
builder.Services.AddMemoryCache(options =>
{
    // 配置内存缓存的最大数量（当添加了Size的元素超出此时，会自动淘汰最久未使用 LRU 或过期的条目）
    options.SizeLimit = 1000;
});

#endregion

#region 跨域设置

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.SetIsOriginAllowed(origin =>
            {
                if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
                if (uri.Scheme == Uri.UriSchemeHttp &&
                    uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (uri.Scheme != Uri.UriSchemeHttps) return false;
                return uri.Host.EndsWith(".zeabur.app", StringComparison.OrdinalIgnoreCase) ||
                       uri.Host.EndsWith(".xauat.site", StringComparison.OrdinalIgnoreCase) ||
                       uri.Host.EndsWith(".luckyfishes.site", StringComparison.OrdinalIgnoreCase);
            })
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials() // 如果需要发送凭据（如cookies、认证头等）
            .WithExposedHeaders("X-Refresh-Token"); // 允许前端访问X-Refresh-Token响应头
    });
});

#endregion

#region 数据库设置

var sql = Environment.GetEnvironmentVariable("SQL", EnvironmentVariableTarget.Process);

if (string.IsNullOrEmpty(sql))
{
    sql = builder.Configuration["SQL"];
}

if (string.IsNullOrEmpty(sql))
{
    builder.Services.AddPooledDbContextFactory<MarketContext>((services, opt) =>
    {
        opt.UseSqlite("Data Source=Data.db",
            o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
        opt.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        opt.AddInterceptors(services.GetRequiredService<SlowQueryLoggingInterceptor>());
    }, poolSize: 64);

    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo("./keys"));
}
else
{
    builder.Services.AddPooledDbContextFactory<MarketContext>((services, opt) =>
    {
        opt.UseNpgsql(sql,
            o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery).UseParadeDb());
        opt.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        opt.AddInterceptors(services.GetRequiredService<SlowQueryLoggingInterceptor>());
    }, poolSize: 64);

    builder.Services.AddDataProtection()
        .PersistKeysToPostgres(sql, true);
}

var redis = Environment.GetEnvironmentVariable("REDIS", EnvironmentVariableTarget.Process);

if (!string.IsNullOrEmpty(redis))
{
    builder.Services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(redis));
}

#endregion

#region 日志设置

if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddConsole();
}
else
{
    // 定义日志数据库路径
    var logPath = Path.Combine(Environment.CurrentDirectory, "logs", "log.db");

    // 确保日志目录存在
    var logDir = Path.GetDirectoryName(logPath);
    if (!string.IsNullOrEmpty(logDir) && !Directory.Exists(logDir))
    {
        Directory.CreateDirectory(logDir);
    }

    // 统一日志配置，适用于所有环境
    var logger = new LoggerConfiguration()
        .MinimumLevel.Information()
        .Enrich.FromLogContext()
        .Enrich.With<SensitiveDataFilter>()
        .WriteTo.Console(
            outputTemplate: "{Timestamp:HH:mm:ss} [{Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
        .WriteTo.SQLite(
            sqliteDbPath: logPath,
            tableName: "Logs")
        .WriteTo.File(
            Path.Combine(logDir ?? Environment.CurrentDirectory, "log-.txt"),
            rollingInterval: RollingInterval.Day,
            outputTemplate:
            "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj} {Properties:j}{NewLine}{Exception}")
        .CreateLogger();

    builder.Logging
        .ClearProviders()
        .AddConsole()
        .AddDebug()
        .SetMinimumLevel(LogLevel.Information)
        .AddSerilog(logger);
}

#endregion

#region 仓库和服务的依赖注入

builder.Services.AddHttpClient();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<GlobalAuthorizationFilter>();

// 使用扩展方法注册服务
builder.Services.RegisterRepositoriesAndServices();
var luckyVerify = LuckyVerifyOptions.FromEnvironment(builder.Environment.IsDevelopment());
builder.Services.AddSingleton(luckyVerify);
builder.Services.AddHttpClient<LuckyVerifyClient>(client =>
    {
        client.BaseAddress = luckyVerify.BaseAddress;
        client.Timeout = TimeSpan.FromSeconds(15);
        client.MaxResponseContentBufferSize = 2 * 1024 * 1024;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    .RedactLoggedHeaders(["X-App-Secret"]);
builder.Services.RegisterSecurityServices();

#endregion

#region 压缩

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});

builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest; // 或 CompressionLevel.Optimal
});

builder.Services.Configure<GzipCompressionProviderOptions>(options => { options.Level = CompressionLevel.Fastest; });

#endregion

builder.Services.AddHealthChecks();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}


#region 中间件

// 必须在最前处理反向代理头（X-Forwarded-Proto/For），确保后续所有中间件与 OAuth Cookie/redirect_uri 均识别为 HTTPS
app.UseForwardedHeaders();

// 注册全局异常处理中间件
app.UseMiddleware<GlobalExceptionMiddleware>();

// 注册数据脱敏中间件
app.UseMiddleware<DataMaskingMiddleware>();

// 限流中间件（开发环境跳过）
if (!app.Environment.IsDevelopment()) app.UseMiddleware<RateLimitMiddleware>();

#endregion

// 配置安全响应头
app.Use(async (context, next) =>
{
    // 添加内容安全策略，防止XSS攻击
    context.Response.Headers.Append("Content-Security-Policy",
        "default-src 'self'; script-src 'self' 'unsafe-inline' 'unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; object-src 'none'; frame-ancestors 'none';");

    // 添加X-XSS-Protection头
    context.Response.Headers.Append("X-XSS-Protection", "1; mode=block");

    // 添加X-Content-Type-Options头，防止MIME嗅探
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");

    // 添加X-Frame-Options头，防止点击劫持
    context.Response.Headers.Append("X-Frame-Options", "DENY");

    // 添加Referrer-Policy头
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");

    // 添加Permissions-Policy头
    context.Response.Headers.Append("Permissions-Policy",
        "camera=(), microphone=(), geolocation=(), payment=(), fullscreen=*");

    // 添加Strict-Transport-Security头（生产环境建议启用）
    if (!app.Environment.IsDevelopment())
    {
        context.Response.Headers.Append("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
    }

    await next();
});


// 优化数据库迁移策略，异步执行迁移
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<MarketContext>();

    try
    {
        var pending = context.Database.GetPendingMigrations();
        var enumerable = pending as string[] ?? pending.ToArray();

        if (enumerable.Length != 0)
        {
            Console.WriteLine("Pending migrations: " + string.Join("; ", enumerable));
            await context.Database.MigrateAsync();
            Console.WriteLine("Migrations applied successfully.");
        }
        else
        {
            Console.WriteLine("No pending migrations.");
        }

        // 初始化数据
        if (!await context.Users.AnyAsync())
        {
            var user = Environment.GetEnvironmentVariable("USER", EnvironmentVariableTarget.Process);
            Console.WriteLine(user);
            var model = new UserModel()
            {
                Name = "root",
                Password = "123456".StringToHash(),
                Role = "Admin",
                Phone = "101010101",
                Email = "adminTest@marketours.com"
            };
            var users = user?.Split(',');
            if (!string.IsNullOrEmpty(user) && users != null)
            {
                if (users.Length > 0)
                    model.Name = users[0];
                if (users.Length > 1)
                    model.Password = users[1].StringToHash();
            }

            model.Id = model.GetHashKey();
            context.Users.Add(model);
        }

        if (!await context.PostTags.AnyAsync())
        {
            var tags = new[] { "数码科技", "生活闲聊", "八卦吐槽", "恋爱交友", "二手闲置", "校园生活" };
            foreach (var tag in tags)
            {
                context.PostTags.Add(new PostTagModel { Id = DataTool.ToMd5Hash(tag), Name = tag });
            }
        }

        await context.SaveChangesAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine("Migration error: " + ex);
        // 不要抛出异常，避免应用启动失败
    }
    finally
    {
        await context.DisposeAsync();
    }
}

// 启用响应压缩（大幅减小 JSON 与验证码等响应体积）
app.UseResponseCompression();

// 启用静态文件支持 (用于访问上传的图片)
app.UseStaticFiles();

// 先配置会话中间件
app.UseSession(); // 会话中间件应该在认证和跨域中间件之前

app.UseCors();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseAuthentication(); // 添加这行以启用身份验证中间件
app.UseAuthorization();
app.UseMiddleware<RequestMetricsMiddleware>();

// 添加 Prometheus HTTP 请求指标收集中间件
app.UseHttpMetrics();

app.MapControllers();
if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
}

// 暴露 Prometheus 指标端点
app.MapMetrics("/api/metrics");
// 暴露健康检查端点
app.MapHealthChecks("/api/health");

app.Run();

[Serializable]
internal record GitHubEmailItem(
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("primary")]
    bool Primary,
    [property: JsonPropertyName("verified")]
    bool Verified);
