using System.Security.Cryptography;
using System.Text.Json;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services.Accounts;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services;

/// <summary>
/// 登录与会话管理服务接口，处理不同类型的登录流程及 Token 生命周期
/// </summary>
public interface ILoginService
{
    /// <summary>
    /// 标准账号密码登录
    /// </summary>
    /// <param name="account">账号 (邮箱或手机号)</param>
    /// <param name="password">密码</param>
    /// <param name="deviceType">设备类型 (Web/Mobile)</param>
    /// <returns>包含双 Token 的对象</returns>
    public Task<TokenDto> Login(string account, string password, string deviceType);

    /// <summary>
    /// 使用刷新令牌 (Refresh Token) 换取新的访问令牌
    /// </summary>
    /// <param name="token">刷新令牌</param>
    /// <param name="deviceType">设备类型</param>
    /// <returns>新签发的令牌对</returns>
    public Task<TokenDto> Login(string token, string deviceType);

    /// <summary>
    /// OAuth2 第三方登录回调处理
    /// </summary>
    /// <param name="provider">平台名称</param>
    /// <param name="providerId">第三方平台用户唯一标识</param>
    /// <param name="account">第三方返回的唯一标识/邮箱</param>
    /// <param name="name">用户名</param>
    /// <param name="avatar">头像地址</param>
    /// <param name="deviceType">设备类型</param>
    /// <returns>登录成功的 Token</returns>
    public Task<TokenDto> LoginWithOAuthAsync(string provider, string providerId, string account, string name,
        string avatar, string deviceType, bool emailVerified = false);

    /// <summary>
    /// 绑定第三方平台账号
    /// </summary>
    public Task<bool> BindThirdPartyAsync(string userId, string provider, string providerId);

    /// <summary>
    /// 解绑第三方平台账号，要求本次邮箱或手机验证码通过。
    /// </summary>
    public Task<bool> UnbindThirdPartyAsync(string userId, string provider, string channel, string code);

    /// <summary>
    /// 注销登录，销毁会话缓存
    /// </summary>
    /// <param name="id">用户 ID</param>
    /// <param name="deviceType">设备类型</param>
    public Task<bool> Logout(string id, string deviceType);

    /// <summary>
    /// 撤销整条会话，包括其刷新令牌
    /// </summary>
    public Task LogoutSessionAsync(string sessionId);

    /// <summary>
    /// 账号在 xauat 的成员 ID；没有时返回空
    /// </summary>
    public Task<string?> FindMemberIdAsync(string accountId);

    /// <summary>
    /// 验证当前请求持有的 Token 是否合法且在有效期内 (与 Redis 状态一致)
    /// </summary>
    public Task<bool> ValidateToken(string userId, string token, string deviceType);

    /// <summary>
    /// 预注册：检查账号是否可用并返回注册令牌
    /// </summary>
    public Task<string> RegisterUserAsync(UserCreateDto request);

    /// <summary>
    /// 发送注册验证码 (基于注册令牌)
    /// </summary>
    public Task<bool> SendRegistrationCodeAsync(string regToken, string? captchaToken = null);

    /// <summary>
    /// 验证并最终完成注册 (创建用户)
    /// </summary>
    public Task<UserDto> VerifyAndRegisterAsync(string regToken, string code);

    /// <summary>
    /// 发送登录验证码
    /// </summary>
    /// <param name="account">邮箱或手机号</param>
    /// <returns>是否成功</returns>
    public Task<bool> SendLoginCodeAsync(string account, string? captchaToken = null);

    /// <summary>
    /// 使用验证码登录 (自动注册)
    /// </summary>
    /// <param name="account">邮箱或手机号</param>
    /// <param name="code">验证码</param>
    /// <param name="deviceType">设备类型</param>
    /// <returns>令牌对</returns>
    public Task<TokenDto> LoginByCodeAsync(string account, string code, string deviceType);
}

