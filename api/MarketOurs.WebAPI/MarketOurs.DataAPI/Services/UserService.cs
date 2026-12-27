using System.Security.Cryptography;
using System.Text.Json;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services.Accounts;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services;

/// <summary>
/// 用户服务接口，提供用户管理、认证、验证（邮箱/手机）及密码重置等功能
/// </summary>
public interface IUserService
{
    /// <summary>
    /// 获取所有用户 (分页)
    /// </summary>
    /// <param name="params">分页查询参数</param>
    Task<PagedResultDto<UserDto>> GetAllAsync(PaginationParams @params);

    /// <summary>
    /// 搜索用户 (基于关键词)
    /// </summary>
    /// <param name="params">分页查询参数</param>
    Task<PagedResultDto<UserDto>> SearchAsync(PaginationParams @params);

    /// <summary>
    /// 根据 ID 获取用户详情
    /// </summary>
    /// <param name="id">id</param>
    Task<UserDto?> GetByIdAsync(string id);

    /// <summary>
    /// 账号在当前学校的成员 ID
    /// </summary>
    Task<string?> GetMemberIdAsync(string accountId);

    /// <summary>
    /// 根据 ID 获取公开用户资料
    /// </summary>
    /// <param name="id">id</param>
    Task<PublicUserProfileDto?> GetPublicProfileByIdAsync(string id);

    /// <summary>
    /// 根据 邮箱或手机号 获取用户详情
    /// </summary>
    /// <param name="account">邮箱或手机号</param>
    Task<UserDto?> GetByAccountAsync(string account);

    /// <summary>
    /// 根据 第三方平台 ID 获取用户详情
    /// </summary>
    Task<UserDto?> GetByThirdPartyIdAsync(string provider, string providerId);

    /// <summary>
    /// 用户登录验证
    /// </summary>
    /// <param name="account">账号</param>
    /// <param name="password">密码</param>
    /// <returns>用户 DTO，验证失败返回 null</returns>
    Task<UserDto?> LoginAsync(string account, string password);

    /// <summary>
    /// 创建新用户（管理员注册或第三方平台注册）
    /// </summary>
    Task<UserDto> CreateAsync(UserCreateDto createDto);

    /// <summary>
    /// 更新用户信息
    /// </summary>
    /// <param name="id">ID</param>
    /// <param name="updateDto">更新数据 DTO</param>
    Task<UserDto> UpdateAsync(string id, UserUpdateDto updateDto);

    /// <summary>
    /// 删除用户
    /// </summary>
    /// <param name="id">ID</param>
    Task DeleteAsync(string id);

    /// <summary>
    /// 平台经旧入口建号，账号、成员角色与审计在同一事务内保存
    /// </summary>
    Task<UserDto> CreateByPlatformAsync(UserCreateDto createDto, AdminOperation operation);

    /// <summary>
    /// 平台经旧入口修改账号资料，审计与修改在同一事务内保存
    /// </summary>
    Task<UserDto> UpdateByPlatformAsync(string id, UserUpdateDto updateDto, AdminOperation operation);

    /// <summary>
    /// 发送邮箱验证码/令牌
    /// </summary>
    Task<bool> SendVerificationEmailAsync(string userId,
        EmailVerificationPurpose purpose = EmailVerificationPurpose.EmailVerification);

    /// <summary>
    /// 验证邮箱令牌
    /// </summary>
    Task<bool> VerifyEmailAsync(string token);

    /// <summary>
    /// 发送手机验证码
    /// </summary>
    Task<bool> SendPhoneVerificationCodeAsync(string userId);

    /// <summary>
    /// 验证手机验证码
    /// </summary>
    Task<bool> VerifyPhoneCodeAsync(string token);

    /// <summary>
    /// 校验当前登录用户的本次邮箱/手机验证码。
    /// </summary>
    Task<bool> VerifyCurrentUserCodeAsync(string userId, string token, string channel);

    /// <summary>
    /// 清除用户的第三方平台绑定。
    /// </summary>
    Task<UserDto> ClearThirdPartyBindingAsync(string userId, string provider);

