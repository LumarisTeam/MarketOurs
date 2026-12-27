using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Authentication;

namespace MarketOurs.WebAPI.Controllers;

/// <summary>
/// 认证控制器，处理用户登录、注册、令牌刷新、第三方 OAuth 登录及账户验证逻辑
/// </summary>
[ApiController]
[Route("[controller]")]
public class AuthController(ILoginService loginService, IUserService userService, ICaptchaService captchaService,
    LuckyVerifyClient luckyVerify, ILogger<AuthController> logger, ExternalOAuthConfig? externalOAuthConfig = null,
    IOAuthStateStore? oauthStates = null, ISessionService? sessions = null)
    : ControllerBase
{
    /// <summary>
    /// 标准账号密码登录
    /// </summary>
    /// <param name="request">包含账号、密码和设备类型的登录请求</param>
    /// <returns>包含双 Token 的成功结果</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<TokenDto>>> Login([FromBody] LoginRequest request)
    {
        logger.LogInformation("用户尝试登录: {Account}", request.Account);
        var token = await loginService.Login(request.Account, request.Password, request.DeviceType);
        return ApiResponse<TokenDto>.Success(token, "登录成功");
    }

    /// <summary>
    /// 发送登录验证码 (免密码登录)
    /// </summary>
    /// <param name="request">包含账号的请求对象</param>
    [HttpPost("send-login-code")]
    [AllowAnonymous]
    public async Task<ApiResponse> SendLoginCode([FromBody] SendCodeRequest request)
    {
        if (!luckyVerify.UsesEmailCode(VerificationScenes.Login, request.Account))
            await ValidateCaptchaAsync(request.CaptchaToken);
        logger.LogInformation("用户请求登录验证码: {Account}", request.Account);
        await loginService.SendLoginCodeAsync(request.Account, request.CaptchaToken);
        return ApiResponse.Success("验证码已发送");
    }

    /// <summary>
    /// 使用验证码登录 (免密码登录)
    /// </summary>
    /// <param name="request">包含账号、验证码和设备类型的请求对象</param>
    [HttpPost("login-by-code")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<TokenDto>>> LoginByCode([FromBody] LoginByCodeRequest request)
    {
        logger.LogInformation("用户通过验证码尝试登录: {Account}", request.Account);
        var token = await loginService.LoginByCodeAsync(request.Account, request.Code, request.DeviceType);
        return ApiResponse<TokenDto>.Success(token, "登录成功");
    }

    /// <summary>
    /// 用户注册：第一步，提交信息获取注册令牌
    /// </summary>
    /// <param name="request">用户注册请求对象</param>
    /// <returns>注册令牌</returns>
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ApiResponse<string>> Register([FromBody] UserCreateDto request)
    {
        // 强制固定普通用户角色，防止客户端篡改 Role 提权为 Admin
        request.Role = "User";
        logger.LogInformation("新用户发起注册: {Account}", request.Account);
        var regToken = await loginService.RegisterUserAsync(request);
        return ApiResponse<string>.Success(regToken, "请继续进行验证码验证");
    }

    /// <summary>
    /// 用户注册：第二步，发送验证码
    /// </summary>
    /// <param name="regToken">注册令牌</param>
    [HttpPost("send-registration-code")]
    [AllowAnonymous]
    public async Task<ApiResponse> SendRegistrationCode(
        [FromQuery] string? regToken, [FromQuery] string? captchaToken,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SendRegistrationCodeRequest? request)
    {
        regToken = request?.RegToken ?? regToken;
        captchaToken = request?.CaptchaToken ?? captchaToken;
        if (string.IsNullOrWhiteSpace(regToken))
            throw new BusinessException(ErrorCode.ParameterEmpty, "注册令牌不能为空");

        LuckyVerifyClient.RequireCaptcha(captchaToken);
        await loginService.SendRegistrationCodeAsync(regToken, captchaToken);
        return ApiResponse.Success("验证码已发送");
    }

    /// <summary>
    /// 用户注册：第三步，验证并完成注册
    /// </summary>
    [HttpPost("verify-registration")]
    [AllowAnonymous]
    public async Task<ApiResponse<UserDto>> VerifyRegistration([FromBody] VerifyRegistrationRequest request)
    {
        var user = await loginService.VerifyAndRegisterAsync(request.RegistrationToken, request.Code);
        return ApiResponse<UserDto>.Success(user, "注册成功");
    }

    /// <summary>
    /// 使用刷新令牌获取新的访问令牌
    /// </summary>
    /// <param name="request">包含刷新令牌的请求对象</param>
    /// <returns>新签发的令牌对</returns>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ApiResponse<TokenDto>> Refresh([FromBody] RefreshRequest request)
    {
        logger.LogInformation("刷新令牌, 设备类型: {DeviceType}", request.DeviceType);
        var token = await loginService.Login(request.RefreshToken, request.DeviceType);
        return ApiResponse<TokenDto>.Success(token, "刷新成功");
    }

    /// <summary>
    /// 注销当前会话 (需要登录)
    /// </summary>
    /// <param name="deviceType">设备类型 (Web/Mobile)</param>
    /// <returns>操作结果描述</returns>
    [HttpPost("logout")]
    [Authorize]
    public async Task<ApiResponse> Logout([FromQuery] string deviceType = "Web")
    {
        var userId = this.GetRequiredUserId();
        logger.LogInformation("用户注销: {UserId}, 设备类型: {DeviceType}", userId, deviceType);
        if (User.FindFirstValue(SessionClaims.SessionId) is { } sessionId)
        {
            await loginService.LogoutSessionAsync(sessionId);
            return ApiResponse.Success("注销成功");
        }

        var result = await loginService.Logout(userId, deviceType);
        if (!result) throw new BusinessException(ErrorCode.OperationFailed, "注销失败");
        return ApiResponse.Success("注销成功");
    }

    /// <summary>
    /// 获取当前已登录用户的详细信息
    /// </summary>
    /// <returns>当前用户信息</returns>
    [HttpGet("info")]
    [Authorize]
    public async Task<ApiResponse<UserDto>> GetUserInfo()
    {
        var userId = this.GetRequiredUserId();

        var user = await userService.GetByIdAsync(userId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        return ApiResponse<UserDto>.Success(user, "获取用户信息成功");
    }

    /// <summary>
    /// 验证邮箱激活令牌
    /// </summary>
    /// <param name="token">注册时需要的验证内容</param>
    /// <param name="code">邮件中的验证令牌</param>
    /// <returns>验证结果描述</returns>
    [HttpGet("verify-email")]
    [AllowAnonymous]
    public async Task<ApiResponse> VerifyEmail([FromQuery] string token, string code)
    {
        // 带会话时只核对本人的验证码；匿名旧链接按验证码查找，次数限制更严。
        if (this.GetOptionalUserId() is { } userId) await userService.VerifyCurrentUserCodeAsync(userId, code, "email");
        else await userService.VerifyEmailAsync(code);
        return ApiResponse.Success("邮箱验证成功，账号已激活");
    }

    /// <summary>
    /// 验证手机激活码
    /// </summary>
    /// <param name="token">注册时需要的验证内容</param>
    /// <param name="code">邮件中的验证令牌</param>
    /// <returns>验证结果描述</returns>
    [HttpPost("verify-phone")]
    [AllowAnonymous]
    public async Task<ApiResponse> VerifyPhone([FromQuery] string token, string code)
    {
        if (this.GetOptionalUserId() is { } userId) await userService.VerifyCurrentUserCodeAsync(userId, code, "phone");
        else await userService.VerifyPhoneCodeAsync(code);
        return ApiResponse.Success("手机号验证成功，账号已激活");
    }

    /// <summary>
    /// 忘记密码：根据账号发送重置验证码
    /// </summary>
    /// <param name="request">包含账号的请求对象</param>
    /// <returns>操作结果描述</returns>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<ApiResponse> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        if (!luckyVerify.UsesEmailCode(VerificationScenes.PasswordReset, request.Account))
            await ValidateCaptchaAsync(request.CaptchaToken);
        await userService.ForgotPasswordAsync(request.Account, request.CaptchaToken);
        return ApiResponse.Success("如果该账号可接收重置验证码，请查收邮件或短信");
    }

    /// <summary>
    /// 重置密码：根据重置令牌设置新密码
    /// </summary>
    /// <param name="request">包含令牌和新密码的请求对象</param>
    /// <returns>操作结果描述</returns>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<ApiResponse> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        await userService.ResetPasswordAsync(request.Token, request.NewPassword, request.Account);
        return ApiResponse.Success("密码重置成功，请重新登录");
    }

    /// <summary>
    /// 重新向未激活账户发送验证邮件或短信
    /// </summary>
    /// <param name="request">包含账号的请求对象</param>
    /// <returns>操作结果描述</returns>
    [HttpPost("resend-verification")]
    [AllowAnonymous]
    public async Task<ApiResponse> ResendVerification([FromBody] ForgotPasswordRequest request)
    {
        var user = await userService.GetByAccountAsync(request.Account);
        // Do not disclose account existence, activation state or contact channel.
        if (user is { IsActive: false })
        {
            try
            {
                if (!string.IsNullOrEmpty(user.Email) && request.Account.Contains('@'))
                    await userService.SendVerificationEmailAsync(user.Id);
                else if (!string.IsNullOrEmpty(user.Phone))
                    await userService.SendPhoneVerificationCodeAsync(user.Id);
            }
            catch (BusinessException ex) when (ex.HttpStatusCode == 429)
            {
                // 只有存在的账号会被限频，对外仍给出相同答复。
                logger.LogWarning("Verification resend was throttled");
            }
        }

        return ApiResponse.Success("如果该账号需要激活，请查收验证邮件或短信");
    }

    /// <summary>
    /// 向当前登录用户的邮箱发送验证码
    /// </summary>
    /// <returns>操作结果描述</returns>
    [HttpPost("send-email-code")]
    [Authorize]
    public async Task<ApiResponse> SendEmailCode([FromQuery] string purpose = "verification")
    {
        var userId = this.GetRequiredUserId();
        await userService.SendVerificationEmailAsync(userId, ParseEmailVerificationPurpose(purpose));
        return ApiResponse.Success("验证码已发送至您的邮箱");
    }

    /// <summary>
    /// 向当前登录用户的手机号发送验证码
    /// </summary>
    /// <returns>操作结果描述</returns>
    [HttpPost("send-phone-code")]
    [Authorize]
    public async Task<ApiResponse> SendPhoneCode()
    {
        var userId = this.GetRequiredUserId();
        await userService.SendPhoneVerificationCodeAsync(userId);
        return ApiResponse.Success("验证码已发送至您的手机");
    }

    /// <summary>
    /// 校验当前登录用户的邮箱验证码
    /// </summary>
    /// <param name="request">包含验证码的请求对象</param>
    /// <returns>操作结果描述</returns>
    [HttpPost("verify-email-code")]
    [Authorize]
    public async Task<ApiResponse> VerifyEmailCode([FromBody] VerifyCodeRequest request)
    {
        var userId = this.GetRequiredUserId();
        await userService.VerifyCurrentUserCodeAsync(userId, request.Code, "email");
        return ApiResponse.Success("邮箱验证成功");
    }

    /// <summary>
    /// 解绑第三方账号。必须使用当前登录用户本次收到的邮箱/手机验证码。
    /// </summary>
    [HttpPost("unbind-third-party")]
    [Authorize]
    public async Task<ApiResponse> UnbindThirdParty([FromBody] UnbindThirdPartyRequest request)
    {
        var userId = this.GetRequiredUserId();
        await loginService.UnbindThirdPartyAsync(userId, request.Provider, request.Channel, request.Code);
        return ApiResponse.Success("解绑成功");
    }

    private static EmailVerificationPurpose ParseEmailVerificationPurpose(string purpose)
    {
        return purpose.Trim().ToLowerInvariant() switch
        {
            "unbind-third-party" or "third-party-unbind" => EmailVerificationPurpose.ThirdPartyUnbind,
            "verification" or "email-verification" => EmailVerificationPurpose.EmailVerification,
            _ => throw new BusinessException(ErrorCode.ParameterFormatError, "不支持的邮箱验证码用途")
        };
    }

    private async Task ValidateCaptchaAsync(string? captchaToken)
    {
        LuckyVerifyClient.RequireCaptcha(captchaToken);

        var valid = await captchaService.ValidateCaptchaTokenAsync(captchaToken!);
        if (!valid)
            throw new BusinessException(ErrorCode.VerificationCodeInvalid, "滑块验证已过期，请重新验证");
    }

    /// <summary>
    /// 获取滑块验证码挑战
    /// </summary>
    [HttpGet("captcha-challenge")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ApiResponse<CaptchaChallengeDto>> GetCaptchaChallenge(
        [FromQuery] string? scene, [FromQuery] string? channel)
    {
        var challenge = luckyVerify.UsesCaptcha(scene, channel)
            ? await luckyVerify.GenerateChallengeAsync(scene!)
            : await captchaService.GenerateChallengeAsync();
        return ApiResponse<CaptchaChallengeDto>.Success(challenge, "获取验证挑战成功");
    }

    /// <summary>
    /// 验证滑块位置
    /// </summary>
    [HttpPost("verify-captcha")]
    [AllowAnonymous]
    public async Task<ApiResponse<string>> VerifyCaptcha([FromBody] VerifyCaptchaRequest request)
    {
        var captchaToken = luckyVerify.UsesCaptcha(request.Scene, request.Channel)
            ? await luckyVerify.VerifyChallengeAsync(request.Scene!, request.Token, request.X)
            : await captchaService.VerifyChallengeAsync(request.Token, request.X);
        if (captchaToken == null)
            throw new BusinessException(ErrorCode.VerificationCodeInvalid, "滑块验证失败，请重试");

        return ApiResponse<string>.Success(captchaToken, "验证成功");
    }

    private static bool IsAllowedReturnUrl(string? url) => ExternalAuthFlow.IsAllowedReturnUrl(url);

    /// <summary>
    /// 获取当前后端已启用的第三方登录平台列表（按配置顺序返回）
    /// </summary>
    [HttpGet("external-providers")]
    [AllowAnonymous]
    public async Task<ApiResponse<IReadOnlyList<string>>> GetExternalProviders(
        [FromServices] IAuthenticationSchemeProvider schemeProvider)
    {
        var registeredSchemes = (await schemeProvider.GetAllSchemesAsync())
            .Select(s => s.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var candidateOrder = externalOAuthConfig?.EnabledProviders ?? ExternalAuthProviders.DefaultOrder;
        var providers = candidateOrder
            .Where(registeredSchemes.Contains)
            .ToList();

        return ApiResponse<IReadOnlyList<string>>.Success(providers, "获取第三方登录列表成功");
    }

    /// <summary>
    /// 第三方登录/绑定统一入口
    /// </summary>
    /// <param name="schemeProvider">用于校验提供商名称并查找认证方案的提供商</param>
    /// <param name="provider">登录提供方 (如 GitHub, Google, Weixin, Ours)</param>
    /// <param name="returnUrl">登录成功后的回跳地址</param>
    /// <param name="purpose">用途: login 或 bind</param>
    /// <param name="deviceType">设备类型</param>
    /// <returns>跳转至第三方平台的 Challenge 响应</returns>
    [HttpGet("external-login")]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLogin([FromServices] IAuthenticationSchemeProvider schemeProvider,
        [FromQuery] string provider, [FromQuery] string returnUrl = "/", [FromQuery] string purpose = "login",
        [FromQuery] string deviceType = "Web", [FromQuery] string? codeChallenge = null)
    {
        if (!IsAllowedReturnUrl(returnUrl))
        {
            throw new BusinessException(ErrorCode.ParameterFormatError, "非法的回跳地址", 400, null);
        }

        var canonicalProvider = ExternalAuthProviders.Normalize(provider);
        if (canonicalProvider == null)
        {
            throw new BusinessException(ErrorCode.OAuthProviderNotSupported, $"不支持的第三方登录: {provider}", 400,
                $"provider={provider}");
        }

        if (externalOAuthConfig != null && !externalOAuthConfig.IsEnabled(canonicalProvider))
        {
            throw new BusinessException(ErrorCode.OAuthProviderNotSupported, $"当前未启用该第三方登录: {canonicalProvider}", 400,
                $"provider={provider}");
        }

        var scheme = (await schemeProvider.GetAllSchemesAsync())
            .FirstOrDefault(s => string.Equals(s.Name, canonicalProvider, StringComparison.OrdinalIgnoreCase));

        if (scheme == null)
        {
            throw new BusinessException(ErrorCode.OAuthProviderNotSupported, $"当前未启用该第三方登录: {canonicalProvider}", 400,
                $"provider={provider}");
        }

        if (oauthStates != null)
        {
            // 旧入口与新版使用同一流程：回跳只带一次性代码，登录或绑定都须由发起方提交校验值完成；令牌不再进入地址。
            var binding = purpose == OAuthState.Bind;
            var (accountId, sessionId) = binding ? (User.FindFirstValue("sub"), User.FindFirstValue(SessionClaims.SessionId)) : (null, null);
            if (binding && (accountId == null || sessionId == null)) throw new AuthException(ErrorCode.Unauthorized, "请先登录");
            ExternalAuthFlow.RequireChallenge(codeChallenge);
            await HttpContext.SignOutAsync(ExternalAuthFlow.CookieScheme);
            var login = await oauthStates.CreateAsync(new OAuthState(XauatSchool.Id, binding ? OAuthState.Bind : OAuthState.Login, scheme.Name, returnUrl, deviceType, accountId, sessionId, codeChallenge));
            return Challenge(ExternalAuthFlow.Properties(login, scheme.Name, returnUrl), scheme.Name);
        }

        // 发起新一轮第三方认证前清理可能残留的旧 OAuth2 Cookie，防止跨账号或跨平台串号
        await HttpContext.SignOutAsync("OAuth2");

        // 写入短期回跳地址 Cookie，确保即使远程授权失败（如 Correlation/State 校验失败）也能回跳到客户端展示错误
        Response.Cookies.Append("mo_oauth_return", returnUrl, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            MaxAge = TimeSpan.FromMinutes(15)
        });

        purpose = purpose == OAuthState.Bind ? OAuthState.Bind : OAuthState.Login;
        var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Auth", new { returnUrl, deviceType });
        var properties = new AuthenticationProperties
        {
            RedirectUri = redirectUrl,
            Items =
            {
                ["purpose"] = purpose,
                ["mo_provider"] = scheme.Name,
                ["mo_return_url"] = returnUrl
            }
        };

        // 如果是绑定，需要确保持有当前用户 ID
        if (purpose == "bind" && User.Identity?.IsAuthenticated == true)
        {
            properties.Items["mo_user_id"] = User.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        return Challenge(properties, scheme.Name);
    }

    private static string AppendQuery(string baseUrl, string query)
    {
        var separator = baseUrl.Contains('?') ? "&" : "?";
        return $"{baseUrl}{separator}{query}";
    }

    /// <summary>
    /// 第三方登录成功后的内部回调处理
    /// </summary>
    /// <param name="returnUrl">最终回跳地址</param>
    /// <param name="remoteError">远程错误信息 (如有)</param>
    /// <param name="deviceType">设备类型</param>
    /// <returns>重定向至前端页面，并带上 AccessToken</returns>
    [HttpGet("external-login-callback")]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback([FromQuery] string returnUrl = "/",
        [FromQuery] string? remoteError = null, [FromQuery] string deviceType = "Web")
    {
        if (!IsAllowedReturnUrl(returnUrl))
        {
            returnUrl = "/";
        }

        if (remoteError != null)
        {
            Response.Cookies.Delete("mo_oauth_return");
            await HttpContext.SignOutAsync("OAuth2");
            return Redirect(AppendQuery(returnUrl,
                $"error={Uri.EscapeDataString(remoteError)}&errorCode={ErrorCode.OAuthCodeInvalid}"));
        }

        var result = await HttpContext.AuthenticateAsync("OAuth2");
        if (!result.Succeeded || result.Principal == null)
        {
            Response.Cookies.Delete("mo_oauth_return");
            await HttpContext.SignOutAsync("OAuth2");
            return Redirect(AppendQuery(returnUrl,
                $"error={Uri.EscapeDataString("认证失败")}&errorCode={ErrorCode.OAuthCodeInvalid}"));
        }

        var items = result.Properties?.Items;
        var purpose = items != null && items.TryGetValue("purpose", out var purposeValue) && !string.IsNullOrEmpty(purposeValue)
            ? purposeValue
            : "login";
        var userIdForBind = items != null && items.TryGetValue("mo_user_id", out var bindUserId)
            ? bindUserId
            : null;
        var provider = items != null && items.TryGetValue("mo_provider", out var explicitProvider) && !string.IsNullOrEmpty(explicitProvider)
            ? explicitProvider
            : items != null && items.TryGetValue(".AuthScheme", out var authScheme) && !string.IsNullOrEmpty(authScheme)
                ? authScheme
                : "Unknown";

        var emailVerified = ExternalAuthFlow.IsEmailVerified(provider, result.Principal);
        if (oauthStates != null)
        {
            // 新流程全部回到 /v2/auth/external-callback；此地址不再登录或写入绑定。
            Response.Cookies.Delete("mo_oauth_return");
            await HttpContext.SignOutAsync("OAuth2");
            return Redirect(AppendQuery("/", $"error={Uri.EscapeDataString("授权状态无效、已过期或已使用")}&errorCode={ErrorCode.OAuthCodeInvalid}"));
        }

        var providerQuery = $"provider={Uri.EscapeDataString(provider)}";
        var providerId = result.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = result.Principal.FindFirstValue(ClaimTypes.Email);
        var phone = result.Principal.FindFirstValue(ClaimTypes.MobilePhone);
        var name = result.Principal.FindFirstValue(ClaimTypes.Name) ?? email?.Split('@')[0];
        var avatar = result.Principal.FindFirstValue("urn:github:avatar")
                     ?? result.Principal.FindFirstValue("image")
                     ?? string.Empty;

        try
        {
            if (string.IsNullOrEmpty(providerId))
            {
                return Redirect(AppendQuery(returnUrl,
                    $"error={Uri.EscapeDataString("无法获取第三方用户信息")}&{providerQuery}"));
            }

            if (string.Equals(provider, "GitHub", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(email))
            {
                return Redirect(AppendQuery(returnUrl,
                    $"error={Uri.EscapeDataString("无法获取 GitHub 已验证邮箱，请确认 GitHub 账号至少有一个已验证邮箱并重新授权。")}&{providerQuery}"));
            }

            if (string.IsNullOrEmpty(phone))
            {
                phone = $"+test {providerId}";
            }

            if (purpose == "bind")
            {
                if (string.IsNullOrEmpty(userIdForBind))
                {
                    return Redirect(AppendQuery(returnUrl, $"error={Uri.EscapeDataString("请先登录")}&{providerQuery}"));
                }

                await loginService.BindThirdPartyAsync(userIdForBind, provider, providerId);
                return Redirect(AppendQuery(returnUrl, $"message={Uri.EscapeDataString("绑定成功")}&{providerQuery}"));
            }

            var token = await loginService.LoginWithOAuthAsync(provider, providerId, email ?? phone, name ?? "User",
                avatar,
                deviceType, emailVerified);

            return Redirect(AppendQuery(returnUrl,
                $"accessToken={Uri.EscapeDataString(token.AccessToken)}&refreshToken={Uri.EscapeDataString(token.RefreshToken)}&{providerQuery}"));
        }
        catch (AuthException ex)
        {
            logger.LogWarning("第三方登录认证失败: {Message}", ex.Message);
            return Redirect(AppendQuery(returnUrl,
                $"error={Uri.EscapeDataString(ex.Message)}&errorCode={ex.ErrorCode}&{providerQuery}"));
        }
        catch (BusinessException ex)
        {
            logger.LogWarning("第三方登录业务异常: {Message}", ex.Message);
            return Redirect(AppendQuery(returnUrl,
                $"error={Uri.EscapeDataString(ex.Message)}&errorCode={ex.ErrorCode}&{providerQuery}"));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "第三方登录失败");
            return Redirect(AppendQuery(returnUrl,
                $"error={Uri.EscapeDataString("登录处理失败")}&errorCode={ErrorCode.OperationFailed}&{providerQuery}"));
        }
        finally
        {
            // 无论成功或失败均注销外部 Cookie，防止残留状态影响后续第三方登录
            Response.Cookies.Delete("mo_oauth_return");
            await HttpContext.SignOutAsync("OAuth2");
        }
    }
}

/// <summary>
/// 登录请求对象
/// </summary>
public class LoginRequest
{
    /// <summary>
    /// 账号 (邮箱或手机号)
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    [MaxLength(128, ErrorMessage = "账号长度不能超过128位")]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// 密码
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    [MaxLength(128, ErrorMessage = "密码长度不能超过128位")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// 设备类型 (如 Web, Mobile)
    /// </summary>
    public string DeviceType { get; set; } = "Web";
}

/// <summary>
/// 刷新令牌请求对象
/// </summary>
public class RefreshRequest
{
    /// <summary>
    /// 刷新令牌 (RefreshToken)
    /// </summary>
    [Required(ErrorMessage = "刷新令牌不能为空")]
    public string RefreshToken { get; set; } = string.Empty;

    /// <summary>
    /// 设备类型
    /// </summary>
    public string DeviceType { get; set; } = "Web";
}

/// <summary>
/// 忘记密码请求对象
/// </summary>
public class ForgotPasswordRequest
{
    [Required(ErrorMessage = "账号不能为空")]
    [MaxLength(128, ErrorMessage = "账号长度不能超过128位")]
    public string Account { get; set; } = string.Empty;

    public string? CaptchaToken { get; set; }
}

/// <summary>
/// 重置密码请求对象
/// </summary>
public class ResetPasswordRequest
{
    public string? Account { get; set; }

    /// <summary>
    /// 验证码或重置令牌
    /// </summary>
    [Required(ErrorMessage = "验证码不能为空")]
    public string Token { get; set; } = string.Empty;

    /// <summary>
    /// 新密码
    /// </summary>
    [Required(ErrorMessage = "新密码不能为空")]
    [MinLength(6, ErrorMessage = "新密码长度不能少于6位")]
    [MaxLength(128, ErrorMessage = "新密码长度不能超过128位")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// 注册验证请求对象
/// </summary>
public class VerifyRegistrationRequest
{
    /// <summary>
    /// 注册令牌 (从注册接口获取)
    /// </summary>
    [Required(ErrorMessage = "注册令牌不能为空")]
    public string RegistrationToken { get; set; } = string.Empty;

    /// <summary>
    /// 验证码
    /// </summary>
    [Required(ErrorMessage = "验证码不能为空")]
    public string Code { get; set; } = string.Empty;
}

/// <summary>
/// 验证码校验请求对象
/// </summary>
public class VerifyCodeRequest
{
    /// <summary>
    /// 验证码
    /// </summary>
    [Required(ErrorMessage = "验证码不能为空")]
    public string Code { get; set; } = string.Empty;
}

/// <summary>
/// 第三方解绑请求对象
/// </summary>
public class UnbindThirdPartyRequest
{
    /// <summary>
    /// 第三方平台名称 (Ours/Github/Google/Weixin)
    /// </summary>
    [Required(ErrorMessage = "第三方平台不能为空")]
    public string Provider { get; set; } = string.Empty;

    /// <summary>
    /// 验证渠道 (email/phone)
    /// </summary>
    [Required(ErrorMessage = "验证方式不能为空")]
    public string Channel { get; set; } = string.Empty;

    /// <summary>
    /// 本次邮箱/手机验证码
    /// </summary>
    [Required(ErrorMessage = "验证码不能为空")]
    public string Code { get; set; } = string.Empty;
}

/// <summary>
/// 发送验证码请求
/// </summary>
public class SendCodeRequest
{
    [Required(ErrorMessage = "账号不能为空")]
    public string Account { get; set; } = string.Empty;

    public string? CaptchaToken { get; set; }
}

/// <summary>
/// 验证码登录请求
/// </summary>
public class LoginByCodeRequest
{
    [Required(ErrorMessage = "账号不能为空")]
    public string Account { get; set; } = string.Empty;

    [Required(ErrorMessage = "验证码不能为空")]
    public string Code { get; set; } = string.Empty;

    public string DeviceType { get; set; } = "Web";
}

public class SendRegistrationCodeRequest
{
    public string? RegToken { get; set; }
    public string? CaptchaToken { get; set; }
}

public class VerifyCaptchaRequest
{
    public string? Scene { get; set; }
    public string? Channel { get; set; }

    [Required(ErrorMessage = "验证令牌不能为空")]
    public string Token { get; set; } = string.Empty;

    [Range(0, 300, ErrorMessage = "滑块位置无效")]
    public int X { get; set; }
}
