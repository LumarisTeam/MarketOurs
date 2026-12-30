using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketOurs.WebAPI.Controllers;

public sealed class SessionRefreshRequest
{
    [Required, MaxLength(256)] public string RefreshToken { get; set; } = "";
    [MaxLength(16)] public string DeviceType { get; set; } = "Web";
}

public sealed class ExchangeExternalRequest
{
    [Required, MaxLength(64)] public string Code { get; set; } = "";

    /// <summary>发起登录时生成的原始校验值。</summary>
    [Required, MaxLength(128)] public string CodeVerifier { get; set; } = "";
    [MaxLength(16)] public string DeviceType { get; set; } = "Web";
}

public sealed record SessionInfo(string SchoolSlug, string MemberId, SchoolMemberRole Role);

/// <summary>公共学校目录。</summary>
[ApiController]
[PlatformRoute]
[Route("v2/schools")]
public class SchoolsController(ISchoolDirectory directory) : ControllerBase
{
    public sealed record PublicSchool(string Slug, string Name, string Description, string Region, string? LogoUrl, SchoolJoinPolicy JoinPolicy, SchoolReadPolicy ReadPolicy);

    [HttpGet]
    public async Task<ApiResponse<List<PublicSchool>>> List() => ApiResponse<List<PublicSchool>>.Success(
        (await directory.ListPublicAsync(HttpContext.RequestAborted))
        .Select(s => new PublicSchool(s.Slug, s.Name, s.Description, s.Region, s.LogoUrl, s.JoinPolicy, s.ReadPolicy)).ToList(), "获取成功");
}

/// <summary>本校登录、注册与会话。所有流程凭证都与路由中的学校绑定。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "Auth")]
public class SchoolAuthController(ISchoolAuthService auth, ISessionService sessions, IOAuthStateStore states, ISchoolViewerResolver viewers, DataAPI.Configs.ExternalOAuthConfig? oauth = null) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;
    private SchoolDirectoryEntry School => HttpContext.RequireSchool();

    [HttpPost("register")]
    public async Task<ApiResponse<FlowStarted>> Register([FromBody] SchoolRegisterRequest request) =>
        ApiResponse<FlowStarted>.Success(await auth.StartRegistrationAsync(School, request), "验证码已发送");

    [HttpPost("register/verify")]
    public async Task<ApiResponse<AuthOutcome>> VerifyRegistration([FromBody] SchoolVerifyCodeRequest request) =>
        ApiResponse<AuthOutcome>.Success(await auth.VerifyCodeAsync(School, AuthFlowScenes.Register, request, Aborted), "验证成功");

    [HttpPost("send-login-code")]
    public async Task<ApiResponse<FlowStarted>> SendLoginCode([FromBody] SchoolSendCodeRequest request) =>
        ApiResponse<FlowStarted>.Success(await auth.StartLoginCodeAsync(School, request), "验证码已发送");

    [HttpPost("login-by-code")]
    public async Task<ApiResponse<AuthOutcome>> LoginByCode([FromBody] SchoolVerifyCodeRequest request) =>
        ApiResponse<AuthOutcome>.Success(await auth.VerifyCodeAsync(School, AuthFlowScenes.Login, request, Aborted), "验证成功");

    [HttpPost("login")]
    public async Task<ApiResponse<AuthOutcome>> Login([FromBody] SchoolPasswordLoginRequest request) =>
        ApiResponse<AuthOutcome>.Success(await auth.LoginAsync(School, request, Aborted), "验证成功");

    [HttpPost("exchange")]
    public async Task<ApiResponse<AuthOutcome>> Exchange([FromBody] ExchangeExternalRequest request) =>
        ApiResponse<AuthOutcome>.Success(await auth.ExchangeExternalAsync(School, request.Code, request.CodeVerifier, request.DeviceType, Aborted), "验证成功");

    [HttpPost("refresh")]
    public async Task<ApiResponse<TokenDto>> Refresh([FromBody] SessionRefreshRequest request) =>
        ApiResponse<TokenDto>.Success(await sessions.RefreshAsync(request.RefreshToken, request.DeviceType, SessionKind.School, School.Id, Aborted), "刷新成功");

    [HttpPost("logout")]
    public async Task<ApiResponse> Logout()
    {
        await viewers.RequireMemberAsync(User, Aborted);
        await sessions.RevokeAsync(User.RequireSessionId());
        return ApiResponse.Success("注销成功");
    }

    [HttpGet("me")]
    public async Task<ApiResponse<SessionInfo>> Me()
    {
        var viewer = await viewers.RequireMemberAsync(User, Aborted);
        return ApiResponse<SessionInfo>.Success(new SessionInfo(School.Slug, viewer.MemberId!, viewer.Role!.Value), "获取成功");
    }

    /// <summary>发起第三方登录。学校、设备与回跳地址写入服务端一次性状态。</summary>
    [HttpGet("external-login")]
    public async Task<IActionResult> ExternalLogin([FromServices] IAuthenticationSchemeProvider schemes, [FromQuery] string provider,
        [FromQuery] string? codeChallenge = null, [FromQuery] string returnUrl = "/", [FromQuery] string deviceType = "Web")
    {
        var scheme = await ExternalAuthFlow.RequireSchemeAsync(schemes, provider, oauth);
        ExternalAuthFlow.RequireReturnUrl(returnUrl);
        ExternalAuthFlow.RequireChallenge(codeChallenge);
        await HttpContext.SignOutAsync(ExternalAuthFlow.CookieScheme);
        var state = await states.CreateAsync(new OAuthState(School.Id, OAuthState.Login, scheme, returnUrl, deviceType, CodeChallenge: codeChallenge));
        return Challenge(ExternalAuthFlow.Properties(state, scheme, returnUrl), scheme);
    }
}

