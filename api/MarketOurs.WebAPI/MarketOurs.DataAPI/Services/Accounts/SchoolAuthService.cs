using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.Extensions.Logging;

namespace MarketOurs.DataAPI.Services.Accounts;

public sealed class SchoolRegisterRequest
{
    [Required, MaxLength(128)] public string Account { get; set; } = "";
    [Required, MinLength(6), MaxLength(128)] public string Password { get; set; } = "";
    [Required, MaxLength(128)] public string Name { get; set; } = "";
    public string? CaptchaToken { get; set; }
}

public sealed class SchoolSendCodeRequest
{
    [Required, MaxLength(128)] public string Account { get; set; } = "";
    public string? CaptchaToken { get; set; }
}

public sealed class SchoolVerifyCodeRequest
{
    [Required, MaxLength(64)] public string FlowId { get; set; } = "";
    [Required, MaxLength(128)] public string Account { get; set; } = "";
    [Required, MaxLength(16)] public string Code { get; set; } = "";
    [MaxLength(16)] public string DeviceType { get; set; } = "Web";
}

public sealed class SchoolPasswordLoginRequest
{
    [Required, MaxLength(128)] public string Account { get; set; } = "";
    [Required, MaxLength(128)] public string Password { get; set; } = "";
    [MaxLength(16)] public string DeviceType { get; set; } = "Web";
}

public sealed class ConfirmMembershipRequest
{
    [MaxLength(256)] public string? Reason { get; set; }
    [Required, MaxLength(64)] public string Ticket { get; set; } = "";
    [MaxLength(128)] public string? InviteCode { get; set; }
    [MaxLength(16)] public string DeviceType { get; set; } = "Web";
}

public sealed class AdminInvitationCodeRequest
{
    [Required, MaxLength(128)] public string InviteCode { get; set; } = "";
    [Required, MaxLength(128)] public string Email { get; set; } = "";
}

public sealed class AcceptAdminInvitationRequest
{
    [Required, MaxLength(64)] public string FlowId { get; set; } = "";
    [Required, MaxLength(128)] public string InviteCode { get; set; } = "";
    [Required, MaxLength(128)] public string Email { get; set; } = "";
    [Required, MaxLength(16)] public string Code { get; set; } = "";
    [MaxLength(128)] public string? Name { get; set; }

    /// <summary>仅在需要新建账号时使用；已有账号的密码不会被修改。</summary>
    [MinLength(6), MaxLength(128)] public string? Password { get; set; }
}

public sealed record FlowStarted(string FlowId);

[JsonConverter(typeof(JsonStringEnumConverter<AuthOutcomeStatus>))]
public enum AuthOutcomeStatus { Authenticated, EnrollmentRequired, BoundElsewhere, ReviewPending, ReviewRejected }

public sealed record SchoolSummary(string Slug, string Name);

/// <summary>
/// 身份验证之后的结果。只有 Authenticated 带有本校会话；Ticket 仅可用于确认入校；
/// 原学校信息只在身份验证通过后返回。
/// </summary>
public sealed record AuthOutcome(AuthOutcomeStatus Status, TokenDto? Tokens = null, string? MemberId = null, string? Ticket = null,
    SchoolJoinPolicy? JoinPolicy = null, SchoolSummary? CurrentSchool = null);

public sealed record AdminInvitationAccepted(string MemberId, SchoolMemberRole Role, SchoolStatus SchoolStatus);

public interface ISchoolAuthService
{
    Task<FlowStarted> StartRegistrationAsync(SchoolDirectoryEntry school, SchoolRegisterRequest request);
    Task<FlowStarted> StartLoginCodeAsync(SchoolDirectoryEntry school, SchoolSendCodeRequest request);
    Task<AuthOutcome> VerifyCodeAsync(SchoolDirectoryEntry school, string scene, SchoolVerifyCodeRequest request, CancellationToken ct);
    Task<AuthOutcome> LoginAsync(SchoolDirectoryEntry school, SchoolPasswordLoginRequest request, CancellationToken ct);
    Task<AuthOutcome> ConfirmAsync(SchoolDirectoryEntry school, ConfirmMembershipRequest request, string? requestId, CancellationToken ct);

