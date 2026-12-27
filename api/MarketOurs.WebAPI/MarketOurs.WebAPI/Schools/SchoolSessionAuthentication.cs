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
            // 验签通过不代表会话有效：逐次核对会话、账号、学校、成员与代次。
            OnTokenValidated = ValidateAsync,
            OnAuthenticationFailed = context =>
            {
                // 记录认证失败日志
                context.NoResult();
                context.Fail("认证失败");
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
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
        var legacy = accessor.Current?.Kind == SchoolContextKind.LegacyXauat;
        if (legacy && !AllowedOnLegacyRoute(http, descriptor))
        {
            context.Fail("该会话不能用于旧版入口");
            return;
        }

        var identity = new ClaimsIdentity(context.Scheme.Name, ClaimTypes.NameIdentifier, ClaimTypes.Role);
        identity.AddClaim(new Claim("sub", descriptor.AccountId));
        identity.AddClaim(new Claim(SessionClaims.SessionId, descriptor.SessionId));
        identity.AddClaim(new Claim(SessionClaims.Kind, descriptor.Kind.ToString()));
        identity.AddClaim(new Claim(SessionClaims.Device, descriptor.Device));
        // 旧控制器以 NameIdentifier 表示校内作者；新版接口用它表示平台账号。
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier,
            legacy && descriptor.Kind == SessionKind.School ? descriptor.MemberId! : descriptor.AccountId));
        if (descriptor.Kind == SessionKind.School)
        {
            identity.AddClaim(new Claim(SessionClaims.SchoolId, descriptor.SchoolId!));
            identity.AddClaim(new Claim(SessionClaims.MemberId, descriptor.MemberId!));
            if (legacy)
                identity.AddClaim(new Claim(ClaimTypes.Role, session.State.MemberRole == SchoolMemberRole.SchoolAdmin ? "Admin" : "User"));
            // 只有目标学校与会话一致时，写入才携带该成员身份。
            if (accessor.Current?.SchoolId == descriptor.SchoolId) accessor.SetActor(session.Actor!);
        }

        if (session.State.PlatformRole is { } role && descriptor.Kind == SessionKind.Platform)
            identity.AddClaim(new Claim(SchoolPolicies.PlatformRoleClaim, role.ToString()));
        context.Principal = new ClaimsPrincipal(identity);
    }

    /// <summary>旧入口只接受 xauat 会话；平台会话仅可用于明确要求平台策略的端点，不能充当校内成员。</summary>
    private static bool AllowedOnLegacyRoute(HttpContext http, SessionDescriptor session) => session.Kind switch
    {
        SessionKind.School => session.SchoolId == XauatSchool.Id,
        SessionKind.Platform => http.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Any(a => SchoolPolicies.IsPlatform(a.Policy)) == true,
        _ => false
    };
}