/// <summary>第三方回调与绑定跳转。学校只从一次性状态恢复。</summary>
[ApiController]
[PlatformRoute]
[Route("v2/auth")]
public class ExternalAuthController(ISchoolAuthService auth, ISessionService sessions, IOAuthStateStore states,
    ISchoolDirectory directory, ILogger<ExternalAuthController> logger) : ControllerBase
{
    [HttpGet("external-bind")]
    public async Task<IActionResult> Bind([FromQuery] string intent)
    {
        if (await states.ConsumeAsync(intent) is not { Purpose: OAuthState.BindIntent, AccountId: not null, SessionId: not null } state)
            throw new AuthException(ErrorCode.OAuthCodeInvalid, "绑定请求无效或已使用");
        await HttpContext.SignOutAsync(ExternalAuthFlow.CookieScheme);
        var next = await states.CreateAsync(state with { Purpose = OAuthState.Bind });
        return Challenge(ExternalAuthFlow.Properties(next, state.Provider, state.ReturnUrl), state.Provider);
    }

    [HttpGet("external-callback")]
    public async Task<IActionResult> Callback()
    {
        var result = await HttpContext.AuthenticateAsync(ExternalAuthFlow.CookieScheme);
        await HttpContext.SignOutAsync(ExternalAuthFlow.CookieScheme);
        var stateId = result.Properties?.Items.TryGetValue(ExternalAuthFlow.StateItem, out var id) == true ? id : null;
        var state = await states.ConsumeAsync(stateId);
        if (!result.Succeeded || state is not { Purpose: OAuthState.Login or OAuthState.Bind } ||
            result.Properties!.Items.TryGetValue(ExternalAuthFlow.ProviderItem, out var provider) != true || provider != state.Provider)
            throw new AuthException(ErrorCode.OAuthCodeInvalid, "授权状态无效、已过期或已使用");
        var principal = result.Principal!;
        try
        {
            var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(subject)) throw new AuthException(ErrorCode.OAuthCodeInvalid, "无法获取第三方用户信息");
            if (state.Purpose == OAuthState.Bind)
            {
                // 绑定目标来自发起时的会话；会话已注销或撤权则拒绝。
                if (!await sessions.IsActiveAsync(state.SessionId!, state.AccountId!, HttpContext.RequestAborted))
                    throw new AuthException(ErrorCode.Unauthorized, "发起绑定的会话已失效，请重新登录");
                // 完成授权的浏览器不一定是发起者：只返回一次性代码，由发起会话提交校验值后才写入。
                var pending = await auth.SaveBindingAsync(state.AccountId!, state.SessionId!, state.Provider, subject, state.CodeChallenge);
                return Redirect(ExternalAuthFlow.Append(state.ReturnUrl, $"bindCode={pending}&provider={Uri.EscapeDataString(state.Provider)}"));
            }

            var school = await directory.FindByIdAsync(state.SchoolId, HttpContext.RequestAborted)
                         ?? throw new ResourceAccessException(ErrorCode.SchoolNotFound, "学校不存在或未开放");
            var email = principal.FindFirstValue(ClaimTypes.Email);
            var code = await auth.SaveExternalAsync(school.Id, state.Provider, subject, email,
                ExternalAuthFlow.IsEmailVerified(state.Provider, principal), principal.FindFirstValue(ClaimTypes.Name),
                principal.FindFirstValue("urn:github:avatar") ?? principal.FindFirstValue("image"), state.CodeChallenge);
            // 只回传一次性兑换码，令牌与入校凭证不进入地址栏。
            return Redirect(ExternalAuthFlow.Append(state.ReturnUrl, $"school={Uri.EscapeDataString(school.Slug)}&authCode={code}"));
        }
        catch (Exception ex) when (ex is CustomException or SchoolOperationException)
        {
            var error = ex is SchoolOperationException operation ? SchoolFailureMapper.ToException(operation) : (CustomException)ex;
            logger.LogWarning("External callback rejected. Provider: {Provider}, ErrorCode: {ErrorCode}", state.Provider, error.ErrorCode);
            return Redirect(ExternalAuthFlow.Append(state.ReturnUrl, $"error={Uri.EscapeDataString(error.Message)}&errorCode={error.ErrorCode}"));
        }
    }
}

