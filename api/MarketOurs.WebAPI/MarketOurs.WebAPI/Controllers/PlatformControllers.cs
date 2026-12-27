using MarketOurs.DataAPI.Services.Schools;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketOurs.WebAPI.Controllers;

/// <summary>独立平台会话。平台身份不附带任何校内权限。</summary>
[ApiController]
[PlatformRoute]
[Route("v2/platform/auth")]
public class PlatformAuthController(ISchoolAuthService auth, ISessionService sessions) : ControllerBase
{
    [HttpPost("login")]
    public async Task<ApiResponse<TokenDto>> Login([FromBody] SchoolPasswordLoginRequest request) =>
        ApiResponse<TokenDto>.Success(await auth.LoginPlatformAsync(request, HttpContext.RequestAborted), "登录成功");

    [HttpPost("refresh")]
    public async Task<ApiResponse<TokenDto>> Refresh([FromBody] SessionRefreshRequest request) => ApiResponse<TokenDto>.Success(
        await sessions.RefreshAsync(request.RefreshToken, request.DeviceType, SessionKind.Platform, null, HttpContext.RequestAborted), "刷新成功");

    [HttpPost("logout"), Authorize(Policy = SchoolPolicies.PlatformRead)]
    public async Task<ApiResponse> Logout()
    {
        await sessions.RevokeAsync(User.RequireSessionId());
        return ApiResponse.Success("注销成功");
    }
}

public sealed class CreateSchoolBody
{
    [Required, MaxLength(128)] public string Name { get; set; } = "";
    [Required, MaxLength(64)] public string Slug { get; set; } = "";
    [Required, MaxLength(64)] public string Template { get; set; } = "";
    [Required] public SchoolReadPolicy? ReadPolicy { get; set; }
    [Required] public SchoolJoinPolicy? JoinPolicy { get; set; }
}

public sealed class InitializeSchoolBody
{
    [Required, MaxLength(64)] public string Template { get; set; } = "";
    public int ExpectedVersion { get; set; }
}

public sealed class AdminInvitationBody
{
    [Required, MaxLength(128)] public string Email { get; set; } = "";
    [Required] public DateTime? ExpiresAt { get; set; }
}

public sealed class SchoolTransitionBody
{
    public int ExpectedVersion { get; set; }

    /// <summary>暂停、恢复、归档的原因，或开通的验收记录号。</summary>
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
}

public sealed class RequeueEventsBody
{
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
}

