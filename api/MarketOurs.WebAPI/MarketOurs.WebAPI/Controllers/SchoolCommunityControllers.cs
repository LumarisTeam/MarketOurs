using System.ComponentModel.DataAnnotations;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Schools;
using MarketOurs.DataAPI.Services.Storage;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Mvc;

namespace MarketOurs.WebAPI.Controllers;

/// <summary>校内接口公共部分：访问身份一律由会话与数据库得出。</summary>
public abstract class SchoolControllerBase(ISchoolViewerResolver viewers) : ControllerBase
{
    protected CancellationToken Aborted => HttpContext.RequestAborted;
    protected Task<SchoolViewer> ViewerAsync() => viewers.ResolveAsync(User, Aborted);
    protected Task<SchoolViewer> MemberAsync() => viewers.RequireMemberAsync(User, Aborted);
    protected Task<SchoolViewer> ModeratorAsync() => viewers.RequireModeratorAsync(User, Aborted);
    protected Task<SchoolViewer> AdminAsync() => viewers.RequireAdminAsync(User, Aborted);
    protected static ApiResponse<T> Done<T>(T data, string message = "操作成功") => ApiResponse<T>.Success(data, message);
}

/// <summary>入校说明与界面开关。内测学校不在公共目录中，但持有地址的访客可读取这些非敏感字段。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "info")]
public class SchoolInfoController : ControllerBase
{
    public sealed record SchoolInfo(string Slug, string Name, string Description, string Region, string? LogoUrl, SchoolStatus Status,
        SchoolJoinPolicy JoinPolicy, SchoolReadPolicy ReadPolicy, Data.Schools.SchoolFeatures Features);

    [HttpGet]
    public ApiResponse<SchoolInfo> Get()
    {
        var s = HttpContext.RequireSchool();
        return ApiResponse<SchoolInfo>.Success(new SchoolInfo(s.Slug, s.Name, s.Description, s.Region, s.LogoUrl, s.Status, s.JoinPolicy, s.ReadPolicy, s.Features), "获取成功");
    }
}

/// <summary>成员主页、关注与屏蔽。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "members")]
public class SchoolMembersController(ISchoolCommunityService community, ISchoolContentService content, ISchoolViewerResolver viewers) : SchoolControllerBase(viewers)
{
    [HttpGet("{id}")]
    public async Task<ApiResponse<SchoolMemberProfileDto>> Get(string id) => Done(await community.GetProfileAsync(await ViewerAsync(), id, Aborted));

    [HttpPut("me")]
    public async Task<ApiResponse<SchoolMemberProfileDto>> Update([FromBody] SchoolProfileRequest request) =>
        Done(await community.UpdateProfileAsync(await MemberAsync(), request, Aborted));