public class LoginService(
    IUserService userService,
    IEnumerable<IConnectionMultiplexer> redisEnumerable,
    IJwtService jwtService,
    JwtConfig jwtConfig,
    IEmailService emailService,
    ISmsService smsService,
    SmsConfig smsConfig,
    ILogger<LoginService> logger,
    LuckyVerifyClient? luckyVerify = null,
    ICaptchaService? captchaService = null,
    ISessionService? sessions = null,
    ISchoolEnrollmentStore? enrollments = null,
    IAccountStore? accounts = null) : ILoginService
{
    private readonly IConnectionMultiplexer? _redis = redisEnumerable.FirstOrDefault();
    private LegacyCodeStore Codes => new(_redis ?? throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用"));

    public async Task<TokenDto> Login(string account, string password, string deviceType)
    {
        var user = await userService.LoginAsync(account, password);
        if (user == null)
        {
            throw new AuthException(ErrorCode.InvalidCredentials, "用户不存在或密码错误");
        }

        return await GenerateTokenForUser(user, deviceType);
    }

    /// <inheritdoc/>
    public async Task<TokenDto> LoginWithOAuthAsync(string provider, string providerId, string account, string name,
        string avatar, string deviceType, bool emailVerified = false)
    {
        var email = account.Contains('@') ? account : null;
        if (enrollments != null)
        {
            var ns = ExternalIdentityModel.NamespaceOf(provider)
                     ?? throw new BusinessException(ErrorCode.UnsupportedOAuthPlatform, "不支持的第三方平台");
            var match = await enrollments.MatchAsync(new IdentityProof { ExternalNamespace = ns, ExternalSubject = providerId }, email);
            if (match.ContactBelongsToExistingAccount) throw NotLinked();
            var accountId = match.AccountId ?? await EnrollAsync(new IdentityProof
            {
                ExternalNamespace = ns, ExternalSubject = providerId, VerifiedEmail = emailVerified ? email : null
            }, name, Guid.NewGuid().ToString("N"), avatar, Guid.NewGuid().ToString("N"));
            return await sessions!.IssueSchoolAsync(accountId, XauatSchool.Id, deviceType);
        }

        // 1. 优先通过第三方 ID 查找
        var user = await userService.GetByThirdPartyIdAsync(provider, providerId);

        // 2. 邮箱相同不能证明是同一人：须先登录原账号再显式绑定
        if (user == null)
        {
            if (await userService.GetByAccountAsync(account) != null) throw NotLinked();
            user = await userService.CreateAsync(new UserCreateDto
            {
                Account = account,
                Password = Guid.NewGuid().ToString("N"),
                Name = name,
                Role = "User",
                Avatar = avatar
            });

            // 绑定第三方 ID
            await BindThirdPartyAsync(user.Id, provider, providerId);
        }

        // 3. 安全检查：此时 user 一定不为 null
        if (user == null)
        {
            throw new AuthException(ErrorCode.LinkedAccountNotFound, "未找到关联账户，请先登录并绑定。");
        }

        if (!user.IsActive)
        {
            throw new AuthException(ErrorCode.AccountNotActive, "您的账号尚未激活或已被禁用", 403);
        }

        return await GenerateTokenForUser(user, deviceType);
    }

    private static AuthException NotLinked() =>
        new(ErrorCode.OAuthAccountNotLinked, "该邮箱已有账号，请先登录原账号再绑定第三方平台", 409);

    /// <summary>旧入口的首次入校：固定 xauat，与新版入口共用同一准入、建号与审计事务。</summary>
    private async Task<string> EnrollAsync(IdentityProof proof, string name, string password, string avatar, string requestId) =>
        (await enrollments!.EnrollAsync(new EnrollmentCommand(XauatSchool.Id, requestId, proof,
            new NewAccountProfile(name, password.StringToHash(), avatar)))).AccountId;

    /// <inheritdoc/>
    public async Task<bool> BindThirdPartyAsync(string userId, string provider, string providerId)
    {
        var userDto = await userService.GetByIdAsync(userId);
        if (userDto == null) return false;
        if (accounts != null)
        {
            await accounts.BindIdentityAsync(userDto.AccountId, ExternalIdentityModel.NamespaceOf(provider)
                ?? throw new BusinessException(ErrorCode.UnsupportedOAuthPlatform, "不支持的第三方平台"), providerId, null);
            return true;
        }

        // 检查该第三方 ID 是否已被其他账户绑定
        var existingUser = await userService.GetByThirdPartyIdAsync(provider, providerId);
        if (existingUser != null && existingUser.Id != userId)
        {
            throw new BusinessException(ErrorCode.OAuthAccountAlreadyLinked, "该第三方账号已被其他账户绑定");
        }

        var updateDto = new UserUpdateDto
        {
            Name = userDto.Name,
            Avatar = userDto.Avatar,
            Info = userDto.Info
        };

        switch (provider.ToLower())
        {
            case "github":
                updateDto.GithubId = providerId;
                break;
            case "google":
                updateDto.GoogleId = providerId;
                break;
            case "weixin":
                updateDto.WeixinId = providerId;
                break;
            case "ours":
                updateDto.OursId = providerId;
                break;
            default:
                throw new BusinessException(ErrorCode.UnsupportedOAuthPlatform, "不支持的第三方平台");
        }

        await userService.UpdateAsync(userId, updateDto);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> UnbindThirdPartyAsync(string userId, string provider, string channel, string code)
    {
        await userService.VerifyCurrentUserCodeAsync(userId, code, channel);
        if (accounts != null)
        {
            var user = await userService.GetByIdAsync(userId) ?? throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
            await accounts.UnbindIdentityAsync(user.AccountId, ExternalIdentityModel.NamespaceOf(provider)
                ?? throw new BusinessException(ErrorCode.UnsupportedOAuthPlatform, "不支持的第三方平台"), null);
            return true;
        }

        await userService.ClearThirdPartyBindingAsync(userId, provider);
        return true;
    }

    /// <summary>
    /// 生成 Token
    /// </summary>
    /// <param name="user"></param>
    /// <param name="deviceType"></param>
    /// <returns></returns>
    private async Task<TokenDto> GenerateTokenForUser(UserDto user, string deviceType)
    {
        if (sessions != null)
            return await sessions.IssueSchoolAsync(user.AccountId, XauatSchool.Id, deviceType, accountVersion: user.SessionVersion);

        // 无论如何，每次登录都签发一个具有完整有效期的新 Token
        var token = await jwtService.GetAccessToken(user, deviceType.GetDeviceTypeEnum());

        var db = _redis?.GetDatabase();
        var refreshToken = await jwtService.GetRefreshToken(deviceType.GetDeviceTypeEnum());
        if (db == null)
        {
            return new TokenDto
            {
                AccessToken = token,
                RefreshToken = refreshToken
            };
        }

        var key = CacheKeys.UserAccessToken(user.Id, deviceType);
        var refreshTokenTtl = GetRefreshTokenTtl(deviceType.GetDeviceTypeEnum());

        // 使用异步方法将新 Token 存入 Redis，直接覆盖旧值 (可用于踢掉旧设备的会话)
        await db.StringSetAsync(key, token, TimeSpan.FromHours(2));
        await db.StringSetAsync(CacheKeys.UserRefreshToken(refreshToken), user.Id, refreshTokenTtl);

        return new TokenDto
        {
            AccessToken = token,
            RefreshToken = refreshToken
        };
    }

    private TimeSpan GetRefreshTokenTtl(DeviceType deviceType)
    {
        var hours = deviceType switch
        {
            DeviceType.Mobile => jwtConfig.MobileRefreshTokenExpiryHours,
            DeviceType.Desktop => jwtConfig.DesktopRefreshTokenExpiryHours,
            DeviceType.Web => jwtConfig.WebRefreshTokenExpiryHours,
            _ => jwtConfig.WebRefreshTokenExpiryHours
        };

        return TimeSpan.FromHours(hours);
    }

    public async Task<TokenDto> Login(string token, string deviceType)
    {
        var db = _redis?.GetDatabase();

        if (db == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis服务未找到");
        if (sessions != null)
        {
            if (token.Contains('.')) return await sessions.RefreshAsync(token, deviceType, SessionKind.School, XauatSchool.Id);

            // 升级前签发的刷新令牌：令牌自带设备后缀，且只记录账号。原子取出后仅换发 xauat 会话，最多成功一次。
            if (!token.EndsWith("_" + deviceType.GetDeviceTypeEnum(), StringComparison.Ordinal))
                throw new AuthException(ErrorCode.RefreshTokenInvalid, "刷新令牌无效或已过期");
            var legacy = await db.StringGetDeleteAsync(CacheKeys.UserRefreshToken(token));
            // 升级时所有账号的代次为 1，此类令牌只在升级前签发：代次变化说明此后已改密、认领或停用，令牌随之作废。
            if (!legacy.HasValue || (accounts != null && (await accounts.FindByIdAsync(legacy.ToString()))?.SessionVersion != 1))
                throw new AuthException(ErrorCode.RefreshTokenInvalid, "刷新令牌无效或已过期");
            return await sessions.IssueSchoolAsync(legacy.ToString(), XauatSchool.Id, deviceType, accountVersion: accounts == null ? null : 1);
        }

        var idRedis = await db.StringGetAsync(CacheKeys.UserRefreshToken(token));
        if (!idRedis.HasValue) throw new AuthException(ErrorCode.RefreshTokenInvalid, "刷新令牌无效或已过期");

        var user = await userService.GetByIdAsync(idRedis.ToString());
        if (user is not { IsActive: true })
        {
            throw new AuthException(ErrorCode.RefreshTokenInvalid, "刷新令牌无效或已过期");
        }

        // 刷新 Token 时重新生成一对令牌
        return await GenerateTokenForUser(user, deviceType);
    }

    /// <inheritdoc/>
    public async Task<bool> Logout(string id, string deviceType)
    {
        var db = _redis?.GetDatabase();

        if (db == null) return true;

        if (string.IsNullOrEmpty(deviceType)) deviceType = "*";

        var key = CacheKeys.UserAccessToken(id, deviceType);

        return await db.KeyDeleteAsync(key);
    }

    /// <inheritdoc/>
    public Task LogoutSessionAsync(string sessionId) => sessions == null
        ? throw new BusinessException(ErrorCode.CacheUnavailable, "会话服务不可用", 503, null)
        : sessions.RevokeAsync(sessionId);

    /// <inheritdoc/>
    public async Task<string?> FindMemberIdAsync(string accountId) => await userService.GetMemberIdAsync(accountId);

    /// <inheritdoc/>
    public async Task<bool> ValidateToken(string userId, string token, string deviceType)
    {
        var db = _redis?.GetDatabase();

        if (db == null) return jwtService.ValidateAccessToken(token).isValid;

        var t = await db.StringGetAsync(CacheKeys.UserAccessToken(userId, deviceType));

        if (!t.HasValue) return false;

        return t.ToString() == token;
    }

    /// <inheritdoc/>
    public async Task<string> RegisterUserAsync(UserCreateDto request)
    {
        // 强制普通用户角色，防御任何调用方传入提权角色
        request.Role = "User";

        // 1. 检查账号是否已存在
        var existingUser = await userService.GetByAccountAsync(request.Account);
        if (existingUser != null)
        {
            throw new BusinessException(ErrorCode.AccountAlreadyExists, "账号已存在", 409, null);
        }

        // 2. 生成预注册令牌
        var regToken = Guid.NewGuid().ToString("N");

        if (_redis != null)
        {
            var db = _redis.GetDatabase();
            var json = JsonSerializer.Serialize(request);
            // 存入 Redis，有效期 30 分钟
            await db.StringSetAsync(CacheKeys.PreRegisterData(regToken), json, TimeSpan.FromMinutes(30));
        }
        else
        {
            throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        }

        return regToken;
    }

    /// <inheritdoc/>
    public async Task<bool> SendRegistrationCodeAsync(string regToken, string? captchaToken = null)
    {
        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        var db = _redis.GetDatabase();

        // 1. 从 Redis 获取预注册数据
        var json = await db.StringGetAsync(CacheKeys.PreRegisterData(regToken));
        if (!json.HasValue)
        {
            throw new AuthException(ErrorCode.RegistrationSessionExpired, "注册会话已过期，请重新开始");
        }

        var request = JsonSerializer.Deserialize<UserCreateDto>(json.ToString());
        if (request == null) throw new BusinessException(ErrorCode.DataProcessingFailed, "解析注册信息失败");

        if (luckyVerify?.UsesEmailCode(VerificationScenes.Register, request.Account) == true)
        {
            await luckyVerify.SendEmailCodeAsync(VerificationScenes.Register, request.Account, captchaToken, regToken);
            return true;
        }

        if (captchaToken != null && (captchaService == null || !await captchaService.ValidateCaptchaTokenAsync(captchaToken)))
            throw new BusinessException(ErrorCode.VerificationCodeInvalid, "滑块验证已过期，请重新验证");

        // 2. 生成 6 位密码学安全随机验证码
        var isEmail = request.Account.Contains('@');
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        // 3. 存储验证码到 Redis (与 Token 关联)，有效期 15 分钟
        if (enrollments != null)
            await Codes.IssueAsync(LegacyCodeStore.Register, regToken, new LegacyCode("", SchoolDigests.NormalizeContact(request.Account)), code, TimeSpan.FromMinutes(15));
        else await db.StringSetAsync(CacheKeys.RegistrationCode(regToken), code, TimeSpan.FromMinutes(15));

        // 4. 发送验证码

        if (isEmail)
        {
            var subject = "欢迎加入 MarketOurs - 验证您的注册信息";
            var sent = await emailService.SendEmailWithTemplateAsync(request.Account, subject, EmailTemplates.RegistrationCode,
                new { token = code });
            if (!sent) throw new BusinessException(ErrorCode.EmailSendFailed, "注册验证码发送失败");
            return true;
        }

        try
        {
            // 发送短信验证码
            var response = await smsService.RequestAsync("sms.message.send", new UniSmsModel()
            {
                To = request.Account,
                Signature = smsConfig.Signature,
                TemplateId = "pub_verif_ttl3",
                TemplateData = new Dictionary<string, object>()
                {
                    ["code"] = code,
                    ["ttl"] = 15
                }
            });

            if (response is not UniResponse { Code: "0" })
            {
                throw new BusinessException(ErrorCode.SmsSendFailed, "注册验证码发送失败");
            }

            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "发送注册短信验证码失败: {Account}", request.Account);
            throw new BusinessException(ErrorCode.SmsSendFailed, "注册验证码发送失败", innerException: ex);
        }
    }

    /// <inheritdoc/>
    public async Task<UserDto> VerifyAndRegisterAsync(string regToken, string code)
    {
        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        var db = _redis.GetDatabase();

        // 获取预注册数据，使用同一会话发送和验证验证码。
        var json = await db.StringGetAsync(CacheKeys.PreRegisterData(regToken));
        if (!json.HasValue)
        {
            throw new AuthException(ErrorCode.RegistrationSessionExpired, "注册信息已过期");
        }

        var request = JsonSerializer.Deserialize<UserCreateDto>(json.ToString());
        if (request == null) throw new BusinessException(ErrorCode.DataProcessingFailed, "解析注册信息失败");

        var valid = luckyVerify?.UsesEmailCode(VerificationScenes.Register, request.Account) == true
            ? await luckyVerify.VerifyEmailCodeAsync(VerificationScenes.Register, request.Account, code, regToken)
            : enrollments != null
                ? await Codes.ConsumeAsync(LegacyCodeStore.Register, regToken, code, keep: true) != null
                : await db.StringGetAsync(CacheKeys.RegistrationCode(regToken)) == code;
        if (!valid)
            throw new AuthException(ErrorCode.VerificationCodeInvalid, "验证码无效或已过期");

        // 创建用户并激活。注册令牌即请求号，重复提交返回同一账号。
        UserDto user;
        if (enrollments != null)
        {
            var isEmail = request.Account.Contains('@');
            var accountId = await EnrollAsync(new IdentityProof
            {
                VerifiedEmail = isEmail ? request.Account : null, VerifiedPhone = isEmail ? null : request.Account
            }, request.Name, request.Password, request.Avatar, regToken);
            user = await userService.GetByAccountAsync(request.Account)
                   ?? throw new BusinessException(ErrorCode.DataProcessingFailed, $"账号 {accountId} 建立后不可用");
        }
        else
        {
            user = await userService.CreateAsync(request);
        }

        // 4. 清理 Redis
        await db.KeyDeleteAsync(CacheKeys.PreRegisterData(regToken));
        await db.KeyDeleteAsync(CacheKeys.RegistrationCode(regToken));

        logger.LogInformation("用户 {Account} 验证通过，注册成功", request.Account);
        return user;
    }

    /// <inheritdoc/>
    public async Task<bool> SendLoginCodeAsync(string account, string? captchaToken = null)
    {
        account = SchoolDigests.NormalizeContact(account);
        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        var db = _redis.GetDatabase();

        if (luckyVerify?.UsesEmailCode(VerificationScenes.Login, account) == true)
        {
            await luckyVerify.SendEmailCodeAsync(VerificationScenes.Login, account, captchaToken, account);
            return true;
        }

        // 1. 生成 6 位密码学安全随机验证码
        var isEmail = account.Contains('@');
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        // 2. 存储验证码到 Redis，有效期 5 分钟
        if (enrollments != null)
        {
            await Codes.ThrottleAsync(LegacyCodeStore.Login, account, (5, TimeSpan.FromMinutes(10)));
            await Codes.IssueAsync(LegacyCodeStore.Login, account, new LegacyCode("", account), code, TimeSpan.FromMinutes(5));
        }
        else await db.StringSetAsync(CacheKeys.LoginCode(account), code, TimeSpan.FromMinutes(5));

        // 3. 发送验证码
        if (isEmail)
        {
            var subject = "MarketOurs - 登录验证码";
            var sent = await emailService.SendEmailWithTemplateAsync(account, subject, EmailTemplates.LoginCode,
                new { token = code });
            if (!sent) throw new BusinessException(ErrorCode.EmailSendFailed, "登录验证码发送失败");
            return true;
        }

        try
        {
            var response = await smsService.RequestAsync("sms.message.send", new UniSmsModel()
            {
                To = account,
                Signature = smsConfig.Signature,
                TemplateId = "pub_verif_ttl3",
                TemplateData = new Dictionary<string, object>()
                {
                    ["code"] = code,
                    ["ttl"] = 5
                }
            });

            if (response is not UniResponse { Code: "0" })
            {
                throw new BusinessException(ErrorCode.SmsSendFailed, "登录验证码发送失败");
            }

            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "发送登录验证码失败: {Account}", account);
            throw new BusinessException(ErrorCode.SmsSendFailed, "登录验证码发送失败", innerException: ex);
        }
    }

    /// <inheritdoc/>
    public async Task<TokenDto> LoginByCodeAsync(string account, string code, string deviceType)
    {
        account = SchoolDigests.NormalizeContact(account);
        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        var db = _redis.GetDatabase();

        // 1. 验证验证码
        var valid = luckyVerify?.UsesEmailCode(VerificationScenes.Login, account) == true
            ? await luckyVerify.VerifyEmailCodeAsync(VerificationScenes.Login, account, code, account)
            : enrollments != null
                ? await Codes.ConsumeAsync(LegacyCodeStore.Login, account, code) != null
                : await db.StringGetAsync(CacheKeys.LoginCode(account)) == code;
        if (!valid)
        {
            throw new AuthException(ErrorCode.VerificationCodeInvalid, "验证码无效或已过期");
        }

        if (enrollments != null)
        {
            var proof = account.Contains('@') ? new IdentityProof { VerifiedEmail = account } : new IdentityProof { VerifiedPhone = account };
            var match = await enrollments.MatchAsync(proof);
            var accountId = match.AccountId ?? await EnrollAsync(proof, account.Split('@')[0], Guid.NewGuid().ToString("N"), "",
                Guid.NewGuid().ToString("N"));
            return await sessions!.IssueSchoolAsync(accountId, XauatSchool.Id, deviceType);
        }

        // 2. 获取用户，如果不存在则注册
        var user = await userService.GetByAccountAsync(account);
        if (user == null)
        {
            logger.LogInformation("验证码登录：用户 {Account} 不存在，自动注册", account);
            user = await userService.CreateAsync(new UserCreateDto
            {
                Account = account,
                Password = Guid.NewGuid().ToString("N"), // 随机密码
                Name = account.Split('@')[0], // 默认用户名
                Role = "User"
            });
        }
        else if (!user.IsActive)
        {
            throw new AuthException(ErrorCode.AccountNotActive, "您的账号尚未激活或已被禁用", 403);
        }

        // 3. 清理验证码
        await db.KeyDeleteAsync(CacheKeys.LoginCode(account));

        // 4. 生成 Token
        return await GenerateTokenForUser(user, deviceType);
    }
}