/// <summary>平台学校管理。命令请求必须携带 Idempotency-Key；修改已有学校同时提交 expectedVersion。</summary>
[ApiController]
[PlatformRoute]
[Authorize(Policy = SchoolPolicies.PlatformAdmin)]
[Route("v2/platform/schools")]
public class PlatformSchoolsController(IPlatformSchoolStore schools, ISchoolProvisioningService provisioning, SchoolMonitor monitor, SchoolCreationGate creation) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;

    private PlatformCommand Command => new(User.FindFirstValue("sub")!, Request.Headers["Idempotency-Key"].ToString(), HttpContext.TraceIdentifier);

    [HttpGet]
    public async Task<ApiResponse<IReadOnlyList<PlatformSchoolView>>> List([FromQuery] SchoolStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Ok(await schools.ListAsync(status, page, Math.Clamp(pageSize, 1, 100), Aborted));

    [HttpGet("{id}")]
    public async Task<ApiResponse<PlatformSchoolView>> Get(string id) => Ok(await schools.GetAsync(id, Aborted));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<PlatformSchoolView>>> Create([FromBody] CreateSchoolBody body)
    {
        creation.Require();
        var school = await schools.CreateAsync(Command, new CreateSchoolRequest(body.Name, body.Slug, body.Template, body.ReadPolicy!.Value, body.JoinPolicy!.Value) { ApprovalReference = creation.ApprovalReference!.Trim() }, Aborted);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<PlatformSchoolView>.Success(school, "学校已创建"));
    }

    [HttpPatch("{id}")]
    public async Task<ApiResponse<PlatformSchoolView>> Update(string id, [FromBody] UpdateSchoolRequest body) => Ok(await schools.UpdateAsync(Command, id, body, Aborted));

    [HttpPost("{id}/initialize")]
    public async Task<ActionResult<ApiResponse<ProvisioningView>>> Initialize(string id, [FromBody] InitializeSchoolBody body) =>
        StatusCode(StatusCodes.Status202Accepted, ApiResponse<ProvisioningView>.Success(
            await provisioning.InitializeAsync(Command, id, body.Template, body.ExpectedVersion, Aborted), "初始化已受理"));

    [HttpGet("{id}/operations/{operationId}")]
    public async Task<ApiResponse<ProvisioningView>> Operation(string id, string operationId) => Ok(await schools.GetProvisioningAsync(id, operationId, Aborted));

    [HttpPost("{id}/admin-invitations")]
    public async Task<ApiResponse<InvitationView>> InviteAdmin(string id, [FromBody] AdminInvitationBody body) =>
        Ok(await provisioning.InviteAdminAsync(Command, id, body.Email, body.ExpiresAt!.Value.ToUniversalTime(), Aborted));

    [HttpPost("{id}/pilot")]
    public async Task<ApiResponse<PlatformSchoolView>> Pilot(string id, [FromBody] SchoolTransitionBody body) =>
        Ok(await provisioning.PilotAsync(Command, id, body.ExpectedVersion, body.Reason, Aborted));

    [HttpPost("{id}/activate")]
    public async Task<ApiResponse<PlatformSchoolView>> Activate(string id, [FromBody] SchoolTransitionBody body) =>
        Ok(await provisioning.ActivateAsync(Command, id, body.ExpectedVersion, body.Reason, Aborted));

    [HttpPost("{id}/suspend")]
    public async Task<ApiResponse<PlatformSchoolView>> Suspend(string id, [FromBody] SchoolTransitionBody body) =>
        Ok(await schools.TransitionAsync(Command, id, SchoolStatus.Suspended, body.ExpectedVersion, body.Reason, false, null, Aborted));

    [HttpPost("{id}/resume")]
    public async Task<ApiResponse<PlatformSchoolView>> Resume(string id, [FromBody] SchoolTransitionBody body) =>
        Ok(await schools.TransitionAsync(Command, id, SchoolStatus.Active, body.ExpectedVersion, body.Reason, true, null, Aborted));

    [HttpPost("{id}/archive")]
    public async Task<ApiResponse<PlatformSchoolView>> Archive(string id, [FromBody] SchoolTransitionBody body) =>
        Ok(await schools.TransitionAsync(Command, id, SchoolStatus.Archived, body.ExpectedVersion, body.Reason, false, null, Aborted));

    /// <summary>单校运行状况与告警，只含聚合数字。</summary>
    [HttpGet("{id}/status-report")]
    public async Task<ApiResponse<SchoolStatusReport>> StatusReport(string id) => Ok(await monitor.CheckAsync(id, Aborted));

    /// <summary>只暂停该校的后台消费与外发，校内业务照常。</summary>
    [HttpPost("{id}/delivery/pause")]
    public async Task<ApiResponse<PlatformSchoolView>> PauseDelivery(string id, [FromBody] SchoolTransitionBody body) =>
        Ok(await schools.SetDeliveryPausedAsync(Command, id, true, body.ExpectedVersion, body.Reason, Aborted));

    [HttpPost("{id}/delivery/resume")]
    public async Task<ApiResponse<PlatformSchoolView>> ResumeDelivery(string id, [FromBody] SchoolTransitionBody body) =>
        Ok(await schools.SetDeliveryPausedAsync(Command, id, false, body.ExpectedVersion, body.Reason, Aborted));

    /// <summary>把失败或隔离的事件重新排队；交接结果不明的外发除外。</summary>
    [HttpPost("{id}/events/requeue")]
    public async Task<ApiResponse<int>> RequeueEvents(string id, [FromBody] RequeueEventsBody body) =>
        Ok(await schools.RequeueEventsAsync(Command, id, body.Reason, Aborted));

    [HttpGet("{id}/audit")]
    public async Task<ApiResponse<IReadOnlyList<AuditView>>> Audit(string id, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        Ok(await schools.ListAuditAsync(id, page, Math.Clamp(pageSize, 1, 200), Aborted));

    private static ApiResponse<T> Ok<T>(T data) => ApiResponse<T>.Success(data, "操作成功");
}