    /// <summary>第三方回调完成后保存一次性结果，返回客户端用于兑换的代码。</summary>
    Task<string> SaveExternalAsync(string schoolId, string provider, string subject, string? email, bool emailVerified, string? name, string? avatar, string? codeChallenge);
    Task<AuthOutcome> ExchangeExternalAsync(SchoolDirectoryEntry school, string code, string codeVerifier, string device, CancellationToken ct);

    Task<FlowStarted> SendAdminInvitationCodeAsync(SchoolDirectoryEntry school, AdminInvitationCodeRequest request);
    Task<AdminInvitationAccepted> AcceptAdminInvitationAsync(SchoolDirectoryEntry school, AcceptAdminInvitationRequest request, string? requestId, CancellationToken ct);

    Task<FlowStarted> StartPasswordResetAsync(SchoolSendCodeRequest request, CancellationToken ct);
    /// <summary>第三方授权完成，等待发起绑定的会话确认。此时不写入任何绑定。</summary>
    Task<string> SaveBindingAsync(string accountId, string sessionId, string provider, string subject, string? codeChallenge);
    Task ConfirmBindingAsync(string accountId, string sessionId, string code, string codeVerifier, string? requestId, CancellationToken ct);

    /// <summary>更换联系方式：验证码发往新的联系方式，通过后才保存。</summary>
    Task<FlowStarted> StartContactChangeAsync(string accountId, string contact, CancellationToken ct);
    Task ChangeContactAsync(string accountId, string flowId, string contact, string code, string? requestId, CancellationToken ct);
    Task ResetPasswordAsync(string flowId, string account, string code, string newPassword, string? requestId, CancellationToken ct);

    /// <summary>已登录账号修改密码：验证当前密码，保留当前会话。</summary>
    Task ChangePasswordAsync(string accountId, string sessionId, int accountVersion, string currentPassword, string newPassword, string? requestId, CancellationToken ct);

    /// <summary>向账号已验证的联系方式发送解绑验证码。</summary>
    Task<FlowStarted> StartUnbindAsync(string accountId, CancellationToken ct);
    Task UnbindAsync(string accountId, string provider, string flowId, string code, string? requestId, CancellationToken ct);
    Task<TokenDto> LoginPlatformAsync(SchoolPasswordLoginRequest request, CancellationToken ct);
    Task<TokenDto> LoginAccountAsync(SchoolPasswordLoginRequest request, CancellationToken ct);
}

