using System.Text.Json;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using Microsoft.Extensions.Logging;
using Moq;
using StackExchange.Redis;

namespace MarketOurs.Test.Services;

[TestFixture]
public class LoginServiceTests
{
    private Mock<IUserService> _mockUserService;
    private Mock<IJwtService> _mockJwtService;
    private Mock<IConnectionMultiplexer> _mockRedis;
    private Mock<IDatabase> _mockDatabase;
    private Mock<ILogger<LoginService>> _mockLogger;
    private LoginService _loginService;
    private Mock<ISmsService> _mockSmsService;
    private Mock<IEmailService> _mockEmailService;

    [SetUp]
    public void SetUp()
    {
        _mockUserService = new Mock<IUserService>();
        _mockJwtService = new Mock<IJwtService>();
        _mockRedis = new Mock<IConnectionMultiplexer>();
        _mockDatabase = new Mock<IDatabase>();
        _mockLogger = new Mock<ILogger<LoginService>>();
        _mockEmailService = new Mock<IEmailService>();
        _mockSmsService = new Mock<ISmsService>();

        _mockRedis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(_mockDatabase.Object);
        var redisList = new List<IConnectionMultiplexer> { _mockRedis.Object };

        _loginService = new LoginService(
            _mockUserService.Object,
            redisList,
            _mockJwtService.Object,
            new JwtConfig(),
            _mockEmailService.Object,
            _mockSmsService.Object,
            new SmsConfig(),
            _mockLogger.Object
        );
    }

    [Test]
    public async Task Login_WithValidCredentials_ShouldReturnTokenDto()
    {
        // Arrange
        var user = new UserDto { Id = "1", Name = "Test User" };
        _mockUserService.Setup(s => s.LoginAsync("test", "password")).ReturnsAsync(user);
        _mockJwtService.Setup(j => j.GetAccessToken(user, It.IsAny<DeviceType>())).ReturnsAsync("access_token");
        _mockJwtService.Setup(j => j.GetRefreshToken(It.IsAny<DeviceType>())).ReturnsAsync("refresh_token");

        // Act
        var result = await _loginService.Login("test", "password", "Web");

        // Assert
        Assert.That(result, Is.Not.Null);
        Assert.That(result.AccessToken, Is.EqualTo("access_token"));
        Assert.That(result.RefreshToken, Is.EqualTo("refresh_token"));
    }

    [Test]
    public void Login_WithInvalidCredentials_ShouldThrowAuthException()
    {
        // Arrange
        _mockUserService.Setup(s => s.LoginAsync("test", "wrong")).ReturnsAsync((UserDto?)null);

        // Act & Assert
        var ex = Assert.ThrowsAsync<AuthException>(async () => await _loginService.Login("test", "wrong", "Web"));
        Assert.That(ex.ErrorCode, Is.EqualTo(ErrorCode.InvalidCredentials));
    }

    [Test]
    public async Task LoginWithOAuthAsync_WhenUserExists_ShouldReturnTokens()
    {
        // Arrange
        var user = new UserDto { Id = "1", Name = "OAuth User", IsActive = true, GithubId = "github_id" };
        _mockUserService.Setup(s => s.GetByThirdPartyIdAsync("Github", "github_id")).ReturnsAsync(user);
        _mockJwtService.Setup(j => j.GetAccessToken(user, It.IsAny<DeviceType>())).ReturnsAsync("access_token");
        _mockJwtService.Setup(j => j.GetRefreshToken(It.IsAny<DeviceType>())).ReturnsAsync("refresh_token");

        // Act
        var result = await _loginService.LoginWithOAuthAsync("Github", "github_id", "oauth@test.com", "OAuth User", "avatar_url", "Web");

        // Assert
        Assert.That(result, Is.Not.Null);
        Assert.That(result.AccessToken, Is.EqualTo("access_token"));
    }

    [Test]
    public async Task LoginWithOAuthAsync_WhenUserDoesNotExist_AndIsOurs_ShouldCreateUserAndReturnTokens()
    {
        // Arrange
        var newUser = new UserDto { Id = "2", Name = "New User", IsActive = true, OursId = "ours_id" };
        _mockUserService.Setup(s => s.GetByThirdPartyIdAsync("Ours", "ours_id")).ReturnsAsync((UserDto?)null);
        _mockUserService.Setup(s => s.GetByAccountAsync("new@test.com")).ReturnsAsync((UserDto?)null);
        _mockUserService.Setup(s => s.CreateAsync(It.IsAny<UserCreateDto>())).ReturnsAsync(newUser);
        _mockUserService.Setup(s => s.GetByIdAsync("2")).ReturnsAsync(newUser);
        _mockJwtService.Setup(j => j.GetAccessToken(newUser, It.IsAny<DeviceType>())).ReturnsAsync("access_token");
        _mockJwtService.Setup(j => j.GetRefreshToken(It.IsAny<DeviceType>())).ReturnsAsync("refresh_token");

        // Act
        var result = await _loginService.LoginWithOAuthAsync("Ours", "ours_id", "new@test.com", "New User", "avatar_url", "Web");

        // Assert
        Assert.That(result, Is.Not.Null);
        _mockUserService.Verify(s => s.CreateAsync(It.Is<UserCreateDto>(d => d.Account == "new@test.com")), Times.Once);
    }

