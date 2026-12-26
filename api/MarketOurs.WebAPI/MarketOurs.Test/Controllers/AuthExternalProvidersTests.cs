using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using MarketOurs.WebAPI.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Controllers;

[TestFixture]
public class AuthExternalProvidersTests
{
    [Test]
    public void FromEnvironment_DefaultPlaceholderCredentials_AreExcluded()
    {
        var env = new Dictionary<string, string?>
        {
            ["GITHUB_CLIENTID"] = "default",
            ["GITHUB_CLIENTSECRET"] = "default",
            ["GOOGLE_CLIENTID"] = "real-google-id",
            ["GOOGLE_CLIENTSECRET"] = "real-google-secret",
            ["OURS_CLIENTID"] = "real-ours-id",
            ["OURS_CLIENTSECRET"] = "real-ours-secret"
            // Ours 缺少三个端点配置，不应启用（已移除硬编码占位 URL）
        };

        var config = ExternalOAuthConfig.FromEnvironment(key => env.GetValueOrDefault(key));

        Assert.That(config.ConfiguredProviders, Is.EqualTo(new[] { ExternalAuthProviders.Google }));
        Assert.That(config.EnabledProviders, Is.EqualTo(new[] { ExternalAuthProviders.Google }));
        Assert.That(config.IsEnabled("Google"), Is.True);
        Assert.That(config.IsEnabled("GitHub"), Is.False);
        Assert.That(config.IsEnabled("Ours"), Is.False);
    }

    [Test]
    public void FromEnvironment_ExplicitEnabledList_ControlsOrderAndFiltersProviders()
    {
        var env = new Dictionary<string, string?>
        {
            ["GITHUB_CLIENTID"] = "gh-id",
            ["GITHUB_CLIENTSECRET"] = "gh-secret",
            ["GOOGLE_CLIENTID"] = "gg-id",
            ["GOOGLE_CLIENTSECRET"] = "gg-secret",
            ["WEIXIN_CLIENTID"] = "wx-id",
            ["WEIXIN_CLIENTSECRET"] = "wx-secret",
            ["OURS_CLIENTID"] = "ours-id",
            ["OURS_CLIENTSECRET"] = "ours-secret",
            ["OURS_AUTHORIZATION_ENDPOINT"] = "https://auth.example.edu/oauth2/authorize",
            ["OURS_TOKEN_ENDPOINT"] = "https://auth.example.edu/oauth2/token",
            ["OURS_USERINFO_ENDPOINT"] = "https://auth.example.edu/oauth2/userinfo",
            ["OAUTH_ENABLED_PROVIDERS"] = "github, wechat, Ours, UnknownOne"
        };

        var config = ExternalOAuthConfig.FromEnvironment(key => env.GetValueOrDefault(key));

        Assert.That(config.EnabledProviders, Is.EqualTo(new[]
        {
            ExternalAuthProviders.GitHub,
            ExternalAuthProviders.Weixin,
            ExternalAuthProviders.Ours
        }));
        Assert.That(config.IsEnabled("Google"), Is.False);
        Assert.That(config.UnknownRequestedProviders, Is.EqualTo(new[] { "UnknownOne" }));
        Assert.That(config.UnconfiguredRequestedProviders, Is.Empty);
    }

    [Test]
    public void FromEnvironment_NoneDisablesAllProviders()
    {
        var env = new Dictionary<string, string?>
        {
            ["GITHUB_CLIENTID"] = "gh-id",
            ["GITHUB_CLIENTSECRET"] = "gh-secret",
            ["OAUTH_ENABLED_PROVIDERS"] = "none"
        };

        var config = ExternalOAuthConfig.FromEnvironment(key => env.GetValueOrDefault(key));

        Assert.That(config.ConfiguredProviders, Is.EqualTo(new[] { ExternalAuthProviders.GitHub }));
        Assert.That(config.EnabledProviders, Is.Empty);
        Assert.That(config.IsEnabled("GitHub"), Is.False);
    }

    [Test]
    public void FromEnvironment_RequestedUnconfiguredProvider_IsSkippedAndRecorded()
    {
        var env = new Dictionary<string, string?>
        {
            ["GOOGLE_CLIENTID"] = "gg-id",
            ["GOOGLE_CLIENTSECRET"] = "gg-secret",
            ["OAUTH_ENABLED_PROVIDERS"] = "Ours,Google"
        };

        var config = ExternalOAuthConfig.FromEnvironment(key => env.GetValueOrDefault(key));

        Assert.That(config.EnabledProviders, Is.EqualTo(new[] { ExternalAuthProviders.Google }));
        Assert.That(config.UnconfiguredRequestedProviders, Is.EqualTo(new[] { ExternalAuthProviders.Ours }));
    }

    [Test]
    public async Task GetExternalProviders_ReturnsEnabledAndRegisteredSchemesInConfiguredOrder()
    {
        var config = new ExternalOAuthConfig(
            configuredProviders: [ExternalAuthProviders.Google, ExternalAuthProviders.GitHub, ExternalAuthProviders.Weixin],
            enabledProviders: [ExternalAuthProviders.GitHub, ExternalAuthProviders.Weixin, ExternalAuthProviders.Google]);

        var schemeProvider = new Mock<IAuthenticationSchemeProvider>();
        schemeProvider.Setup(s => s.GetAllSchemesAsync()).ReturnsAsync(new[]
        {
            new AuthenticationScheme("Bearer", "Bearer", typeof(IAuthenticationHandler)),
            new AuthenticationScheme("Google", "Google", typeof(IAuthenticationHandler)),
            new AuthenticationScheme("GitHub", "GitHub", typeof(IAuthenticationHandler))
            // Weixin 未注册，应被过滤掉
        });

        var controller = CreateController(config);
        var response = await controller.GetExternalProviders(schemeProvider.Object);

        Assert.That(response.Code, Is.EqualTo(200));
        Assert.That(response.Data, Is.EqualTo(new[] { ExternalAuthProviders.GitHub, ExternalAuthProviders.Google }));
    }

    [Test]
    public void ExternalLogin_DisabledProvider_ThrowsOAuthProviderNotSupported()
    {
        var config = new ExternalOAuthConfig(
            configuredProviders: [ExternalAuthProviders.Google],
            enabledProviders: [ExternalAuthProviders.Google]);

        var schemeProvider = new Mock<IAuthenticationSchemeProvider>();
        schemeProvider.Setup(s => s.GetAllSchemesAsync()).ReturnsAsync(new[]
        {
            new AuthenticationScheme("Google", "Google", typeof(IAuthenticationHandler)),
            new AuthenticationScheme("Ours", "Ours", typeof(IAuthenticationHandler))
        });

        var controller = CreateController(config);

        var ex = Assert.ThrowsAsync<BusinessException>(async () =>
            await controller.ExternalLogin(schemeProvider.Object, "Ours", "/"));

        Assert.That(ex!.ErrorCode, Is.EqualTo(ErrorCode.OAuthProviderNotSupported));
    }

    private static AuthController CreateController(ExternalOAuthConfig config)
    {
        var luckyVerify = new LuckyVerifyClient(
            new HttpClient(),
            LuckyVerifyOptions.FromEnvironment(true),
            Array.Empty<IConnectionMultiplexer>(),
            NullLogger<LuckyVerifyClient>.Instance);

        return new AuthController(
            new Mock<ILoginService>().Object,
            new Mock<IUserService>().Object,
            new Mock<ICaptchaService>().Object,
            luckyVerify,
            NullLogger<AuthController>.Instance,
            config);
    }
}