/// <summary>匿名的平台认证能力。不属于任何学校，因此不受学校状态、可见范围与配额影响。</summary>
[ApiController]
[PlatformRoute]
[AllowAnonymous]
[Route("v2/auth")]
public class PlatformCapabilityController(ICaptchaService captcha, LuckyVerifyClient luckyVerify, IAuthenticationSchemeProvider schemes,
    DataAPI.Configs.ExternalOAuthConfig? oauth = null) : ControllerBase
{
    [HttpGet("captcha-challenge")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ApiResponse<CaptchaChallengeDto>> Challenge([FromQuery] string? scene, [FromQuery] string? channel) =>
        ApiResponse<CaptchaChallengeDto>.Success(await ChallengeAsync(captcha, luckyVerify, scene, channel), "获取验证挑战成功");

    [HttpPost("verify-captcha")]
    public async Task<ApiResponse<string>> Verify([FromBody] VerifyCaptchaRequest request) =>
        ApiResponse<string>.Success(await VerifyAsync(captcha, luckyVerify, request), "验证成功");

    [HttpGet("external-providers")]
    public async Task<ApiResponse<IReadOnlyList<string>>> Providers() =>
        ApiResponse<IReadOnlyList<string>>.Success(await ProvidersAsync(schemes, oauth), "获取第三方登录列表成功");

    internal static Task<CaptchaChallengeDto> ChallengeAsync(ICaptchaService captcha, LuckyVerifyClient luckyVerify, string? scene, string? channel) =>
        luckyVerify.UsesCaptcha(scene, channel) ? luckyVerify.GenerateChallengeAsync(scene!) : captcha.GenerateChallengeAsync();

    internal static async Task<string> VerifyAsync(ICaptchaService captcha, LuckyVerifyClient luckyVerify, VerifyCaptchaRequest request) =>
        (luckyVerify.UsesCaptcha(request.Scene, request.Channel)
            ? await luckyVerify.VerifyChallengeAsync(request.Scene!, request.Token, request.X)
            : await captcha.VerifyChallengeAsync(request.Token, request.X)) ??
        throw new BusinessException(ErrorCode.VerificationCodeInvalid, "滑块验证失败，请重试");

    internal static async Task<IReadOnlyList<string>> ProvidersAsync(IAuthenticationSchemeProvider schemes, DataAPI.Configs.ExternalOAuthConfig? oauth)
    {
        var registered = (await schemes.GetAllSchemesAsync()).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (oauth?.EnabledProviders ?? DataAPI.Configs.ExternalAuthProviders.DefaultOrder).Where(registered.Contains).ToList();
    }
}

[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "memberships")]
public class SchoolMembershipsController(ISchoolAuthService auth) : ControllerBase
{
    /// <summary>以入校凭证与准入证明完成加入。相同凭证重复提交返回同一成员，不重复核销邀请。</summary>
    [HttpPost("confirm")]
    public async Task<ApiResponse<AuthOutcome>> Confirm([FromBody] ConfirmMembershipRequest request) => ApiResponse<AuthOutcome>.Success(
        await auth.ConfirmAsync(HttpContext.RequireSchool(), request, HttpContext.TraceIdentifier, HttpContext.RequestAborted), "入校请求已处理");
}