    [HttpGet("{id}/posts")]
    public async Task<ApiResponse<SchoolPage<SchoolPostDto>>> Posts(string id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Done(await content.ListMemberPostsAsync(await ViewerAsync(), id, page, pageSize, Aborted));

    [HttpGet("{id}/followers")]
    public async Task<ApiResponse<SchoolPage<SchoolAuthorDto>>> Followers(string id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Done(await community.ListRelationsAsync(await MemberAsync(), id, MemberRelation.Followers, page, pageSize, Aborted));

    [HttpGet("{id}/following")]
    public async Task<ApiResponse<SchoolPage<SchoolAuthorDto>>> Following(string id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Done(await community.ListRelationsAsync(await MemberAsync(), id, MemberRelation.Following, page, pageSize, Aborted));

    /// <summary>切换关注状态。</summary>
    [HttpPost("{id}/follow")]
    public async Task<ApiResponse<FollowToggleResult>> Follow(string id) => Done(await community.ToggleFollowAsync(await MemberAsync(), id, Aborted));

    [HttpGet("me/blocks")]
    public async Task<ApiResponse<SchoolPage<SchoolAuthorDto>>> Blocks([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var viewer = await MemberAsync();
        return Done(await community.ListRelationsAsync(viewer, viewer.MemberId!, MemberRelation.Blocked, page, pageSize, Aborted));
    }

    [HttpPut("{id}/block")]
    public async Task<ApiResponse> Block(string id)
    {
        await community.SetBlockedAsync(await MemberAsync(), id, true, Aborted);
        return ApiResponse.Success("屏蔽成功");
    }

    [HttpDelete("{id}/block")]
    public async Task<ApiResponse> Unblock(string id)
    {
        await community.SetBlockedAsync(await MemberAsync(), id, false, Aborted);
        return ApiResponse.Success("已取消屏蔽");
    }
}

public sealed class SchoolTagRequest
{
    [Required, MaxLength(32)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "PostTag")]
public class SchoolPostTagController(ISchoolCommunityService community, ISchoolViewerResolver viewers) : SchoolControllerBase(viewers)
{
    [HttpGet]
    public async Task<ApiResponse<IReadOnlyList<SchoolTagDto>>> List() => Done(await community.ListTagsAsync(await ViewerAsync(), false, Aborted));

    [HttpGet("all")]
    public async Task<ApiResponse<IReadOnlyList<SchoolTagDto>>> All() => Done(await community.ListTagsAsync(await ModeratorAsync(), true, Aborted));

    [HttpPost]
    public async Task<ApiResponse<SchoolTagDto>> Create([FromBody] SchoolTagRequest request) => Done(await community.SaveTagAsync(await AdminAsync(), null, request.Name, true, Aborted));

    [HttpPut("{id}")]
    public async Task<ApiResponse<SchoolTagDto>> Update(string id, [FromBody] SchoolTagRequest request) =>
        Done(await community.SaveTagAsync(await AdminAsync(), id, request.Name, request.IsActive, Aborted));

    [HttpDelete("{id}")]
    public async Task<ApiResponse> Delete(string id)
    {
        await community.DeleteTagAsync(await AdminAsync(), id, Aborted);
        return ApiResponse.Success("删除成功");
    }
}

[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "admin/sensitive-words")]
public class SchoolSensitiveWordController(ISchoolCommunityService community, ISchoolViewerResolver viewers) : SchoolControllerBase(viewers)
{
    [HttpGet]
    public async Task<ApiResponse<IReadOnlyList<SchoolSensitiveWordDto>>> List() => Done(await community.ListWordsAsync(await ModeratorAsync(), Aborted));

    [HttpPost]
    public async Task<ApiResponse<SchoolSensitiveWordDto>> Add([FromBody] SchoolSensitiveWordRequest request) => Done(await community.AddWordAsync(await AdminAsync(), request.Word, Aborted));

    [HttpDelete("{id}")]
    public async Task<ApiResponse> Remove(string id)
    {
        await community.RemoveWordAsync(await AdminAsync(), id, Aborted);
        return ApiResponse.Success("删除成功");
    }
}

/// <summary>本人的站内信、推送偏好与设备。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "Notification")]
public class SchoolNotificationController(ISchoolCommunityService community, INotificationService notifications, ISchoolViewerResolver viewers) : SchoolControllerBase(viewers)
{
    [HttpGet]
    public async Task<ApiResponse<SchoolPage<NotificationDto>>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var viewer = await MemberAsync();
        (page, pageSize) = (Math.Clamp(page, 1, 100_000), Math.Clamp(pageSize, 1, 100));
        var result = await notifications.GetUserNotificationsAsync(viewer.MemberId!, new PaginationParams { PageIndex = page, PageSize = pageSize });
        return Done(new SchoolPage<NotificationDto>(result.Items, result.TotalCount, page, result.PageSize));
    }

    [HttpGet("unread-count")]
    public async Task<ApiResponse<int>> Unread() => Done(await notifications.GetUnreadCountAsync((await MemberAsync()).MemberId!));

    /// <summary>批量已读；任一 ID 不属于本人时整体 404。</summary>
    [HttpPost("read")]
    public async Task<ApiResponse<int>> Read([FromBody] SchoolNotificationReadRequest request) => Done(await community.MarkReadAsync(await MemberAsync(), request.Ids, Aborted));

    [HttpPost("read-all")]
    public async Task<ApiResponse<int>> ReadAll() => Done(await community.MarkReadAsync(await MemberAsync(), null, Aborted));

    [HttpGet("settings")]
    public async Task<ApiResponse<PushSettingsDto>> Settings() => Done(await community.GetPushSettingsAsync(await MemberAsync(), Aborted));

    [HttpPut("settings")]
    public async Task<ApiResponse> UpdateSettings([FromBody] PushSettingsDto settings)
    {
        await community.UpdatePushSettingsAsync(await MemberAsync(), settings, Aborted);
        return ApiResponse.Success("更新成功");
    }

    /// <summary>把推送设备绑定到当前会话。</summary>
    [HttpPut("device")]
    public async Task<ApiResponse> Bind([FromBody] SchoolDeviceRequest request)
    {
        await community.BindDeviceAsync(await MemberAsync(), User.RequireSessionId(), request, Aborted);
        return ApiResponse.Success("绑定成功");
    }

    [HttpDelete("device")]
    public async Task<ApiResponse> Unbind([FromServices] Data.Schools.IDeviceBindingStore devices)
    {
        await MemberAsync();
        await devices.UnbindAsync(User.RequireSessionId(), Aborted);
        return ApiResponse.Success("已解绑");
    }
}

[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "Report")]
public class SchoolReportController(IReportService reports, ISchoolViewerResolver viewers) : SchoolControllerBase(viewers)
{
    [HttpPost]
    public async Task<ApiResponse<ReportDto>> Create([FromBody] CreateReportRequest request) => Done(await reports.CreateAsync((await MemberAsync()).MemberId!, request), "举报已提交");

