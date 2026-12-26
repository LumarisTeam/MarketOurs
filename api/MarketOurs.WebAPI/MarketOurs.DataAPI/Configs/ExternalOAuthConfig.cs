namespace MarketOurs.DataAPI.Configs;

/// <summary>
/// 受支持的第三方 OAuth 登录平台标识与标准化工具
/// </summary>
public static class ExternalAuthProviders
{
    public const string Ours = "Ours";
    public const string Google = "Google";
    public const string GitHub = "GitHub";
    public const string Weixin = "Weixin";

    /// <summary>
    /// 未显式指定 OAUTH_ENABLED_PROVIDERS 时的默认顺序
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultOrder = [Ours, Google, GitHub, Weixin];

    /// <summary>
    /// 将任意大小写或常见别名的平台名标准化为规范标识，不支持则返回 null
    /// </summary>
    public static string? Normalize(string? provider)
    {
        if (string.IsNullOrWhiteSpace(provider)) return null;

        return provider.Trim().ToLowerInvariant() switch
        {
            "ours" => Ours,
            "google" => Google,
            "github" => GitHub,
            "weixin" or "wechat" => Weixin,
            _ => null
        };
    }

    public static bool IsSupported(string? provider) => Normalize(provider) != null;
}

/// <summary>
/// 第三方 OAuth 登录配置，支持自动检测有效密钥并通过 OAUTH_ENABLED_PROVIDERS 控制启用项与展示顺序
/// </summary>
public sealed class ExternalOAuthConfig
{
    private readonly HashSet<string> _enabledSet;

    public string? GitHubClientId { get; init; }
    public string? GitHubClientSecret { get; init; }

    public string? GoogleClientId { get; init; }
    public string? GoogleClientSecret { get; init; }

    public string? WeixinClientId { get; init; }
    public string? WeixinClientSecret { get; init; }

    public string? OursClientId { get; init; }
    public string? OursClientSecret { get; init; }
    public string? OursAuthorizationEndpoint { get; init; }
    public string? OursTokenEndpoint { get; init; }
    public string? OursUserInfoEndpoint { get; init; }

    /// <summary>
    /// 密钥与端点均已就绪的平台列表
    /// </summary>
    public IReadOnlyList<string> ConfiguredProviders { get; init; }

    /// <summary>
    /// 最终对客户端开放的第三方登录平台列表（保留配置顺序）
    /// </summary>
    public IReadOnlyList<string> EnabledProviders { get; init; }

    /// <summary>
    /// OAUTH_ENABLED_PROVIDERS 中填写但系统不支持的平台名（用于启动日志告警）
    /// </summary>
    public IReadOnlyList<string> UnknownRequestedProviders { get; init; }

    /// <summary>
    /// OAUTH_ENABLED_PROVIDERS 中填写但缺少有效密钥/端点配置的平台名（用于启动日志告警）
    /// </summary>
    public IReadOnlyList<string> UnconfiguredRequestedProviders { get; init; }

    public ExternalOAuthConfig(
        IReadOnlyList<string> configuredProviders,
        IReadOnlyList<string> enabledProviders,
        IReadOnlyList<string>? unknownRequestedProviders = null,
        IReadOnlyList<string>? unconfiguredRequestedProviders = null)
    {
        ConfiguredProviders = configuredProviders;
        EnabledProviders = enabledProviders;
        UnknownRequestedProviders = unknownRequestedProviders ?? [];
        UnconfiguredRequestedProviders = unconfiguredRequestedProviders ?? [];
        _enabledSet = new HashSet<string>(enabledProviders, StringComparer.OrdinalIgnoreCase);
    }

    public bool IsEnabled(string? provider) =>
        ExternalAuthProviders.Normalize(provider) is { } canonical && _enabledSet.Contains(canonical);