    [Test]
    public async Task Login_WithRefreshToken_ShouldReturnNewTokens()
    {
        // Arrange
        var user = new UserDto { Id = "1", Name = "User 1", IsActive = true };
        _mockDatabase.Setup(db => db.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(new RedisValue("1"));
        _mockUserService.Setup(s => s.GetByIdAsync("1")).ReturnsAsync(user);
        _mockJwtService.Setup(j => j.GetAccessToken(user, It.IsAny<DeviceType>())).ReturnsAsync("new_access_token");
        _mockJwtService.Setup(j => j.GetRefreshToken(It.IsAny<DeviceType>())).ReturnsAsync("new_refresh_token");

        // Act
        var result = await _loginService.Login("valid_refresh_token", "Web");

        // Assert
        Assert.That(result, Is.Not.Null);
        Assert.That(result.AccessToken, Is.EqualTo("new_access_token"));
    }

    [Test]
    public async Task Login_OnMobile_ShouldStoreRefreshTokenForThirtyDays()
    {
        // Arrange
        var user = new UserDto { Id = "1", Name = "Mobile User", IsActive = true };
        _mockUserService.Setup(s => s.LoginAsync("mobile", "password")).ReturnsAsync(user);
        _mockJwtService.Setup(j => j.GetAccessToken(user, It.IsAny<DeviceType>())).ReturnsAsync("access_token");
        _mockJwtService.Setup(j => j.GetRefreshToken(It.IsAny<DeviceType>())).ReturnsAsync("refresh_token");

        // Act
        await _loginService.Login("mobile", "password", "Mobile");

        // Assert
        var refreshTokenWrite = _mockDatabase.Invocations.Single(invocation =>
            invocation.Method.Name == nameof(IDatabase.StringSetAsync) &&
            invocation.Arguments.Count >= 3 &&
            invocation.Arguments[0] is RedisKey key &&
            key.ToString() == CacheKeys.UserRefreshToken("refresh_token"));

        Assert.That(refreshTokenWrite.Arguments[1].ToString(), Is.EqualTo("1"));
        Assert.That(refreshTokenWrite.ToString(), Does.Contain("EX 2592000"));
    }

    [Test]
    public void Login_WithInvalidRefreshToken_ShouldThrowAuthException()
    {
        // Arrange
        _mockDatabase.Setup(db => db.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);

        // Act & Assert
        var ex = Assert.ThrowsAsync<AuthException>(async () => await _loginService.Login("invalid_refresh_token", "Web"));
        Assert.That(ex!.ErrorCode, Is.EqualTo(ErrorCode.RefreshTokenInvalid));
    }

    [Test]
    public async Task Logout_ShouldDeleteKeyInRedis()
    {
        // Arrange
        _mockDatabase.Setup(db => db.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>())).ReturnsAsync(true);

        // Act
        var result = await _loginService.Logout("1", "Web");

        // Assert
        Assert.That(result, Is.True);
        _mockDatabase.Verify(db => db.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()), Times.Once);
    }

    [Test]
    public async Task UnbindThirdPartyAsync_WithValidCode_ShouldVerifyAndClearBinding()
    {
        // Arrange
        _mockUserService.Setup(s => s.VerifyCurrentUserCodeAsync("1", "ABC123", "email")).ReturnsAsync(true);
        _mockUserService.Setup(s => s.ClearThirdPartyBindingAsync("1", "Github")).ReturnsAsync(new UserDto { Id = "1" });

        // Act
        var result = await _loginService.UnbindThirdPartyAsync("1", "Github", "email", "ABC123");

        // Assert
        Assert.That(result, Is.True);
        _mockUserService.Verify(s => s.VerifyCurrentUserCodeAsync("1", "ABC123", "email"), Times.Once);
        _mockUserService.Verify(s => s.ClearThirdPartyBindingAsync("1", "Github"), Times.Once);
    }

    [Test]
    public void UnbindThirdPartyAsync_WhenVerificationFails_ShouldNotClearBinding()
    {
        // Arrange
        _mockUserService.Setup(s => s.VerifyCurrentUserCodeAsync("1", "BAD", "email"))
            .ThrowsAsync(new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期"));

        // Act & Assert
        var ex = Assert.ThrowsAsync<AuthException>(async () =>
            await _loginService.UnbindThirdPartyAsync("1", "Github", "email", "BAD"));
        Assert.That(ex!.ErrorCode, Is.EqualTo(ErrorCode.InvalidToken));
        _mockUserService.Verify(s => s.ClearThirdPartyBindingAsync(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Test]
    public async Task SendRegistrationCodeAsync_EmailAccount_UsesRegistrationTemplate()
    {
        // Arrange
        var request = new UserCreateDto { Account = "new@test.com", Password = "password", Name = "New User" };
        _mockDatabase.Setup(db => db.StringGetAsync(CacheKeys.PreRegisterData("reg-token"), It.IsAny<CommandFlags>()))
            .ReturnsAsync(JsonSerializer.Serialize(request));
        _mockEmailService.Setup(s => s.SendEmailWithTemplateAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<object>(),
                It.IsAny<bool>()))
            .ReturnsAsync(true);

        // Act
        var result = await _loginService.SendRegistrationCodeAsync("reg-token");

        // Assert
        Assert.That(result, Is.True);
        _mockEmailService.Verify(s => s.SendEmailWithTemplateAsync(
            "new@test.com",
            "欢迎加入 MarketOurs - 验证您的注册信息",
            EmailTemplates.RegistrationCode,
            It.IsAny<object>(),
            true), Times.Once);
    }

    [Test]
    public async Task SendLoginCodeAsync_EmailAccount_UsesLoginTemplate()
    {
        // Arrange
        _mockEmailService.Setup(s => s.SendEmailWithTemplateAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<object>(),
                It.IsAny<bool>()))
            .ReturnsAsync(true);

        // Act
        var result = await _loginService.SendLoginCodeAsync("login@test.com");

        // Assert
        Assert.That(result, Is.True);
        _mockEmailService.Verify(s => s.SendEmailWithTemplateAsync(
            "login@test.com",
            "MarketOurs - 登录验证码",
            EmailTemplates.LoginCode,
            It.IsAny<object>(),
            true), Times.Once);
    }
}