/// <summary>定向管理员邀请的接受手续，是筹备中学校唯一开放的入口。</summary>
[ApiController]
[SchoolRoute(AllowDraft = true)]
[Route(SchoolResolutionMiddleware.RoutePrefix + "admin-invitations")]
public class SchoolAdminInvitationsController(ISchoolAuthService auth) : ControllerBase
{
    [HttpPost("send-code")]
    public async Task<ApiResponse<FlowStarted>> SendCode([FromBody] AdminInvitationCodeRequest request) =>
        ApiResponse<FlowStarted>.Success(await auth.SendAdminInvitationCodeAsync(HttpContext.RequireSchool(), request), "验证码已发送");

    [HttpPost("accept")]
    public async Task<ApiResponse<AdminInvitationAccepted>> Accept([FromBody] AcceptAdminInvitationRequest request) =>
        ApiResponse<AdminInvitationAccepted>.Success(await auth.AcceptAdminInvitationAsync(HttpContext.RequireSchool(), request,
            HttpContext.TraceIdentifier, HttpContext.RequestAborted), "已接受邀请");
}

public sealed class CreateInvitationRequest
{
    [MaxLength(128)] public string? Recipient { get; set; }
    [Range(1, 1000)] public int MaxUses { get; set; } = 1;
    [Range(1, 90)] public int ValidDays { get; set; } = 7;
}

public sealed record IssuedInvitation(string Code, InvitationView Invitation);

/// <summary>本校普通邀请。用途固定为普通成员。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "invitations")]
public class SchoolInvitationsController(ISchoolMembershipStore members, ISchoolViewerResolver viewers, ISchoolContextAccessor school) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;

    /// <summary>明文邀请码仅在签发时返回一次。</summary>
    [HttpPost]
    public async Task<ApiResponse<IssuedInvitation>> Create([FromBody] CreateInvitationRequest request)
    {
        await viewers.RequireAdminAsync(User, Aborted);
        var code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var recipient = string.IsNullOrWhiteSpace(request.Recipient) ? null : request.Recipient;
        var invitation = await members.CreateInvitationAsync(school.RequireActor(), school.Current!.SchoolId!, code, recipient, request.MaxUses,
            DateTime.UtcNow.AddDays(request.ValidDays), HttpContext.TraceIdentifier, Aborted);
        return ApiResponse<IssuedInvitation>.Success(new IssuedInvitation(code, invitation), "邀请已签发");
    }

    [HttpGet]
    public async Task<ApiResponse<IReadOnlyList<InvitationView>>> List()
    {
        await viewers.RequireAdminAsync(User, Aborted);
        return ApiResponse<IReadOnlyList<InvitationView>>.Success(await members.ListInvitationsAsync(school.Current!.SchoolId!, Aborted), "获取成功");
    }

    [HttpDelete("{id}")]
    public async Task<ApiResponse> Revoke(string id)
    {
        await viewers.RequireAdminAsync(User, Aborted);
        await members.RevokeInvitationAsync(school.RequireActor(), school.Current!.SchoolId!, id, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("邀请已撤销");
    }
}

