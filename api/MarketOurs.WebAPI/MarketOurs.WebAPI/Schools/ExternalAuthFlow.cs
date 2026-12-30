using System.Security.Claims;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services.Accounts;
using Microsoft.AspNetCore.Authentication;

namespace MarketOurs.WebAPI.Schools;

/// <summary>第三方登录和绑定入口共用的校验。</summary>
public static class ExternalAuthFlow
{
    public const string CookieScheme = "OAuth2";
    public const string StateItem = "mo_state";
    public const string ProviderItem = "mo_provider";
    private const string CallbackPath = "/v2/auth/external-callback";

    public static async Task<string> RequireSchemeAsync(IAuthenticationSchemeProvider schemes, string provider, ExternalOAuthConfig? oauth = null)
    {
        var name = ExternalAuthProviders.Normalize(provider);
        var scheme = name == null || oauth?.IsEnabled(name) == false ? null : (await schemes.GetAllSchemesAsync()).FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        return scheme?.Name ?? throw new BusinessException(ErrorCode.OAuthProviderNotSupported, "当前未启用该第三方登录", 400, null);
    }

    public static AuthenticationProperties Properties(string stateId, string provider, string returnUrl) => new()
    {
        RedirectUri = CallbackPath,
        // mo_return_url 仅供远程授权失败时回跳；成功路径只使用服务端状态。
        Items = { [StateItem] = stateId, [ProviderItem] = provider, ["mo_return_url"] = returnUrl }
    };

    public static void RequireReturnUrl(string? url)
    {
        if (!IsAllowedReturnUrl(url)) throw new BusinessException(ErrorCode.ParameterFormatError, "非法的回跳地址", 400, null);
    }

    /// <summary>
    /// 允许回跳的完整来源（协议、主机、端口）。部署以 OAUTH_RETURN_ORIGINS 明确列出，逗号分隔；
    /// 未配置时只有正式站点与本机开发服务器。不支持通配或后缀匹配。
    /// </summary>
    public const string OriginsVariable = "OAUTH_RETURN_ORIGINS";
    private static readonly string[] DefaultOrigins = ["https://lumalis.luckyfishes.site", "http://localhost:5173"];

    public static IReadOnlySet<string> AllowedOrigins(string? configured) =>
        (string.IsNullOrWhiteSpace(configured) ? DefaultOrigins : configured.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Where(o => Uri.TryCreate(o, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && !o.Contains('*') && uri.UserInfo.Length == 0 && uri.PathAndQuery == "/")
        .Select(o => new Uri(o).GetLeftPart(UriPartial.Authority)).ToHashSet(StringComparer.Ordinal);

    public static string RequireChallenge(string? challenge) => OAuthChallenge.IsValid(challenge)
        ? challenge!
        : throw new BusinessException(ErrorCode.ParameterFormatError, "缺少发起方校验值，请升级客户端后重试", 400, null);

    public static bool IsAllowedReturnUrl(string? url) => IsAllowedReturnUrl(url, AllowedOrigins(Environment.GetEnvironmentVariable(OriginsVariable)));

    public static bool IsAllowedReturnUrl(string? url, IReadOnlySet<string> origins)
    {
        // 浏览器会忽略控制字符并把反斜杠当作斜杠，含有这些字符的地址一律拒绝。
        if (string.IsNullOrWhiteSpace(url) || url.Any(c => char.IsControl(c) || c == '\\')) return false;
        if (url.StartsWith('/')) return !url.StartsWith("//");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (string.Equals(uri.Scheme, "marketours", StringComparison.OrdinalIgnoreCase)) return true;
        if (uri.Scheme is not ("http" or "https")) return false;
        return uri.UserInfo.Length == 0 && origins.Contains(uri.GetLeftPart(UriPartial.Authority));
    }

    /// <summary>GitHub 声明只来自已验证邮箱；其他平台须明确返回 email_verified。</summary>
    public static bool IsEmailVerified(string provider, ClaimsPrincipal principal) =>
        string.Equals(provider, ExternalAuthProviders.GitHub, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(principal.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);

    public static string Append(string url, string query) => url + (url.Contains('?') ? '&' : '?') + query;
}