    /// <summary>
    /// 忘记密码：发送重置令牌。返回 true 仅表示请求已受理，不代表账号存在或已送达；
    /// 投递失败只记录内部日志，不向匿名调用方暴露。
    /// </summary>
    Task<bool> ForgotPasswordAsync(string account, string? captchaToken = null);

    /// <summary>
    /// 重置密码
    /// </summary>
    Task<bool> ResetPasswordAsync(string token, string newPassword, string? account = null);

    /// <summary>
    /// 更新用户的推送 Token (用于移动端推送)
    /// </summary>
    Task<bool> UpdatePushTokenAsync(string userId, string? provider, string token);

    /// <summary>
    /// 修改密码
    /// </summary>
    Task<bool> ChangePasswordAsync(string userId, string oldPassword, string newPassword);

    /// <summary>
    /// 管理员重置用户密码 (不需要旧密码)
    /// </summary>
    /// <param name="userId">目标用户 ID</param>
    /// <param name="newPassword">新密码</param>
    Task<bool> AdminResetPasswordAsync(string userId, string newPassword);
}

public enum EmailVerificationPurpose
{
    EmailVerification,
    ThirdPartyUnbind
}

public class UserService(
    IUserRepo userRepo,
    IEmailService emailService,
    ISmsService smsService,
    SmsConfig smsConfig,
    IEnumerable<IConnectionMultiplexer> redisEnumerable,
    ILogger<UserService> logger,
    LuckyVerifyClient? luckyVerify = null,
    MarketOurs.Data.Schools.IAccountStore? accounts = null) : IUserService
{
    private readonly IConnectionMultiplexer? _redis = redisEnumerable.FirstOrDefault();

    private LegacyCodeStore Codes => new(_redis ?? throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用"));

    private sealed record VerificationTokenPayload(string UserId, string Channel);

    /// <inheritdoc/>
    public async Task<PagedResultDto<UserDto>> GetAllAsync(PaginationParams @params)
    {
        var totalCountTask = userRepo.CountAsync();
        var usersTask = userRepo.GetAllAsync(@params.PageIndex, @params.PageSize);
        await Task.WhenAll(totalCountTask, usersTask);
        var totalCount = totalCountTask.Result;
        var users = usersTask.Result;
        return PagedResultDto<UserDto>.Success(await MapForSchoolAsync(users), totalCount, @params.PageIndex,
            @params.PageSize);
    }

    /// <inheritdoc/>
    public async Task<PagedResultDto<UserDto>> SearchAsync(PaginationParams @params)
    {
        if (string.IsNullOrWhiteSpace(@params.Keyword))
            return PagedResultDto<UserDto>.Success([], 0, @params.PageIndex, @params.PageSize);

        var totalCountTask = userRepo.SearchCountAsync(@params.Keyword);
        var usersTask = userRepo.SearchAsync(@params.Keyword, @params.PageIndex, @params.PageSize);
        await Task.WhenAll(totalCountTask, usersTask);
        var totalCount = totalCountTask.Result;
        var users = usersTask.Result;
        return PagedResultDto<UserDto>.Success(await MapForSchoolAsync(users), totalCount, @params.PageIndex,
            @params.PageSize);
    }

    /// <inheritdoc/>
    public async Task<UserDto?> GetByIdAsync(string id)
    {
        var user = await userRepo.GetByIdAsync(id);
        return user != null ? MapToDto(user, id) : null;
    }

    /// <inheritdoc/>
    public async Task<string?> GetMemberIdAsync(string accountId) =>
        (await userRepo.GetMemberIdsAsync([accountId])).GetValueOrDefault(accountId);

    /// <inheritdoc/>
    public async Task<PublicUserProfileDto?> GetPublicProfileByIdAsync(string id)
    {
        return await userRepo.GetPublicProfileByIdAsync(id);
    }

    /// <inheritdoc/>
    public async Task<UserDto?> GetByAccountAsync(string account)
    {
        var user = await userRepo.GetByAccountAsync(account);
        return user != null ? (await MapForSchoolAsync([user]))[0] : null;
    }

    /// <inheritdoc/>
    public async Task<UserDto?> GetByThirdPartyIdAsync(string provider, string providerId)
    {
        var user = await userRepo.GetByThirdPartyIdAsync(provider, providerId);
        return user != null ? (await MapForSchoolAsync([user]))[0] : null;
    }

    /// <inheritdoc/>
    public async Task<UserDto?> LoginAsync(string account, string password)
    {
        var user = await userRepo.GetByAccountAsync(account);
        if (user == null || !DataTool.IsOk(password, user.Password)) return null;

        // 只有激活的用户可以登录
        if (!user.IsActive)
        {
            throw new AuthException(ErrorCode.AccountNotActive, "您的账号尚未激活或已被禁用，请先完成验证", 403);
        }

        return (await MapForSchoolAsync([user]))[0];
    }

    /// <inheritdoc/>
    public async Task<UserDto> CreateAsync(UserCreateDto createDto)
    {
        if (accounts != null)
        {
            createDto.Account = MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(createDto.Account);
            if (await accounts.IsContactTakenAsync(createDto.Account, null)) throw new BusinessException(ErrorCode.AccountAlreadyExists, "该账号已被注册", 409, null);
        }

        var user = NewUser(createDto);
        await userRepo.CreateAsync(user);

        return MapToDto(user);
    }

    /// <inheritdoc/>
    public async Task<UserDto> CreateByPlatformAsync(UserCreateDto createDto, AdminOperation operation)
    {
        createDto.Account = MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(createDto.Account);
        var user = NewUser(createDto);
        user.Id = user.GetHashKey();
        await accounts!.CreateLegacyAsync(operation.ActorAccountId, user, operation.Reason, operation.RequestId);
        return MapToDto(user);
    }

    private static UserModel NewUser(UserCreateDto createDto)
    {
        var isEmail = createDto.Account.Contains('@');
        return new UserModel
        {
            Email = isEmail ? createDto.Account : string.Empty,
            Phone = !isEmail ? createDto.Account : string.Empty,
            Password = createDto.Password.StringToHash(),
            Name = createDto.Name,
            Avatar = createDto.Avatar,
            Role = createDto.Role,
            CreatedAt = DateTime.UtcNow,
            LastLoginAt = DateTime.UtcNow,
            IsActive = true, // 创建时激活，不需要强制验证
            IsEmailVerified = false,
            IsPhoneVerified = false
        };
    }

    /// <summary>签发可授予联系方式归属的验证码：每个账号与渠道只有最近一次有效，每分钟一次、每天十次。</summary>
    private async Task IssueVerificationAsync(UserModel user, string channel, string contact, string code, TimeSpan lifetime)
    {
        await Codes.ThrottleAsync(LegacyCodeStore.Verify(channel), user.Id, (1, TimeSpan.FromMinutes(1)), (10, TimeSpan.FromDays(1)));
        await Codes.IssueAsync(LegacyCodeStore.Verify(channel), user.Id, new LegacyCode(user.Id, MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(contact)), code, lifetime);
    }

    /// <summary>验证码证明的是签发时的账号与联系方式；此后联系方式已变更的不写入。</summary>
    private async Task ApplyVerificationAsync(LegacyCode? proof)
    {
        if (proof == null || !await accounts!.SetVerifiedContactAsync(proof.AccountId, proof.Contact, null, onlyIfCurrent: true))
            throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");
    }

    /// <inheritdoc/>
    public async Task<bool> SendVerificationEmailAsync(string userId,
        EmailVerificationPurpose purpose = EmailVerificationPurpose.EmailVerification)
    {
        var user = await userRepo.GetByIdAsync(userId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
        if (string.IsNullOrEmpty(user.Email)) throw new BusinessException(ErrorCode.ParameterEmpty, "用户未绑定邮箱");

        // 生成 6 位密码学安全随机验证码
        var token = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var (subject, template, ttl) = purpose switch
        {
            EmailVerificationPurpose.ThirdPartyUnbind => (
                "MarketOurs - 解绑第三方账号验证码",
                EmailTemplates.ThirdPartyUnbindCode,
                TimeSpan.FromMinutes(15)),
            _ => (
                "欢迎加入 MarketOurs - 邮箱验证",
                EmailTemplates.EmailVerification,
                TimeSpan.FromHours(24))
        };

        if (accounts != null)
        {
            await IssueVerificationAsync(user, "email", user.Email, token, ttl);
        }
        else if (_redis != null)
        {
            var db = _redis.GetDatabase();
            await db.StringSetAsync(CacheKeys.VerificationToken(token), BuildVerificationPayload(userId, "email"),
                ttl);
        }
        else
        {
            logger.LogWarning("Redis 服务未找到，验证码无法存储。用户: {UserId}", userId);
            throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        }

        var sent = await emailService.SendEmailWithTemplateAsync(user.Email, subject, template,
            new { token });
        if (!sent) throw new BusinessException(ErrorCode.ExternalServiceFailed, "邮箱验证码发送失败");
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> VerifyEmailAsync(string token)
    {
        if (accounts != null)
        {
            await ApplyVerificationAsync(await Codes.ConsumeAnonymousAsync(LegacyCodeStore.Verify("email"), token));
            return true;
        }

        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");

        var db = _redis.GetDatabase();
        var payload = await ReadVerificationPayloadAsync(db, token);

        if (payload == null ||
            (!string.Equals(payload.Channel, "email", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(payload.Channel, "legacy", StringComparison.OrdinalIgnoreCase)))
            throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");

        var user = await userRepo.GetByIdAsync(payload.UserId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        // 只确认联系方式。停用账号只能由平台恢复，不能凭验证码自行激活。
        user.IsEmailVerified = true;
        await userRepo.UpdateAsync(user);

        await db.KeyDeleteAsync(CacheKeys.VerificationToken(token));

        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> SendPhoneVerificationCodeAsync(string userId)
    {
        var user = await userRepo.GetByIdAsync(userId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
        if (string.IsNullOrEmpty(user.Phone)) throw new BusinessException(ErrorCode.ParameterEmpty, "用户未绑定手机号");

        // 生成 6 位密码学安全随机验证码
        var token = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        if (accounts != null)
        {
            await IssueVerificationAsync(user, "phone", user.Phone, token, TimeSpan.FromMinutes(15));
        }
        else if (_redis != null)
        {
            var db = _redis.GetDatabase();
            await db.StringSetAsync(CacheKeys.VerificationToken(token), BuildVerificationPayload(userId, "phone"),
                TimeSpan.FromMinutes(15));
        }
        else
        {
            logger.LogWarning("Redis 服务未找到，验证码无法存储。用户: {UserId}", userId);
            throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        }

        try
        {
            // 发送短信验证码
            var response = await smsService.RequestAsync("sms.message.send", new UniSmsModel()
            {
                To = user.Phone,
                Signature = smsConfig.Signature,
                TemplateId = "pub_verif_ttl3",
                TemplateData = new Dictionary<string, object>()
                {
                    ["code"] = token,
                    ["ttl"] = 15
                }
            });

            if (response is UniResponse { Code: "0" })
            {
                logger.LogInformation("Successfully sent verification code to phone {Phone}", user.Phone);
                return true;
            }

            logger.LogWarning("Failed to send verification code to phone {Phone}", user.Phone);
            throw new BusinessException(ErrorCode.ExternalServiceFailed, "短信验证码发送失败");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "发送手机验证码异常: {Phone}", user.Phone);
            throw new BusinessException(ErrorCode.ExternalServiceFailed, "短信验证码发送失败", innerException: ex);
        }
    }

    /// <inheritdoc/>
    public async Task<bool> VerifyPhoneCodeAsync(string token)
    {
        if (accounts != null)
        {
            await ApplyVerificationAsync(await Codes.ConsumeAnonymousAsync(LegacyCodeStore.Verify("phone"), token));
            return true;
        }

        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");

        var db = _redis.GetDatabase();
        var payload = await ReadVerificationPayloadAsync(db, token);

        if (payload == null ||
            (!string.Equals(payload.Channel, "phone", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(payload.Channel, "legacy", StringComparison.OrdinalIgnoreCase)))
            throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");

        var user = await userRepo.GetByIdAsync(payload.UserId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        user.IsPhoneVerified = true;
        await userRepo.UpdateAsync(user);

        await db.KeyDeleteAsync(CacheKeys.VerificationToken(token));

        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> VerifyCurrentUserCodeAsync(string userId, string token, string channel)
    {
        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");

        var normalizedChannel = NormalizeVerificationChannel(channel);
        if (accounts != null)
        {
            var current = await userRepo.GetByIdAsync(userId) ?? throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
            await ApplyVerificationAsync(await Codes.ConsumeAsync(LegacyCodeStore.Verify(normalizedChannel), current.Id, token));
            return true;
        }

        var db = _redis.GetDatabase();
        var payload = await ReadVerificationPayloadAsync(db, token);

        if (payload == null ||
            !string.Equals(payload.UserId, userId, StringComparison.Ordinal) ||
            !string.Equals(payload.Channel, normalizedChannel, StringComparison.OrdinalIgnoreCase))
        {
            throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");
        }

        var user = await userRepo.GetByIdAsync(userId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        if (normalizedChannel == "email") user.IsEmailVerified = true;
        else user.IsPhoneVerified = true;
        await userRepo.UpdateAsync(user);
        await db.KeyDeleteAsync(CacheKeys.VerificationToken(token));

        return true;
    }

    /// <inheritdoc/>
    public async Task<UserDto> ClearThirdPartyBindingAsync(string userId, string provider)
    {
        var user = await userRepo.GetByIdAsync(userId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        switch (provider?.ToLowerInvariant())
        {
            case "github":
                EnsureBound(user.GithubId);
                user.GithubId = null;
                break;
            case "google":
                EnsureBound(user.GoogleId);
                user.GoogleId = null;
                break;
            case "weixin":
                EnsureBound(user.WeixinId);
                user.WeixinId = null;
                break;
            case "ours":
                EnsureBound(user.OursId);
                user.OursId = null;
                break;
            default:
                throw new BusinessException(ErrorCode.ParameterFormatError, "不支持的第三方平台");
        }

        await userRepo.UpdateAsync(user);
        return MapToDto(user, userId);

        static void EnsureBound(string? providerId)
        {
            if (string.IsNullOrWhiteSpace(providerId))
            {
                throw new BusinessException(ErrorCode.InvalidStatusForOperation, "该第三方账号尚未绑定");
            }
        }
    }

    /// <inheritdoc/>
    public async Task<bool> ForgotPasswordAsync(string account, string? captchaToken = null)
    {
        // Anonymous recovery must not disclose whether the supplied account exists. Everything that
        // can fail publicly (storage, proof, gate) runs before the lookup; later failures can only
        // happen for a real recipient, so they are logged and the request is reported as accepted.
        if (_redis == null)
        {
            logger.LogWarning("Redis 服务未找到，重置码无法存储");
            throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");
        }

        var usesLuckyVerify = luckyVerify?.UsesEmailCode(VerificationScenes.PasswordReset, account) == true;
        if (usesLuckyVerify)
            await luckyVerify!.AcceptAnonymousRecoveryAsync(VerificationScenes.PasswordReset, account, captchaToken);

        var contact = MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(account);
        // 在查找账号之前限制，结果与账号是否存在无关。
        if (accounts != null && !usesLuckyVerify) await Codes.ThrottleAsync(LegacyCodeStore.Reset, contact, (5, TimeSpan.FromMinutes(10)));

        var user = await userRepo.GetByAccountAsync(account);
        if (user == null ||
            (string.IsNullOrEmpty(user.Email) || !account.Contains('@')) && string.IsNullOrEmpty(user.Phone))
            return true;

        if (usesLuckyVerify)
        {
            try
            {
                await luckyVerify!.SendAcceptedRecoveryCodeAsync(
                    VerificationScenes.PasswordReset, user.Email, captchaToken!, user.Id);
            }
            catch (Exception ex)
            {
                var failure = ex as BusinessException;
                LogRecoveryDeliveryFailure("lucky_verify", failure?.HttpStatusCode,
                    failure?.ErrorCode ?? ErrorCode.EmailSendFailed, ex.GetType().Name);
            }

            return true;
        }

        var token = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        try
        {
            if (accounts != null)
                await Codes.IssueAsync(LegacyCodeStore.Reset, contact, new LegacyCode(user.Id, contact, user.SessionVersion), token, TimeSpan.FromHours(1));
            else
                await _redis.GetDatabase().StringSetAsync(CacheKeys.ResetToken(token), user.Id, TimeSpan.FromHours(1));
        }
        catch (Exception ex)
        {
            // Fail closed: never deliver a code that was not stored.
            LogRecoveryDeliveryFailure("storage", null, ErrorCode.CacheOperationFailed, ex.GetType().Name);
            return true;
        }

        if (!string.IsNullOrEmpty(user.Email) && account.Contains('@'))
        {
            var subject = "MarketOurs - 重置密码";
            try
            {
                if (!await emailService.SendEmailWithTemplateAsync(user.Email, subject, EmailTemplates.PasswordReset,
                        new { name = user.Name, token }))
                    LogRecoveryDeliveryFailure("email", null, ErrorCode.EmailSendFailed, null);
            }
            catch (Exception ex)
            {
                LogRecoveryDeliveryFailure("email", null, ErrorCode.EmailSendFailed, ex.GetType().Name);
            }

            return true;
        }

        if (!string.IsNullOrEmpty(user.Phone))
        {
            try
            {
                // 发送短信重置码
                var response = await smsService.RequestAsync("sms.message.send", new UniSmsModel()
                {
                    To = user.Phone,
                    Signature = smsConfig.Signature,
                    TemplateId = "pub_verif_ttl3",
                    TemplateData = new Dictionary<string, object>()
                    {
                        ["code"] = token,
                        ["ttl"] = 15
                    }
                });
                if (response is not UniResponse { Code: "0" })
                    LogRecoveryDeliveryFailure("sms", null, ErrorCode.SmsSendFailed, null);
            }
            catch (Exception ex)
            {
                LogRecoveryDeliveryFailure("sms", null, ErrorCode.SmsSendFailed, ex.GetType().Name);
            }

            return true;
        }

        throw new BusinessException(ErrorCode.OperationFailed, "该账号无法接收重置验证码");
    }

    // 异常文本可能含收件人或供应商数据，因此只记录类型和代码，不记录账号、用户 ID 或异常对象。
    private void LogRecoveryDeliveryFailure(string channel, int? status, int errorCode, string? errorType) =>
        logger.LogError(
            "Password recovery delivery failed. Channel: {Channel}, Status: {Status}, ErrorCode: {ErrorCode}, ErrorType: {ErrorType}",
            channel, status, errorCode, errorType);

    /// <inheritdoc/>
    public async Task<bool> ResetPasswordAsync(string token, string newPassword, string? account = null)
    {
        if (luckyVerify?.UsesEmailCode(VerificationScenes.PasswordReset, account) == true)
        {
            var emailUser = await userRepo.GetByAccountAsync(account!);
            if (emailUser == null ||
                !await luckyVerify.VerifyEmailCodeAsync(VerificationScenes.PasswordReset, emailUser.Email, token, emailUser.Id))
                throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");

            if (accounts != null)
            {
                await RecoverAsync(new LegacyCode(emailUser.Id, account!, emailUser.SessionVersion), newPassword);
                return true;
            }

            emailUser.Password = newPassword.StringToHash();
            await userRepo.UpdateAsync(emailUser);
            return true;
        }

        if (accounts != null)
        {
            // 旧客户端可能不提交账号：按匿名链接的限制处理。
            await RecoverAsync(string.IsNullOrWhiteSpace(account)
                ? await Codes.ConsumeAnonymousAsync(LegacyCodeStore.Reset, token)
                : await Codes.ConsumeAsync(LegacyCodeStore.Reset, MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(account), token), newPassword);
            return true;
        }

        if (_redis == null) throw new BusinessException(ErrorCode.CacheOperationFailed, "Redis 服务不可用");

        var db = _redis.GetDatabase();
        var userId = await db.StringGetAsync(CacheKeys.ResetToken(token));

        if (!userId.HasValue) throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");

        var user = await userRepo.GetByIdAsync(userId.ToString()) ?? await userRepo.GetByAccountIdAsync(userId.ToString());
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
        if (!string.IsNullOrEmpty(account) && MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(account) is var submitted &&
            submitted != MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(user.Email) && submitted != MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(user.Phone))
            throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");

        // 先销毁再改密：并发使用同一凭证时只有一个请求能够删除成功。
        if (!await db.KeyDeleteAsync(CacheKeys.ResetToken(token)))
            throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");
        user.Password = newPassword.StringToHash();
        await userRepo.UpdateAsync(user);

        return true;
    }

    private async Task RecoverAsync(LegacyCode? proof, string newPassword)
    {
        if (proof == null || !await accounts!.RecoverAsync(proof.Contact, proof.AccountId, proof.AccountVersion, newPassword.StringToHash(), null))
            throw new AuthException(ErrorCode.InvalidToken, "验证码无效或已过期");
    }

    /// <inheritdoc/>
    public async Task<bool> UpdatePushTokenAsync(string userId, string? provider, string token)
    {
        var user = await userRepo.GetByIdAsync(userId) ?? throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
        var normalizedProvider = NormalizePushProvider(provider, token);
        user.PushProvider = normalizedProvider;
        user.PushToken = string.IsNullOrWhiteSpace(token) ? string.Empty : token.Trim();
        await userRepo.UpdateAsync(user);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> ChangePasswordAsync(string userId, string oldPassword, string newPassword)
    {
        var user = await userRepo.GetByIdAsync(userId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
        if (!DataTool.IsOk(oldPassword, user.Password))
            throw new ValidationException(ErrorCode.PasswordMismatch, "旧密码错误");

        user.Password = newPassword.StringToHash();
        await userRepo.UpdateAsync(user);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> AdminResetPasswordAsync(string userId, string newPassword)
    {
        var user = await userRepo.GetByIdAsync(userId)
                   ?? throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        user.Password = newPassword.StringToHash();
        await userRepo.UpdateAsync(user);
        return true;
    }

    /// <inheritdoc/>
    public Task<UserDto> UpdateAsync(string id, UserUpdateDto updateDto) => UpdateAsync(id, updateDto, null);

    /// <inheritdoc/>
    public Task<UserDto> UpdateByPlatformAsync(string id, UserUpdateDto updateDto, AdminOperation operation) => UpdateAsync(id, updateDto, operation);

    private async Task<UserDto> UpdateAsync(string id, UserUpdateDto updateDto, AdminOperation? operation)
    {
        var user = await userRepo.GetByIdAsync(id);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        if (!string.IsNullOrEmpty(updateDto.Name))
            user.Name = updateDto.Name;

        if (!string.IsNullOrEmpty(updateDto.Avatar))
            user.Avatar = updateDto.Avatar;

        user.Info = updateDto.Info;

        if (accounts != null)
        {
            // 联系方式在平台内唯一，且须先用验证码证明才能更换；此接口只接受与现值相同的写法。
            await RequireSameContactAsync(user.Id, user.Email, updateDto.Email, ErrorCode.EmailAlreadyRegistered);
            await RequireSameContactAsync(user.Id, user.Phone, updateDto.Phone, ErrorCode.AccountAlreadyExists);
            (updateDto.Email, updateDto.Phone) = (null, null);
        }

        // 如果修改了邮箱或手机号，校验唯一性并标记为未验证
        if (updateDto.Email != null && updateDto.Email != user.Email)
        {
            if (!string.IsNullOrWhiteSpace(updateDto.Email))
            {
                var existing = await userRepo.GetByAccountAsync(updateDto.Email);
                if (existing != null && existing.Id != user.Id)
                {
                    throw new BusinessException(ErrorCode.EmailAlreadyRegistered, "该邮箱已被其他账号使用", 409, null);
                }
            }
            user.Email = updateDto.Email;
            user.IsEmailVerified = false;
        }

        if (updateDto.Phone != null && updateDto.Phone != user.Phone)
        {
            if (!string.IsNullOrWhiteSpace(updateDto.Phone))
            {
                var existing = await userRepo.GetByAccountAsync(updateDto.Phone);
                if (existing != null && existing.Id != user.Id)
                {
                    throw new BusinessException(ErrorCode.AccountAlreadyExists, "该手机号已被其他账号使用", 409, null);
                }
            }
            user.Phone = updateDto.Phone;
            user.IsPhoneVerified = false;
        }

        if (updateDto.GithubId != null) user.GithubId = updateDto.GithubId;
        if (updateDto.GoogleId != null) user.GoogleId = updateDto.GoogleId;
        if (updateDto.WeixinId != null) user.WeixinId = updateDto.WeixinId;
        if (updateDto.OursId != null) user.OursId = updateDto.OursId;

        if (operation == null) await userRepo.UpdateAsync(user);
        else await userRepo.UpdateByPlatformAsync(user, operation);
        return MapToDto(user, id);
    }

    private async Task RequireSameContactAsync(string accountId, string current, string? requested, int takenCode)
    {
        // 读取资料时联系方式已脱敏，旧客户端会原样回传。
        if (requested == null || requested.Contains("****")) return;
        var value = MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(requested);
        if (value == MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(current)) return;
        if (await accounts!.IsContactTakenAsync(value, accountId)) throw new BusinessException(takenCode, "该联系方式已被其他账号使用", 409, null);
        throw new BusinessException(ErrorCode.PreconditionNotMet, "更换联系方式须先验证新的邮箱或手机号", 409, null);
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(string id)
    {
        await userRepo.DeleteAsync(id);
    }

    /// <summary>旧客户端以同一 userId 表示登录用户与作者，因此对外 Id 使用当前学校的成员 ID。</summary>
    private async Task<List<UserDto>> MapForSchoolAsync(IReadOnlyCollection<UserModel> users)
    {
        if (users.Count == 0) return [];
        var members = await userRepo.GetMemberIdsAsync(users.Select(u => u.Id).ToList());
        return users.Select(u => MapToDto(u, members?.GetValueOrDefault(u.Id))).ToList();
    }

    public static UserDto MapToDto(UserModel user) => MapToDto(user, null);

    private static UserDto MapToDto(UserModel user, string? memberId)
    {
        return new UserDto
        {
            Id = memberId ?? user.Id,
            AccountId = user.Id,
            SessionVersion = user.SessionVersion,
            Email = user.Email,
            Phone = user.Phone,
            Name = user.Name,
            Role = user.Role,
            Avatar = user.Avatar,
            Info = user.Info,
            CreatedAt = user.CreatedAt,
            LastLoginAt = user.LastLoginAt,
            IsActive = user.IsActive,
            IsEmailVerified = user.IsEmailVerified,
            IsPhoneVerified = user.IsPhoneVerified,
            PushSettings = user.PushSettings,
            PushProvider = user.PushProvider,
            GithubId = user.GithubId,
            GoogleId = user.GoogleId,
            WeixinId = user.WeixinId,
            OursId = user.OursId
        };
    }

    private static string? NormalizePushProvider(string? provider, string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(provider))
        {
            throw new ValidationException(ErrorCode.ParameterFormatError, "推送 Provider 不能为空");
        }

        var normalized = provider.Trim().ToLowerInvariant();
        return normalized switch
        {
            "jpush" => normalized,
            "firebase" => normalized,
            _ => throw new ValidationException(ErrorCode.ParameterFormatError, "不支持的推送 Provider")
        };
    }

    public static PublicUserProfileDto MapToPublicProfileDto(UserModel user)
    {
        return new PublicUserProfileDto
        {
            Id = user.Id,
            Name = user.Name,
            Role = user.Role,
            Avatar = user.Avatar,
            Info = user.Info,
            CreatedAt = user.CreatedAt
        };
    }

    private static string BuildVerificationPayload(string userId, string channel)
    {
        return JsonSerializer.Serialize(new VerificationTokenPayload(userId, channel));
    }

    private static async Task<VerificationTokenPayload?> ReadVerificationPayloadAsync(IDatabase db, string token)
    {
        var value = await db.StringGetAsync(CacheKeys.VerificationToken(token));
        if (!value.HasValue) return null;

        var raw = value.ToString();
        if (string.IsNullOrWhiteSpace(raw)) return null;

        if (!raw.TrimStart().StartsWith('{'))
        {
            return new VerificationTokenPayload(raw, "legacy");
        }

        try
        {
            return JsonSerializer.Deserialize<VerificationTokenPayload>(raw);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string NormalizeVerificationChannel(string channel)
    {
        return channel?.ToLowerInvariant() switch
        {
            "email" => "email",
            "phone" => "phone",
            _ => throw new BusinessException(ErrorCode.ParameterFormatError, "不支持的验证方式")
        };
    }
}