public sealed class SetMemberRoleRequest
{
    [Required] public SchoolMemberRole? Role { get; set; }
}

public sealed class SetMemberStatusRequest
{
    [Required] public bool? Suspended { get; set; }
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
}

/// <summary>本校成员管理与统计。不返回任何平台登录标识或其他学校信息。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "admin")]
public class SchoolMemberAdminController(ISchoolMembershipStore members, ISchoolViewerResolver viewers, ISchoolContextAccessor school) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;
    private string SchoolId => school.Current!.SchoolId!;

    [HttpGet("join-requests")]
    public async Task<ApiResponse<List<JoinRequestView>>> Pending([FromQuery, Range(1, 1000000)] int page = 1)
    {
        await viewers.RequireAdminAsync(User, Aborted);
        return ApiResponse<List<JoinRequestView>>.Success(await members.PendingAsync(SchoolId, page, Aborted), "获取成功");
    }

    public sealed record Decision([Required] bool? Approve);

    [HttpPut("join-requests/{id}")]
    public async Task<ApiResponse<bool>> Review(string id, [FromBody] Decision decision)
    {
        await viewers.RequireAdminAsync(User, Aborted);
        await members.ReviewAsync(school.RequireActor(), SchoolId, id, decision.Approve!.Value, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse<bool>.Success(true, "审核完成");
    }

    [HttpGet("members")]
    public async Task<ApiResponse<IReadOnlyList<SchoolMemberView>>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        await viewers.RequireAdminAsync(User, Aborted);
        return ApiResponse<IReadOnlyList<SchoolMemberView>>.Success(await members.ListAsync(SchoolId, page, Math.Clamp(pageSize, 1, 100), Aborted), "获取成功");
    }

    [HttpGet("statistics")]
    public async Task<ApiResponse<SchoolStatistics>> Statistics()
    {
        await viewers.RequireAdminAsync(User, Aborted);
        return ApiResponse<SchoolStatistics>.Success(await members.StatisticsAsync(SchoolId, Aborted), "获取成功");
    }

    [HttpPut("members/{id}/role")]
    public async Task<ApiResponse<SchoolMemberView>> SetRole(string id, [FromBody] SetMemberRoleRequest request)
    {
        await viewers.RequireAdminAsync(User, Aborted);
        return ApiResponse<SchoolMemberView>.Success(await members.SetRoleAsync(school.RequireActor(), SchoolId, id, request.Role!.Value,
            HttpContext.TraceIdentifier, Aborted), "角色已更新");
    }

    [HttpPut("members/{id}/status")]
    public async Task<ApiResponse<SchoolMemberView>> SetStatus(string id, [FromBody] SetMemberStatusRequest request)
    {
        await viewers.RequireAdminAsync(User, Aborted);
        return ApiResponse<SchoolMemberView>.Success(await members.SetSuspendedAsync(school.RequireActor(), SchoolId, id, request.Suspended!.Value,
            request.Reason, HttpContext.TraceIdentifier, Aborted), "状态已更新");
    }
}

public sealed class VerifyCaptchaRequest
{
    public string? Scene { get; set; }
    public string? Channel { get; set; }

    [Required] public string Token { get; set; } = string.Empty;