public sealed class DecideTransferBody
{
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
    public bool ReviewedSanction { get; set; }
    public bool ReviewedSuspendedSchool { get; set; }
}

public sealed class DecideAppealBody
{
    [Required] public bool? Approve { get; set; }
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
}

public sealed class SetAccountStatusBody
{
    [Required] public bool? IsActive { get; set; }
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
    public bool AcknowledgeLastAdmin { get; set; }
}

public sealed class PlatformResetPasswordBody
{
    [Required, MinLength(6), MaxLength(128)] public string NewPassword { get; set; } = "";
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
}

/// <summary>平台审批、申诉、账号处置与审计。</summary>
[ApiController]
[PlatformRoute]
[Authorize(Policy = SchoolPolicies.PlatformAdmin)]
[Route("v2/platform")]
public class PlatformGovernanceController(ITransferStore transfers, IAccountStore accounts, IPlatformSchoolStore schools) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;
    private string Actor => User.FindFirstValue("sub")!;

    [HttpGet("transfers")]
    public async Task<ApiResponse<IReadOnlyList<TransferView>>> Transfers([FromQuery] TransferRequestStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        ApiResponse<IReadOnlyList<TransferView>>.Success(await transfers.ListAsync(null, status, page, Math.Clamp(pageSize, 1, 100), Aborted), "获取成功");

    [HttpPost("transfers/{id}/approve")]
    public async Task<ActionResult<ApiResponse<TransferView>>> Approve(string id, [FromBody] DecideTransferBody body)
    {
        var result = await transfers.ApproveAsync(Actor, id, new TransferDecision(body.Reason, body.ReviewedSanction, body.ReviewedSuspendedSchool), HttpContext.TraceIdentifier, Aborted);
        return result.Status == TransferRequestStatus.Approved
            ? ApiResponse<TransferView>.Success(result, "已批准转校")
            : Conflict(ApiResponse<TransferView>.Fail(409, DataAPI.Exceptions.ErrorCode.InvalidStateTransition, "入校凭证已过期，申请已关闭，原学校保持不变"));
    }

    [HttpPost("transfers/{id}/reject")]
    public async Task<ApiResponse<TransferView>> Reject(string id, [FromBody] DecideTransferBody body) =>
        ApiResponse<TransferView>.Success(await transfers.RejectAsync(Actor, id, body.Reason, HttpContext.TraceIdentifier, Aborted), "已处理申请");

    [HttpGet("appeals")]
    public async Task<ApiResponse<IReadOnlyList<AppealView>>> Appeals([FromQuery] AccountAppealStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        ApiResponse<IReadOnlyList<AppealView>>.Success(await transfers.ListAppealsAsync(null, status, page, Math.Clamp(pageSize, 1, 100), Aborted), "获取成功");

    [HttpPost("appeals/{id}/decide")]
    public async Task<ApiResponse<AppealView>> DecideAppeal(string id, [FromBody] DecideAppealBody body) =>
        ApiResponse<AppealView>.Success(await transfers.DecideAppealAsync(Actor, id, body.Approve!.Value, body.Reason, HttpContext.TraceIdentifier, Aborted), "已处理申诉");

    [HttpPut("accounts/{id}/status")]
    public async Task<ApiResponse> SetAccountStatus(string id, [FromBody] SetAccountStatusBody body)
    {
        await accounts.SetActiveAsync(Actor, id, body.IsActive!.Value, body.Reason, body.AcknowledgeLastAdmin, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("账号状态已更新");
    }

    [HttpPut("accounts/{id}/password")]
    public async Task<ApiResponse> ResetPassword(string id, [FromBody] PlatformResetPasswordBody body)
    {
        await accounts.ResetPasswordAsync(id, body.NewPassword.StringToHash(), body.Reason, Actor, HttpContext.TraceIdentifier, Aborted);
        return ApiResponse.Success("密码已重置");
    }

    [HttpGet("audit"), Authorize(Policy = SchoolPolicies.PlatformRead)]
    public async Task<ApiResponse<IReadOnlyList<AuditView>>> Audit([FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        ApiResponse<IReadOnlyList<AuditView>>.Success(await schools.ListAuditAsync(null, page, Math.Clamp(pageSize, 1, 200), Aborted), "获取成功");
}
