using MarketOurs.DataAPI.Exceptions;
using MarketOurs.WebAPI.Controllers;
using System.Security.Claims;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.WebAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace MarketOurs.WebAPI.Schools;

public static class SchoolPolicies
{
    /// <summary>平台写操作：独立平台会话且当前仍为平台管理员。</summary>
    public const string PlatformAdmin = "Platform.Admin";

    /// <summary>平台只读操作：平台管理员或审计员。</summary>
    public const string PlatformRead = "Platform.Read";

    /// <summary>本人账号事务：账号会话或学校会话，不接受平台会话。</summary>
    public const string Account = "Account";
    public const string PlatformRoleClaim = "platform_role";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(PlatformAdmin, p => p.RequireClaim(SessionClaims.Kind, nameof(SessionKind.Platform))
            .RequireClaim(PlatformRoleClaim, nameof(PlatformRole.PlatformAdmin)));
        options.AddPolicy(PlatformRead, p => p.RequireClaim(SessionClaims.Kind, nameof(SessionKind.Platform))
            .RequireClaim(PlatformRoleClaim, nameof(PlatformRole.PlatformAdmin), nameof(PlatformRole.PlatformAuditor)));
        options.AddPolicy(Account, p => p.RequireClaim(SessionClaims.Kind, nameof(SessionKind.Account), nameof(SessionKind.School)));
    }

    public static bool IsPlatform(string? policy) => policy is PlatformAdmin or PlatformRead;
}

/// <summary>
/// 令牌验签之后的会话核对。令牌中的身份、学校与角色都不直接采信：
/// 会话、账号、学校、成员与代次全部重新确认，再按目标学校重建身份。
/// </summary>
public static class SchoolSessionAuthentication
{
    public static void Configure(JwtBearerOptions options, RsaKeyManager rsaKeyManager, JwtConfig config)
    {
        // 保留 sub、sid 等原始声明名，由会话核对统一重建身份。
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters()
        {
            ValidateIssuerSigningKey = true,
            // 按 kid 动态解析，密钥在运行中轮换后无需重启
            IssuerSigningKeyResolver = (_, _, kid, _) => rsaKeyManager.ResolveValidationKeys(kid),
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
            // 验签通过不代表会话有效：逐次核对会话、账号、学校、成员与代次。
            OnTokenValidated = ValidateAsync,
            OnChallenge = async context =>
            {
                context.HandleResponse();
                if (context.Response.HasStarted) return;
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = context.Options.Challenge;
                await context.Response.WriteAsJsonAsync(ApiResponse.Fail(401, ErrorCode.Unauthorized,
                    "请重新登录", requestId: context.HttpContext.TraceIdentifier));
            },
            OnForbidden = async context =>
            {
                if (context.Response.HasStarted) return;
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(ApiResponse.Fail(403, ErrorCode.InsufficientPermission,
                    "没有访问权限", requestId: context.HttpContext.TraceIdentifier));
            }
        };
    }

    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        var session = context.Principal == null
            ? null
            : await services.GetRequiredService<ISessionService>().ValidateAsync(context.Principal, http.RequestAborted);
        if (session == null)
        {
            context.Fail("会话无效");
            return;
        }

        var accessor = services.GetRequiredService<ISchoolContextAccessor>();
        var descriptor = session.Descriptor;
        var identity = new ClaimsIdentity(context.Scheme.Name, ClaimTypes.NameIdentifier, ClaimTypes.Role);
        identity.AddClaim(new Claim("sub", descriptor.AccountId));
        identity.AddClaim(new Claim(SessionClaims.AccountVersion, descriptor.AccountVersion.ToString()));
        identity.AddClaim(new Claim(SessionClaims.SessionId, descriptor.SessionId));
        identity.AddClaim(new Claim(SessionClaims.Kind, descriptor.Kind.ToString()));
        identity.AddClaim(new Claim(SessionClaims.Device, descriptor.Device));
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, descriptor.AccountId));
        if (descriptor.Kind == SessionKind.School)
        {
            identity.AddClaim(new Claim(SessionClaims.SchoolId, descriptor.SchoolId!));
            identity.AddClaim(new Claim(SessionClaims.MemberId, descriptor.MemberId!));
            // 只有目标学校与会话一致时，写入才携带该成员身份。
            if (accessor.Current?.SchoolId == descriptor.SchoolId) accessor.SetActor(session.Actor!);
        }

        if (session.State.PlatformRole is { } role && descriptor.Kind == SessionKind.Platform)
            identity.AddClaim(new Claim(SchoolPolicies.PlatformRoleClaim, role.ToString()));
        context.Principal = new ClaimsPrincipal(identity);
    }
}