    [Range(0, 300)] public int X { get; set; }
}

public sealed class AccountPasswordResetRequest
{
    [Required, MaxLength(64)] public string FlowId { get; set; } = "";
    [Required, MaxLength(128)] public string Account { get; set; } = "";
    [Required, MaxLength(16)] public string Code { get; set; } = "";
    [Required, MinLength(6), MaxLength(128)] public string NewPassword { get; set; } = "";
}

public sealed class AccountPasswordChangeRequest
{
    [Required, MaxLength(128)] public string OldPassword { get; set; } = "";
    [RegularExpression(@"(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9]).+", ErrorMessage = "新密码须包含大小写字母和数字")]
    [Required, MinLength(6), MaxLength(128)] public string NewPassword { get; set; } = "";
}

public sealed class ContactCodeRequest
{
    [Required, MaxLength(128)] public string Contact { get; set; } = "";
}

public sealed class ChangeContactRequest
{
    [Required, MaxLength(64)] public string FlowId { get; set; } = "";
    [Required, MaxLength(128)] public string Contact { get; set; } = "";
    [Required, MaxLength(16)] public string Code { get; set; } = "";
}

public sealed class BindIdentityRequest
{
    [Required, MaxLength(32)] public string Provider { get; set; } = "";
    [MaxLength(512)] public string ReturnUrl { get; set; } = "/";

    /// <summary>发起方校验值的 S256 摘要；原值只在确认绑定时提交。</summary>
    [MaxLength(64)] public string? CodeChallenge { get; set; }
}

public sealed class ConfirmBindingRequest
{
    [Required, MaxLength(64)] public string Code { get; set; } = "";
    [Required, MaxLength(128)] public string CodeVerifier { get; set; } = "";
}

public sealed class UnbindIdentityRequest
{
    [Required, MaxLength(32)] public string Provider { get; set; } = "";
    [Required, MaxLength(64)] public string FlowId { get; set; } = "";
    [Required, MaxLength(16)] public string Code { get; set; } = "";
}

public sealed class ApplyTransferRequest
{
    [Required, MaxLength(64)] public string TargetSlug { get; set; } = "";
    [MaxLength(128)] public string? InviteCode { get; set; }
    [MaxLength(512)] public string Reason { get; set; } = "";

    /// <summary>申请人已知晓批准后将离开原校、原内容留在原校并需要重新登录。</summary>
    public bool Confirmed { get; set; }
}

public sealed class LeaveSchoolRequest
{
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
    public bool Confirmed { get; set; }
}

public sealed class CreateAppealRequest
{
    [Required] public AccountAppealKind? Kind { get; set; }
    [Required, MaxLength(64)] public string SchoolSlug { get; set; } = "";
    [MaxLength(32)] public string? TargetType { get; set; }
    [MaxLength(64)] public string? TargetId { get; set; }
    [Required, MaxLength(1024)] public string Statement { get; set; } = "";
}