    public static bool IsCredentialConfigured(string? clientId, string? clientSecret) =>
        !string.IsNullOrWhiteSpace(clientId) &&
        !string.IsNullOrWhiteSpace(clientSecret) &&
        !string.Equals(clientId.Trim(), "default", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(clientSecret.Trim(), "default", StringComparison.OrdinalIgnoreCase);

    public static bool IsEndpointConfigured(string? endpoint) =>
        !string.IsNullOrWhiteSpace(endpoint) &&
        !string.Equals(endpoint.Trim(), "default", StringComparison.OrdinalIgnoreCase) &&
        Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    public static ExternalOAuthConfig FromEnvironment(Func<string, string?>? getEnv = null)
    {
        var read = getEnv ?? (key => Environment.GetEnvironmentVariable(key, EnvironmentVariableTarget.Process));

        var githubClientId = read("GITHUB_CLIENTID")?.Trim();
        var githubClientSecret = read("GITHUB_CLIENTSECRET")?.Trim();
        var googleClientId = read("GOOGLE_CLIENTID")?.Trim();
        var googleClientSecret = read("GOOGLE_CLIENTSECRET")?.Trim();
        var weixinClientId = read("WEIXIN_CLIENTID")?.Trim();
        var weixinClientSecret = read("WEIXIN_CLIENTSECRET")?.Trim();
        var oursClientId = read("OURS_CLIENTID")?.Trim();
        var oursClientSecret = read("OURS_CLIENTSECRET")?.Trim();
        var oursAuthEndpoint = read("OURS_AUTHORIZATION_ENDPOINT")?.Trim();
        var oursTokenEndpoint = read("OURS_TOKEN_ENDPOINT")?.Trim();
        var oursUserInfoEndpoint = read("OURS_USERINFO_ENDPOINT")?.Trim();

        var configuredSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (IsCredentialConfigured(oursClientId, oursClientSecret) &&
            IsEndpointConfigured(oursAuthEndpoint) &&
            IsEndpointConfigured(oursTokenEndpoint) &&
            IsEndpointConfigured(oursUserInfoEndpoint))
        {
            configuredSet.Add(ExternalAuthProviders.Ours);
        }

        if (IsCredentialConfigured(googleClientId, googleClientSecret))
        {
            configuredSet.Add(ExternalAuthProviders.Google);
        }

        if (IsCredentialConfigured(githubClientId, githubClientSecret))
        {
            configuredSet.Add(ExternalAuthProviders.GitHub);
        }

        if (IsCredentialConfigured(weixinClientId, weixinClientSecret))
        {
            configuredSet.Add(ExternalAuthProviders.Weixin);
        }

        var configuredList = ExternalAuthProviders.DefaultOrder
            .Where(configuredSet.Contains)
            .ToList();

        var rawEnabled = read("OAUTH_ENABLED_PROVIDERS");
        var enabledList = new List<string>();
        var unknownList = new List<string>();
        var unconfiguredList = new List<string>();

        if (string.IsNullOrWhiteSpace(rawEnabled))
        {
            enabledList.AddRange(configuredList);
        }
        else
        {
            var trimmed = rawEnabled.Trim();
            var disableAll = string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(trimmed, "off", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(trimmed, "[]", StringComparison.Ordinal);

            if (!disableAll)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var tokens = trimmed.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                foreach (var token in tokens)
                {
                    var canonical = ExternalAuthProviders.Normalize(token);
                    if (canonical == null)
                    {
                        unknownList.Add(token);
                        continue;
                    }

                    if (!configuredSet.Contains(canonical))
                    {
                        if (!unconfiguredList.Contains(canonical, StringComparer.OrdinalIgnoreCase))
                        {
                            unconfiguredList.Add(canonical);
                        }
                        continue;
                    }

                    if (seen.Add(canonical))
                    {
                        enabledList.Add(canonical);
                    }
                }
            }
        }

        return new ExternalOAuthConfig(configuredList, enabledList, unknownList, unconfiguredList)
        {
            GitHubClientId = githubClientId,
            GitHubClientSecret = githubClientSecret,
            GoogleClientId = googleClientId,
            GoogleClientSecret = googleClientSecret,
            WeixinClientId = weixinClientId,
            WeixinClientSecret = weixinClientSecret,
            OursClientId = oursClientId,
            OursClientSecret = oursClientSecret,
            OursAuthorizationEndpoint = oursAuthEndpoint,
            OursTokenEndpoint = oursTokenEndpoint,
            OursUserInfoEndpoint = oursUserInfoEndpoint
        };
    }
}