/// <summary>按学校约束的登录与入校流程。所有入口最终都由 <see cref="ISchoolEnrollmentStore"/> 裁决准入。</summary>
public sealed partial class SchoolAuthService(
    IAuthFlowStore flows,
    ISchoolEnrollmentStore enrollments,
    IAccountStore accounts,
    ISessionService sessions,
    ISessionStateStore states,
    IEmailService email,
    ISmsService sms,
    SmsConfig smsConfig,
    ICaptchaService captcha,
    ILogger<SchoolAuthService> logger,
    LuckyVerifyClient? luckyVerify = null) : ISchoolAuthService
{
    private const string PlatformScope = "platform";
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ReplayWindow = TimeSpan.FromMinutes(2);

    // 账号不存在时仍执行一次哈希比较，避免响应时间暴露账号是否存在。
    private static readonly string UnknownAccountHash = Guid.NewGuid().ToString("N").StringToHash();

    [GeneratedRegex(@"^\+?[0-9]{6,20}$")]
    private static partial Regex PhonePattern();

    public async Task<FlowStarted> StartRegistrationAsync(SchoolDirectoryEntry school, SchoolRegisterRequest request) =>
        await SendAsync(school.Id, AuthFlowScenes.Register, VerificationScenes.Register, request.Account, request.CaptchaToken,
            new AuthFlow
            {
                Scope = school.Id, Scene = AuthFlowScenes.Register, Name = request.Name.Trim(), PasswordHash = request.Password.StringToHash()
            }, "MarketOurs - 验证您的注册信息", EmailTemplates.RegistrationCode);

    public async Task<FlowStarted> StartLoginCodeAsync(SchoolDirectoryEntry school, SchoolSendCodeRequest request) =>
        await SendAsync(school.Id, AuthFlowScenes.Login, VerificationScenes.Login, request.Account, request.CaptchaToken,
            new AuthFlow { Scope = school.Id, Scene = AuthFlowScenes.Login }, "MarketOurs - 登录验证码", EmailTemplates.LoginCode);

    public async Task<AuthOutcome> VerifyCodeAsync(SchoolDirectoryEntry school, string scene, SchoolVerifyCodeRequest request, CancellationToken ct)
    {
        var flow = await flows.ConsumeCodeAsync(school.Id, scene, request.FlowId, request.Account, request.Code,
                       f => VerifyLuckyAsync(f, scene == AuthFlowScenes.Register ? VerificationScenes.Register : VerificationScenes.Login, request.FlowId, request.Code))
                   ?? throw InvalidCode();
        var proof = flow.Recipient!.Contains('@')
            ? new IdentityProof { VerifiedEmail = flow.Recipient }
            : new IdentityProof { VerifiedPhone = flow.Recipient };
        return await ResolveAsync(school, proof, flow, request.DeviceType, ct);
    }

    public async Task<AuthOutcome> LoginAsync(SchoolDirectoryEntry school, SchoolPasswordLoginRequest request, CancellationToken ct)
    {
        var account = await VerifyPasswordAsync(request, ct);
        return await ResolveAsync(school, new IdentityProof { AccountId = account.Id },
            new AuthFlow { Scope = school.Id, Scene = AuthFlowScenes.Login, AccountVersion = account.SessionVersion }, request.DeviceType, ct);
    }

    public async Task<AuthOutcome> ConfirmAsync(SchoolDirectoryEntry school, ConfirmMembershipRequest request, string? requestId, CancellationToken ct)
    {
        // 凭证按学校隔离存放：拿到其他学校的路径下等同于不存在。
        var ticket = await flows.GetAsync(school.Id, request.Ticket);
        if (ticket is not { Scene: AuthFlowScenes.Ticket, Proof: { } proof } || ticket.Scope != school.Id)
            throw new AuthException(ErrorCode.RegistrationSessionExpired, "入校凭证无效或已过期，请重新验证身份");
        if (ticket.AccountVersion is { } version && (await accounts.FindByIdAsync(proof.AccountId!, ct))?.SessionVersion != version)
            throw new AuthException(ErrorCode.RegistrationSessionExpired, "账号凭据已变更，请重新验证身份");
        var result = await enrollments.EnrollAsync(new EnrollmentCommand(school.Id, RequestIdOf(request.Ticket), proof, ProfileOf(ticket))
        {
            AllowReview = true, Reason = request.Reason,
            InviteCode = string.IsNullOrWhiteSpace(request.InviteCode) ? null : request.InviteCode.Trim(), AuditRequestId = requestId
        }, ct);
        if (result.Review is { } review)
            return new AuthOutcome(review == JoinReviewStatus.Rejected ? AuthOutcomeStatus.ReviewRejected : AuthOutcomeStatus.ReviewPending,
                Ticket: request.Ticket, JoinPolicy: SchoolJoinPolicy.InviteOrReview);
        // 提交成功后才签发会话。
        var tokens = await sessions.IssueSchoolAsync(result.AccountId, school.Id, request.DeviceType, ct, ticket.AccountVersion);
        await flows.ShortenAsync(school.Id, request.Ticket, ReplayWindow);
        return new AuthOutcome(AuthOutcomeStatus.Authenticated, tokens, result.MemberId);
    }

    public Task<string> SaveExternalAsync(string schoolId, string provider, string subject, string? email, bool emailVerified, string? name, string? avatar, string? codeChallenge) =>
        flows.CreateAsync(new AuthFlow
        {
            Scope = schoolId, Scene = AuthFlowScenes.OAuthResult, Name = name, Avatar = avatar, CodeChallenge = codeChallenge,
            UnverifiedEmail = email == null ? null : SchoolDigests.NormalizeContact(email),
            Proof = new IdentityProof
            {
                ExternalNamespace = ExternalIdentityModel.NamespaceOf(provider)
                                    ?? throw new BusinessException(ErrorCode.UnsupportedOAuthPlatform, "不支持的第三方平台"),
                ExternalSubject = subject, VerifiedEmail = emailVerified && email != null ? SchoolDigests.NormalizeContact(email) : null
            }
        }, TimeSpan.FromMinutes(2));

    public async Task<AuthOutcome> ExchangeExternalAsync(SchoolDirectoryEntry school, string code, string codeVerifier, string device, CancellationToken ct)
    {
        var flow = await flows.TakeAsync(school.Id, AuthFlowScenes.OAuthResult, code);
        if (flow?.Proof == null) throw new AuthException(ErrorCode.OAuthCodeInvalid, "登录结果无效或已使用");
        // 兑换码会出现在回跳地址中；只有持有发起时校验值的客户端才能使用，猜错一次即作废。
        if (!OAuthChallenge.Matches(flow.CodeChallenge, codeVerifier)) throw new AuthException(ErrorCode.OAuthCodeInvalid, "登录结果与发起方不符");
        var match = await enrollments.MatchAsync(flow.Proof with { VerifiedEmail = null }, flow.UnverifiedEmail, ct);
        if (match.ContactBelongsToExistingAccount)
            throw new AuthException(ErrorCode.OAuthAccountNotLinked, "该邮箱已有账号，请先登录原账号再绑定第三方平台", 409);
        return await ResolveAsync(school, flow.Proof, flow, device, ct);
    }

    public Task<string> SaveBindingAsync(string accountId, string sessionId, string provider, string subject, string? codeChallenge) => flows.CreateAsync(new AuthFlow
    {
        Scope = PlatformScope, Scene = AuthFlowScenes.BindResult, SessionId = sessionId, CodeChallenge = codeChallenge,
        Proof = new IdentityProof
        {
            AccountId = accountId, ExternalSubject = subject,
            ExternalNamespace = ExternalIdentityModel.NamespaceOf(provider) ?? throw new BusinessException(ErrorCode.UnsupportedOAuthPlatform, "不支持的第三方平台")
        }
    }, TimeSpan.FromMinutes(5));

    public async Task ConfirmBindingAsync(string accountId, string sessionId, string code, string codeVerifier, string? requestId, CancellationToken ct)
    {
        // 先核对发起会话再取出：其他账号或会话拿到回跳地址，既不能确认也不能作废它。
        var pending = await flows.GetAsync(PlatformScope, code);
        if (pending?.Scene != AuthFlowScenes.BindResult || pending.Proof?.AccountId != accountId || pending.SessionId != sessionId) throw InvalidBinding();
        var flow = await flows.TakeAsync(PlatformScope, AuthFlowScenes.BindResult, code);
        if (flow == null || !OAuthChallenge.Matches(flow.CodeChallenge, codeVerifier)) throw InvalidBinding();
        await accounts.BindIdentityAsync(accountId, flow.Proof!.ExternalNamespace!, flow.Proof.ExternalSubject!, requestId, ct);
    }

    // 会话本身有效，因此不返回 401，避免客户端误以为需要刷新或重新登录。
    private static BusinessException InvalidBinding() => new(ErrorCode.OAuthCodeInvalid, "绑定授权无效、已使用或与发起方不符", 400, null);

    public async Task<FlowStarted> SendAdminInvitationCodeAsync(SchoolDirectoryEntry school, AdminInvitationCodeRequest request)
    {
        // 不提示邀请或邮箱是否匹配；真正的核对在接受时与核销同事务完成。
        var recipient = NormalizeRecipient(request.Email);
        if (!recipient.Contains('@')) throw InvalidRecipient();
        await flows.ThrottleAsync(school.Id, AuthFlowScenes.AdminInvitation, recipient);
        return await CreateAndDeliverAsync(new AuthFlow
        {
            Scope = school.Id, Scene = AuthFlowScenes.AdminInvitation, InviteDigest = SchoolDigests.InviteCode(request.InviteCode)
        }, recipient, "MarketOurs - 管理员邀请验证", EmailTemplates.EmailVerification);
    }

    public async Task<AdminInvitationAccepted> AcceptAdminInvitationAsync(SchoolDirectoryEntry school, AcceptAdminInvitationRequest request,
        string? requestId, CancellationToken ct)
    {
        var flow = await flows.ConsumeCodeAsync(school.Id, AuthFlowScenes.AdminInvitation, request.FlowId, request.Email, request.Code, _ => Task.FromResult(false))
                   ?? throw InvalidCode();
        if (flow.InviteDigest != SchoolDigests.InviteCode(request.InviteCode)) throw InvalidCode();
        var profile = new NewAccountProfile(request.Name?.Trim() is { Length: > 0 } name ? name : flow.Recipient!.Split('@')[0],
            (request.Password ?? Guid.NewGuid().ToString("N")).StringToHash());
        var result = await enrollments.EnrollAsync(new EnrollmentCommand(school.Id, RequestIdOf(request.FlowId),
            new IdentityProof { VerifiedEmail = flow.Recipient }, profile)
        {
            InviteCode = request.InviteCode.Trim(), AcceptAdminInvitation = true, AuditRequestId = requestId
        }, ct);
        // 筹备中的学校不开放登录，因此接受邀请不签发会话。
        return new AdminInvitationAccepted(result.MemberId ?? throw new InvalidOperationException("接受管理员邀请后缺少成员身份"),
            result.Role, school.Status);
    }

    public async Task<FlowStarted> StartPasswordResetAsync(SchoolSendCodeRequest request, CancellationToken ct)
    {
        var recipient = NormalizeRecipient(request.Account);
        await RequireCaptchaAsync(request.CaptchaToken);
        await flows.ThrottleAsync(PlatformScope, AuthFlowScenes.PasswordReset, recipient);
        // 唯一的未验证持有人可以在证明联系方式后认领；归属有歧义时同样发码，证明后才说明须由平台处理。
        var account = await accounts.FindRecoverableAsync(recipient, ct);
        var flow = new AuthFlow
        {
            Scope = PlatformScope, Scene = AuthFlowScenes.PasswordReset, Proof = account == null ? null : new IdentityProof { AccountId = account.AccountId }, AccountVersion = account?.AccountVersion
        };
        if (account != null) return await CreateAndDeliverAsync(flow, recipient, "MarketOurs - 重置密码", EmailTemplates.PasswordReset, silent: true);
        // 未知账号返回同样形式的流程，验证码不可能通过。
        return new FlowStarted(await flows.CreateAsync(flow with { Recipient = recipient, CodeHash = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) }, CodeLifetime));
    }

    public async Task ResetPasswordAsync(string flowId, string account, string code, string newPassword, string? requestId, CancellationToken ct)
    {
        var flow = await flows.ConsumeCodeAsync(PlatformScope, AuthFlowScenes.PasswordReset, flowId, account, code, _ => Task.FromResult(false));
        if (flow?.Proof == null || !await accounts.RecoverAsync(flow.Recipient!, flow.Proof.AccountId, flow.AccountVersion ?? 0, newPassword.StringToHash(), requestId, ct))
            throw InvalidCode();
    }

    public async Task ChangePasswordAsync(string accountId, string sessionId, int accountVersion, string currentPassword, string newPassword, string? requestId, CancellationToken ct)
    {
        var account = await accounts.FindByIdAsync(accountId, ct) ?? throw new AuthException(ErrorCode.Unauthorized, "未授权");
        if (!account.IsActive) throw new AuthException(ErrorCode.AccountDisabled, "账号已被停用", 403);
        if (account.SessionVersion != accountVersion) throw new AuthException(ErrorCode.Unauthorized, "请重新登录");
        await flows.CheckPasswordAttemptAsync(accountId);
        if (!DataTool.IsOk(currentPassword, account.PasswordHash))
            throw new MarketOurs.DataAPI.Exceptions.ValidationException(ErrorCode.OldPasswordMismatch, "旧密码错误");
        await accounts.ChangePasswordAsync(accountId, accountVersion, newPassword.StringToHash(), requestId, ct);
        await sessions.KeepAfterPasswordChangeAsync(sessionId, accountId, accountVersion);
    }

    public async Task<FlowStarted> StartContactChangeAsync(string accountId, string contact, CancellationToken ct)
    {
        var recipient = NormalizeRecipient(contact);
        await flows.ThrottleAsync(PlatformScope, AuthFlowScenes.ChangeContact, recipient);
        return await CreateAndDeliverAsync(new AuthFlow
        {
            Scope = PlatformScope, Scene = AuthFlowScenes.ChangeContact, Proof = new IdentityProof { AccountId = accountId }
        }, recipient, "MarketOurs - 验证新的联系方式", EmailTemplates.EmailVerification);
    }

    public async Task ChangeContactAsync(string accountId, string flowId, string contact, string code, string? requestId, CancellationToken ct)
    {
        if ((await flows.GetAsync(PlatformScope, flowId))?.Proof?.AccountId != accountId) throw InvalidCode();
        var recipient = NormalizeRecipient(contact);
        var flow = await flows.ConsumeCodeAsync(PlatformScope, AuthFlowScenes.ChangeContact, flowId, recipient, code, _ => Task.FromResult(false));
        if (flow?.Proof?.AccountId != accountId) throw InvalidCode();
        await accounts.SetVerifiedContactAsync(accountId, recipient, requestId, ct);
    }

    public async Task<FlowStarted> StartUnbindAsync(string accountId, CancellationToken ct)
    {
        var account = await accounts.FindByIdAsync(accountId, ct) ?? throw new AuthException(ErrorCode.Unauthorized, "未授权");
        var recipient = account is { EmailVerified: true, Email.Length: > 0 } ? account.Email
            : account is { PhoneVerified: true, Phone.Length: > 0 } ? account.Phone
            : throw new BusinessException(ErrorCode.PreconditionNotMet, "请先绑定并验证邮箱或手机号", 409, null);
        recipient = SchoolDigests.NormalizeContact(recipient);
        await flows.ThrottleAsync(PlatformScope, AuthFlowScenes.Unbind, recipient);
        return await CreateAndDeliverAsync(new AuthFlow
        {
            Scope = PlatformScope, Scene = AuthFlowScenes.Unbind, Proof = new IdentityProof { AccountId = accountId }
        }, recipient, "MarketOurs - 解绑第三方账号验证码", EmailTemplates.ThirdPartyUnbindCode);
    }

    public async Task UnbindAsync(string accountId, string provider, string flowId, string code, string? requestId, CancellationToken ct)
    {
        var ns = ExternalIdentityModel.NamespaceOf(provider) ?? throw new BusinessException(ErrorCode.UnsupportedOAuthPlatform, "不支持的第三方平台");
        // 先核对归属再消耗：其他账号拿到流程 Id 也不能用于或作废本流程。
        if ((await flows.GetAsync(PlatformScope, flowId))?.Proof?.AccountId != accountId) throw InvalidCode();
        var flow = await flows.ConsumeCodeAsync(PlatformScope, AuthFlowScenes.Unbind, flowId, null, code, _ => Task.FromResult(false));
        if (flow?.Proof?.AccountId != accountId) throw InvalidCode();
        await accounts.UnbindIdentityAsync(accountId, ns, requestId, ct);
    }

    public async Task<TokenDto> LoginPlatformAsync(SchoolPasswordLoginRequest request, CancellationToken ct)
    {
        var account = await VerifyPasswordAsync(request, ct);
        return await sessions.IssuePlatformAsync(account.Id, request.DeviceType, ct, account.SessionVersion);
    }

    public async Task<TokenDto> LoginAccountAsync(SchoolPasswordLoginRequest request, CancellationToken ct)
    {
        var account = await VerifyPasswordAsync(request, ct);
        return await sessions.IssueAccountAsync(account.Id, request.DeviceType, ct, account.SessionVersion);
    }

    /// <summary>身份已验证：已有本校成员直接登录；外校成员提示原学校；其余换取入校凭证。</summary>
    private async Task<AuthOutcome> ResolveAsync(SchoolDirectoryEntry school, IdentityProof proof, AuthFlow profile, string device, CancellationToken ct)
    {
        var match = await enrollments.MatchAsync(proof, null, ct);
        if (match.AccountId != null)
        {
            if (!match.AccountActive) throw new AuthException(ErrorCode.AccountDisabled, "账号已被停用", 403);
            if (await states.FindCurrentSchoolAsync(match.AccountId, ct) is { } current)
            {
                if (current.School.Id != school.Id)
                    return new AuthOutcome(AuthOutcomeStatus.BoundElsewhere, CurrentSchool: new SchoolSummary(current.School.Slug, current.School.Name));
                var tokens = await sessions.IssueSchoolAsync(match.AccountId, school.Id, device, ct, profile.AccountVersion);
                return new AuthOutcome(AuthOutcomeStatus.Authenticated, tokens, (await states.LoadSchoolAsync(match.AccountId, school.Id, ct))?.MemberId);
            }
        }

        var ticket = await flows.CreateAsync(profile with
        {
            Scope = school.Id, Scene = AuthFlowScenes.Ticket, CodeHash = null, Recipient = null,
            Proof = match.AccountId == null ? proof : proof with { AccountId = match.AccountId },
            AccountVersion = match.AccountId == null ? null : profile.AccountVersion ?? (await accounts.FindByIdAsync(match.AccountId, ct))?.SessionVersion
        }, TicketLifetime);
        // 登录时告知客户端实际准入要求，内测期间即使配置了直接进入也必须提供邀请。
        var policy = school.Status == SchoolStatus.Pilot && school.JoinPolicy != SchoolJoinPolicy.Closed
            ? SchoolJoinPolicy.Invite : school.JoinPolicy;
        if (policy == SchoolJoinPolicy.InviteOrReview && match.AccountId != null &&
            await enrollments.ReviewStatusAsync(school.Id, match.AccountId, ct) is { } review)
            return new AuthOutcome(review == JoinReviewStatus.Rejected ? AuthOutcomeStatus.ReviewRejected : AuthOutcomeStatus.ReviewPending,
                Ticket: ticket, JoinPolicy: policy);
        return new AuthOutcome(AuthOutcomeStatus.EnrollmentRequired, Ticket: ticket, JoinPolicy: policy);
    }

    private async Task<AccountCredential> VerifyPasswordAsync(SchoolPasswordLoginRequest request, CancellationToken ct)
    {
        var account = await accounts.FindByContactAsync(request.Account, ct);
        var valid = DataTool.IsOk(request.Password, account?.PasswordHash ?? UnknownAccountHash);
        if (account == null || !valid) throw new AuthException(ErrorCode.InvalidCredentials, "用户不存在或密码错误");
        return account.IsActive ? account : throw new AuthException(ErrorCode.AccountDisabled, "账号已被停用", 403);
    }

    private async Task<FlowStarted> SendAsync(string schoolId, string scene, string luckyScene, string contact, string? captchaToken,
        AuthFlow flow, string subject, string template)
    {
        var recipient = NormalizeRecipient(contact);
        if (luckyVerify?.UsesEmailCode(luckyScene, recipient) == true)
        {
            var id = await flows.CreateAsync(flow with { Recipient = recipient, UsesLuckyVerify = true }, CodeLifetime);
            // 外部挑战在服务端绑定学校、场景与流程，应用标识不能代替学校。
            await luckyVerify.SendEmailCodeAsync(luckyScene, recipient, captchaToken, Binding(schoolId, scene, id));
            return new FlowStarted(id);
        }

        await RequireCaptchaAsync(captchaToken);
        await flows.ThrottleAsync(schoolId, scene, recipient);
        return await CreateAndDeliverAsync(flow, recipient, subject, template);
    }

    private async Task<bool> VerifyLuckyAsync(AuthFlow flow, string luckyScene, string flowId, string code) =>
        luckyVerify != null && await luckyVerify.VerifyEmailCodeAsync(luckyScene, flow.Recipient!, code, Binding(flow.Scope, flow.Scene, flowId));

    private static string Binding(string scope, string scene, string flowId) => $"v2:{scope}:{scene}:{flowId}";

    private async Task<FlowStarted> CreateAndDeliverAsync(AuthFlow flow, string recipient, string subject, string template, bool silent = false)
    {
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        var id = await flows.CreateAsync(flow with
        {
            Recipient = recipient, CodeHash = AuthFlowStore.HashCode(flow.Scope, flow.Scene, recipient, code)
        }, CodeLifetime);
        var sent = false;
        try
        {
            sent = recipient.Contains('@')
                ? await email.SendEmailWithTemplateAsync(recipient, subject, template, new { token = code, name = "" })
                : await sms.RequestAsync("sms.message.send", new UniSmsModel
                {
                    To = recipient, Signature = smsConfig.Signature, TemplateId = "pub_verif_ttl3",
                    TemplateData = new Dictionary<string, object> { ["code"] = code, ["ttl"] = 15 }
                }) is UniResponse { Code: "0" };
        }
        catch (Exception ex)
        {
            logger.LogError("Verification delivery failed. Scene: {Scene}, ErrorType: {ErrorType}", flow.Scene, ex.GetType().Name);
        }

        if (!sent && !silent) throw new BusinessException(ErrorCode.ExternalServiceFailed, "验证码发送失败，请稍后重试", 503, null);
        return new FlowStarted(id);
    }

    private async Task RequireCaptchaAsync(string? token)
    {
        LuckyVerifyClient.RequireCaptcha(token);
        if (!await captcha.ValidateCaptchaTokenAsync(token!))
            throw new BusinessException(ErrorCode.VerificationCodeInvalid, "滑块验证已过期，请重新验证");
    }

    private static NewAccountProfile ProfileOf(AuthFlow flow) => new(
        flow.Name is { Length: > 0 } name ? name : flow.Proof?.VerifiedEmail?.Split('@')[0] ?? "User",
        flow.PasswordHash ?? Guid.NewGuid().ToString("N").StringToHash(), flow.Avatar ?? "");

    private static string NormalizeRecipient(string contact)
    {
        var value = SchoolDigests.NormalizeContact(contact);
        if (value.Contains('@')
                ? !MailAddress.TryCreate(value, out var address) || address.Address != value || value.Count(c => c == '@') != 1
                : !PhonePattern().IsMatch(value))
            throw InvalidRecipient();
        return value;
    }

    private static string RequestIdOf(string flowId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("enroll:" + flowId)));
    private static BusinessException InvalidRecipient() => new(ErrorCode.ParameterFormatError, "邮箱或手机号格式无效", 400, null);
    private static AuthException InvalidCode() => new(ErrorCode.VerificationCodeInvalid, "验证码无效或已过期");
}

/// <summary>第三方登录的发起方校验（PKCE S256）：发起时提交摘要，兑换时提交原值。</summary>
public static partial class OAuthChallenge
{
    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex Format();

    [GeneratedRegex("^[A-Za-z0-9._~-]{43,128}$")]
    private static partial Regex VerifierFormat();

    public static bool IsValid(string? challenge) => challenge != null && Format().IsMatch(challenge);

    public static bool Matches(string? challenge, string? verifier) => IsValid(challenge) && verifier != null && VerifierFormat().IsMatch(verifier) &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(challenge!), Encoding.ASCII.GetBytes(Of(verifier)));

    public static string Of(string verifier) => Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