/// <summary>平台账号入口：学校停用或成员被冻结时仍可恢复账号、申诉与申请转校。账号会话不能访问任何校内业务。</summary>
[ApiController]
[PlatformRoute]
[Authorize(Policy = SchoolPolicies.Account)]
[Route("v2/account")]
public class AccountController(ISchoolAuthService auth, ISessionService sessions, IAccountStore accounts, IOAuthStateStore states,
    ISchoolMembershipStore members, ITransferStore transfers, ISessionStateStore sessionStates, DataAPI.Configs.ExternalOAuthConfig? oauth = null) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;
    private string AccountId => User.FindFirstValue("sub")!;

    [HttpPost("login"), AllowAnonymous]
    public async Task<ApiResponse<TokenDto>> Login([FromBody] SchoolPasswordLoginRequest request) =>
        ApiResponse<TokenDto>.Success(await auth.LoginAccountAsync(request, Aborted), "登录成功");

    [HttpPost("refresh"), AllowAnonymous]
    public async Task<ApiResponse<TokenDto>> Refresh([FromBody] SessionRefreshRequest request) =>
        ApiResponse<TokenDto>.Success(await sessions.RefreshAsync(request.RefreshToken, request.DeviceType, SessionKind.Account, null, Aborted), "刷新成功");

    [HttpPost("logout")]
    public async Task<ApiResponse> Logout()
    {
        await sessions.RevokeAsync(User.RequireSessionId());
        return ApiResponse.Success("注销成功");
    }

    [HttpPost("password/forgot"), AllowAnonymous]
    public async Task<ApiResponse<FlowStarted>> Forgot([FromBody] SchoolSendCodeRequest request) =>
        ApiResponse<FlowStarted>.Success(await auth.StartPasswordResetAsync(request, Aborted), "如果该账号可接收重置验证码，请查收邮件或短信");

    [HttpPost("password/reset"), AllowAnonymous]
    public async Task<ApiResponse> Reset([FromBody] AccountPasswordResetRequest request)
    {
        await auth.ResetPasswordAsync(request.FlowId, request.Account, request.Code, request.NewPassword, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("密码已重置，请重新登录");
    }

    /// <summary>登录态修改密码：验证当前密码，仅保留当前会话。</summary>
    [HttpPut("password")]
    public async Task<ApiResponse> ChangePassword([FromBody] AccountPasswordChangeRequest request)
    {
        await auth.ChangePasswordAsync(AccountId, User.RequireSessionId(), int.Parse(User.FindFirstValue(SessionClaims.AccountVersion)!),
            request.OldPassword, request.NewPassword, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("密码修改成功");
    }

    public sealed record AccountOverview(SchoolSummary? CurrentSchool, SchoolMemberStatus? MemberStatus, IReadOnlyList<string> Identities,
        string? MaskedEmail, string? MaskedPhone);

    [HttpGet]
    public async Task<ApiResponse<AccountOverview>> Overview()
    {
        var current = await sessionStates.FindCurrentSchoolAsync(AccountId, Aborted);
        var account = await accounts.FindByIdAsync(AccountId, Aborted);
        return ApiResponse<AccountOverview>.Success(new AccountOverview(
            current is { } c ? new SchoolSummary(c.School.Slug, c.School.Name) : null, current?.Status,
            await accounts.ListIdentitiesAsync(AccountId, Aborted), MaskEmail(account?.Email), MaskPhone(account?.Phone)), "获取成功");
    }

    private static string? MaskEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        var at = trimmed.IndexOf('@');
        if (at <= 0) return trimmed.Length <= 2 ? "****" : trimmed[..1] + "****";
        var local = trimmed[..at];
        var prefix = local.Length switch { 1 => "", 2 => local[..1], _ => local[..2] };
        return $"{prefix}****{trimmed[at..]}";
    }

    private static string? MaskPhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length <= 4) return "****";
        if (trimmed.Length < 8) return trimmed[..1] + "****" + trimmed[^1..];
        return trimmed[..3] + "****" + trimmed[^4..];
    }

    /// <summary>向新的联系方式发送验证码。是否已被占用在提交验证码时才答复，避免探测他人账号。</summary>
    [HttpPost("contact/send-code")]
    public async Task<ApiResponse<FlowStarted>> SendContactCode([FromBody] ContactCodeRequest request) =>
        ApiResponse<FlowStarted>.Success(await auth.StartContactChangeAsync(AccountId, request.Contact, Aborted), "验证码已发送");

    [HttpPost("contact")]
    public async Task<ApiResponse> ChangeContact([FromBody] ChangeContactRequest request)
    {
        await auth.ChangeContactAsync(AccountId, request.FlowId, request.Contact, request.Code, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("联系方式已更新");
    }

    /// <summary>已登录请求换取一次性绑定跳转地址；绑定目标固定为当前账号。</summary>
    [HttpPost("identities/bind")]
    public async Task<ApiResponse<string>> Bind([FromServices] IAuthenticationSchemeProvider schemes, [FromBody] BindIdentityRequest request)
    {
        var scheme = await ExternalAuthFlow.RequireSchemeAsync(schemes, request.Provider, oauth);
        ExternalAuthFlow.RequireReturnUrl(request.ReturnUrl);
        ExternalAuthFlow.RequireChallenge(request.CodeChallenge);
        var intent = await states.CreateAsync(new OAuthState("", OAuthState.BindIntent, scheme, request.ReturnUrl, "Web", AccountId, User.RequireSessionId(), request.CodeChallenge));
        return ApiResponse<string>.Success($"/v2/auth/external-bind?intent={intent}", "请跳转完成授权");
    }

    /// <summary>由发起绑定的同一会话提交校验值，确认后才写入。错误的校验值使本次授权作废。</summary>
    [HttpPost("identities/bind/confirm")]
    public async Task<ApiResponse> ConfirmBinding([FromBody] ConfirmBindingRequest request)
    {
        await auth.ConfirmBindingAsync(AccountId, User.RequireSessionId(), request.Code, request.CodeVerifier, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("绑定成功");
    }

    [HttpPost("identities/unbind-code")]
    public async Task<ApiResponse<FlowStarted>> SendUnbindCode() =>
        ApiResponse<FlowStarted>.Success(await auth.StartUnbindAsync(AccountId, Aborted), "验证码已发送");

    [HttpPost("identities/unbind")]
    public async Task<ApiResponse> Unbind([FromBody] UnbindIdentityRequest request)
    {
        await auth.UnbindAsync(AccountId, request.Provider, request.FlowId, request.Code, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("解绑成功");
    }

    [HttpPost("transfers")]
    public async Task<ApiResponse<TransferView>> Apply([FromBody] ApplyTransferRequest request)
    {
        RequireConfirmed(request.Confirmed);
        return ApiResponse<TransferView>.Success(await transfers.ApplyAsync(AccountId, request.TargetSlug, request.InviteCode, request.Reason,
            HttpContext.TraceIdentifier, Aborted), "申请已提交，批准前仍保留原学校");
    }

    [HttpGet("transfers")]
    public async Task<ApiResponse<IReadOnlyList<TransferView>>> Transfers() =>
        ApiResponse<IReadOnlyList<TransferView>>.Success(await transfers.ListAsync(AccountId, null, 1, 50, Aborted), "获取成功");

    [HttpPost("transfers/{id}/cancel")]
    public async Task<ApiResponse<TransferView>> Cancel(string id) =>
        ApiResponse<TransferView>.Success(await transfers.CancelAsync(AccountId, id, HttpContext.TraceIdentifier, Aborted), "申请已取消");

    [HttpPost("leave")]
    public async Task<ApiResponse> Leave([FromBody] LeaveSchoolRequest request)
    {
        RequireConfirmed(request.Confirmed);
        await members.LeaveAsync(AccountId, request.Reason, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("已离开本校，请重新登录");
    }

    [HttpPost("appeals")]
    public async Task<ApiResponse<AppealView>> Appeal([FromBody] CreateAppealRequest request) =>
        ApiResponse<AppealView>.Success(await transfers.AppealAsync(AccountId, request.Kind!.Value, request.SchoolSlug, request.TargetType,
            request.TargetId, request.Statement, HttpContext.TraceIdentifier, Aborted), "申诉已提交");

    [HttpGet("appeals")]
    public async Task<ApiResponse<IReadOnlyList<AppealView>>> Appeals() =>
        ApiResponse<IReadOnlyList<AppealView>>.Success(await transfers.ListAppealsAsync(AccountId, null, 1, 50, Aborted), "获取成功");

    private static void RequireConfirmed(bool confirmed)
    {
        if (!confirmed) throw new BusinessException(ErrorCode.ParameterValidationFailed, "请先确认操作影响", 400, null);
    }
}