    [HttpGet]
    public async Task<ApiResponse<SchoolPage<ReportDto>>> List([FromQuery] ReportStatus? status, [FromQuery] ReportTargetType? targetType, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        await ModeratorAsync();
        (page, pageSize) = (Math.Clamp(page, 1, 100_000), Math.Clamp(pageSize, 1, 100));
        var result = await reports.GetAllAsync(status, targetType, new PaginationParams { PageIndex = page, PageSize = pageSize });
        return Done(new SchoolPage<ReportDto>(result.Items, result.TotalCount, page, result.PageSize));
    }

    [HttpPut("{id}/status")]
    public async Task<ApiResponse<ReportDto>> Decide(string id, [FromBody] UpdateReportStatusRequest request) =>
        Done(await reports.UpdateStatusAsync(id, (await ModeratorAsync()).MemberId!, request), "举报状态已更新");
}

/// <summary>教师评价。功能关闭时全部接口返回 404。</summary>
[ApiController]
[SchoolRoute]
[RequireSchoolFeature(SchoolFeature.TeacherReviews)]
[Route(SchoolResolutionMiddleware.RoutePrefix + "TeacherComment")]
public class SchoolTeacherCommentController(ISchoolCommunityService community, ISchoolViewerResolver viewers) : SchoolControllerBase(viewers)
{
    [HttpGet("search")]
    public async Task<ApiResponse<SchoolPage<SchoolTeacherReviewDto>>> Search([FromQuery] string? keyword, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Done(await community.SearchReviewsAsync(await ViewerAsync(), keyword, page, pageSize, Aborted));

    [HttpGet("courses")]
    public async Task<ApiResponse<SchoolPage<CourseCommentSummary>>> Courses([FromQuery] string? keyword, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Done(await community.ListCoursesAsync(await ViewerAsync(), keyword, page, pageSize, Aborted));

    [HttpGet("course/summary")]
    public async Task<ApiResponse<CourseCommentSummary>> Course([FromQuery] string courseName) => Done(await community.GetCourseAsync(await ViewerAsync(), courseName, Aborted));

    [HttpGet("course/comments")]
    public async Task<ApiResponse<SchoolPage<SchoolTeacherReviewDto>>> CourseComments([FromQuery] string courseName, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Done(await community.ListCourseReviewsAsync(await ViewerAsync(), courseName, page, pageSize, Aborted));

    [HttpGet("teacher/summary")]
    public async Task<ApiResponse<TeacherCommentSummary>> Teacher([FromQuery] string teacherName) => Done(await community.GetTeacherAsync(await ViewerAsync(), teacherName, Aborted));

    [HttpGet("member/{memberId}")]
    public async Task<ApiResponse<IReadOnlyList<SchoolTeacherReviewDto>>> Member(string memberId) => Done(await community.ListMemberReviewsAsync(await ViewerAsync(), memberId, Aborted));

    [HttpGet("mine")]
    public async Task<ApiResponse<IReadOnlyList<SchoolTeacherReviewDto>>> Mine()
    {
        var viewer = await MemberAsync();
        return Done(await community.ListMemberReviewsAsync(viewer, viewer.MemberId!, Aborted));
    }

    [HttpGet("pending")]
    public async Task<ApiResponse<SchoolPage<SchoolTeacherReviewDto>>> Pending([FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Done(await community.ListPendingReviewsAsync(await ModeratorAsync(), page, pageSize, Aborted));

    [HttpPost]
    public async Task<ApiResponse<SchoolTeacherReviewDto>> Create([FromBody] CreateTeacherCommentRequest request) => Done(await community.SaveReviewAsync(await MemberAsync(), null, request, Aborted));

    [HttpPut("{id}")]
    public async Task<ApiResponse<SchoolTeacherReviewDto>> Update(string id, [FromBody] CreateTeacherCommentRequest request) => Done(await community.SaveReviewAsync(await MemberAsync(), id, request, Aborted));

    [HttpDelete("{id}")]
    public async Task<ApiResponse> Delete(string id)
    {
        await community.DeleteReviewAsync(await MemberAsync(), id, Aborted);
        return ApiResponse.Success("删除成功");
    }

    [HttpPut("{id}/review")]
    public async Task<ApiResponse<SchoolTeacherReviewDto>> Review(string id, [FromBody] SchoolReviewRequest request) => Done(await community.DecideReviewAsync(await ModeratorAsync(), id, request, Aborted));
}

/// <summary>私有附件。地址经本应用鉴权，响应不进入共享缓存，也不暴露存储地址。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "File")]
public class SchoolFileController(IAttachmentService attachments, ISchoolViewerResolver viewers) : SchoolControllerBase(viewers)
{
    public const string TicketHeader = "X-Upload-Ticket";

    [HttpPost("upload/ticket")]
    public async Task<ApiResponse<UploadTicketDto>> Ticket() => Done(await attachments.IssueTicketAsync(await MemberAsync(), Aborted));

    /// <summary>申请 S3 预签名直传地址；不支持时返回 Supported=false 且不消耗凭证。</summary>
    [HttpPost("upload/presign")]
    public async Task<ApiResponse<PresignedUploadResponseDto>> Presign([FromBody] PresignUploadRequest request) =>
        Done(await attachments.PresignUploadAsync(await MemberAsync(), Request.Headers[TicketHeader].ToString(), request, Aborted));

    /// <summary>客户端直传完成后通知服务端校验并生成缩略图。</summary>
    [HttpPost("upload/confirm")]
    public async Task<ApiResponse<IReadOnlyList<AttachmentDto>>> Confirm([FromBody] ConfirmPresignedUploadRequest request) =>
        Done(await attachments.ConfirmPresignedUploadAsync(await MemberAsync(), request.ConfirmToken, Aborted), "上传成功");

    /// <summary>凭证经请求头传递，避免出现在地址与访问日志中。</summary>
    [HttpPost("upload")]
    [RequestSizeLimit(AttachmentService.MaxFiles * AttachmentService.MaxBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = AttachmentService.MaxFiles * AttachmentService.MaxBytes + 1024 * 1024)]
    public async Task<ApiResponse<IReadOnlyList<AttachmentDto>>> Upload([FromForm(Name = "file")] List<IFormFile> files)
    {
        var viewer = await MemberAsync();
        if (files.Count > AttachmentService.MaxFiles) throw new BusinessException(ErrorCode.ParameterOutOfRange, "图片数量过多", 400, null);
        if (files.Any(f => f.Length > AttachmentService.MaxBytes)) throw new BusinessException(ErrorCode.FileSizeExceeded, "图片超过 10MB", 400, null);
        var contents = new List<(string, MemoryStream)>();
        foreach (var file in files)
        {
            var memory = new MemoryStream();
            await file.CopyToAsync(memory, Aborted);
            contents.Add((file.FileName, memory));
        }

        return Done(await attachments.UploadAsync(viewer, Request.Headers[TicketHeader].ToString(), contents, Aborted), "上传成功");
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, [FromQuery] string? variant = null)
    {
        var content = await attachments.OpenAsync(await ViewerAsync(), id, variant == "thumbnail", Aborted);
        // 即使内容公开也只允许浏览器短时私有缓存，撤审或收紧可见范围后很快失效。
        Response.Headers.CacheControl = content.GuestVisible ? "private, max-age=60" : "private, no-store";
        Response.Headers.Vary = "Authorization";
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        return File(content.Stream, content.ContentType);
    }

    /// <summary>放弃本人尚未使用的上传。</summary>
    [HttpDelete("{id}")]
    public async Task<ApiResponse> Delete(string id)
    {
        await attachments.DeleteAsync(await MemberAsync(), id, Aborted);
        return ApiResponse.Success("删除成功");
    }
}
