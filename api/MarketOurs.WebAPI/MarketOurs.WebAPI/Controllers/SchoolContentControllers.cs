using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Schools;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Mvc;

namespace MarketOurs.WebAPI.Controllers;

/// <summary>新版校内帖子接口。学校由路由 slug 决定，作者为当前成员。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "Post")]
public class SchoolPostController(ISchoolContentService content, ISchoolViewerResolver viewers) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;

    [HttpGet]
    public async Task<ApiResponse<SchoolPage<SchoolPostDto>>> List([FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, [FromQuery] string? tagId = null) =>
        ApiResponse<SchoolPage<SchoolPostDto>>.Success(await content.ListPostsAsync(
            await viewers.ResolveAsync(User, Aborted), page, pageSize, tagId, Aborted), "获取成功");

    [HttpGet("pending")]
    public async Task<ApiResponse<SchoolPage<SchoolPostDto>>> Pending([FromQuery] int page = 1,
        [FromQuery] int pageSize = 20) =>
        ApiResponse<SchoolPage<SchoolPostDto>>.Success(await content.ListPendingPostsAsync(
            await viewers.RequireModeratorAsync(User, Aborted), page, pageSize, Aborted), "获取成功");

    [HttpGet("mine")]
    public async Task<ApiResponse<SchoolPage<SchoolPostDto>>> Mine([FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        ApiResponse<SchoolPage<SchoolPostDto>>.Success(await content.ListMyPostsAsync(
            await viewers.RequireMemberAsync(User, Aborted), page, pageSize, Aborted), "获取成功");

    [HttpGet("search")]
    public async Task<ApiResponse<SchoolPage<SchoolPostDto>>> Search([FromQuery] string? keyword, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, [FromQuery] string? tagId = null) =>
        ApiResponse<SchoolPage<SchoolPostDto>>.Success(await content.SearchPostsAsync(
            await viewers.ResolveAsync(User, Aborted), keyword ?? "", page, pageSize, tagId, Aborted), "获取成功");

    [HttpGet("hot")]
    [RequireSchoolFeature(SchoolFeature.HotList)]
    public async Task<ApiResponse<IReadOnlyList<SchoolPostDto>>> Hot([FromQuery] int count = 10) =>
        ApiResponse<IReadOnlyList<SchoolPostDto>>.Success(await content.ListHotPostsAsync(
            await viewers.ResolveAsync(User, Aborted), count, Aborted), "获取成功");

    /// <summary>切换点赞；与点踩互斥。</summary>
    [HttpPost("{id}/like")]
    public async Task<ApiResponse<LikeToggleResult>> Like(string id) => ApiResponse<LikeToggleResult>.Success(
        await content.ReactToPostAsync(await viewers.RequireMemberAsync(User, Aborted), id, true, Aborted), "操作成功");

    [HttpPost("{id}/dislike")]
    public async Task<ApiResponse<LikeToggleResult>> Dislike(string id) => ApiResponse<LikeToggleResult>.Success(
        await content.ReactToPostAsync(await viewers.RequireMemberAsync(User, Aborted), id, false, Aborted), "操作成功");

    [HttpPut("{id}/tag")]
    public async Task<ApiResponse<SchoolPostDto>> SetTag(string id, [FromBody] SchoolPostTagRequest request) =>
        ApiResponse<SchoolPostDto>.Success(await content.SetPostTagAsync(
            await viewers.RequireModeratorAsync(User, Aborted), id, request.TagId, Aborted), "标签更新成功");

    [HttpGet("{id}")]
    public async Task<ApiResponse<SchoolPostDto>> Get(string id) =>
        ApiResponse<SchoolPostDto>.Success(await content.GetPostAsync(
            await viewers.ResolveAsync(User, Aborted), id, Aborted), "获取成功");

    [HttpGet("{id}/comments")]
    public async Task<ApiResponse<IReadOnlyList<SchoolCommentDto>>> Comments(string id) =>
        ApiResponse<IReadOnlyList<SchoolCommentDto>>.Success(await content.ListCommentsAsync(
            await viewers.ResolveAsync(User, Aborted), id, Aborted), "获取成功");

    [HttpPost]
    public async Task<ApiResponse<SchoolPostDto>> Create([FromBody] SchoolPostRequest request) =>
        ApiResponse<SchoolPostDto>.Success(await content.CreatePostAsync(
            await viewers.RequireMemberAsync(User, Aborted), request, Aborted), "创建成功，正在审核");

    [HttpPut("{id}")]
    public async Task<ApiResponse<SchoolPostDto>> Update(string id, [FromBody] SchoolPostRequest request) =>
        ApiResponse<SchoolPostDto>.Success(await content.UpdatePostAsync(
            await viewers.RequireMemberAsync(User, Aborted), id, request, Aborted), "更新成功，正在重新审核");

    [HttpDelete("{id}")]
    public async Task<ApiResponse> Delete(string id)
    {
        await content.DeletePostAsync(await viewers.RequireMemberAsync(User, Aborted), id, Aborted);
        return ApiResponse.Success("删除成功");
    }

    [HttpPut("{id}/review")]
    public async Task<ApiResponse<SchoolPostDto>> Review(string id, [FromBody] SchoolReviewRequest request) =>
        ApiResponse<SchoolPostDto>.Success(await content.ReviewPostAsync(
            await viewers.RequireModeratorAsync(User, Aborted), id, request, Aborted), "审核成功");
}

/// <summary>新版校内评论接口。</summary>
[ApiController]
[SchoolRoute]
[Route(SchoolResolutionMiddleware.RoutePrefix + "Comment")]
public class SchoolCommentController(ISchoolContentService content, ISchoolViewerResolver viewers) : ControllerBase
{
    private CancellationToken Aborted => HttpContext.RequestAborted;

    [HttpGet("pending")]
    public async Task<ApiResponse<SchoolPage<SchoolCommentDto>>> Pending([FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        ApiResponse<SchoolPage<SchoolCommentDto>>.Success(await content.ListPendingCommentsAsync(
            await viewers.RequireModeratorAsync(User, Aborted), page, pageSize, Aborted), "获取成功");

    [HttpPost("{id}/like")]
    public async Task<ApiResponse<LikeToggleResult>> Like(string id) => ApiResponse<LikeToggleResult>.Success(
        await content.ReactToCommentAsync(await viewers.RequireMemberAsync(User, Aborted), id, true, Aborted), "操作成功");

    [HttpPost("{id}/dislike")]
    public async Task<ApiResponse<LikeToggleResult>> Dislike(string id) => ApiResponse<LikeToggleResult>.Success(
        await content.ReactToCommentAsync(await viewers.RequireMemberAsync(User, Aborted), id, false, Aborted), "操作成功");

    [HttpGet("{id}")]
    public async Task<ApiResponse<SchoolCommentDto>> Get(string id) =>
        ApiResponse<SchoolCommentDto>.Success(await content.GetCommentAsync(
            await viewers.ResolveAsync(User, Aborted), id, Aborted), "获取成功");

    [HttpPost]
    public async Task<ApiResponse<SchoolCommentDto>> Create([FromBody] SchoolCommentRequest request) =>
        ApiResponse<SchoolCommentDto>.Success(await content.CreateCommentAsync(
            await viewers.RequireMemberAsync(User, Aborted), request, Aborted), "创建成功，正在审核");

    [HttpPut("{id}")]
    public async Task<ApiResponse<SchoolCommentDto>> Update(string id, [FromBody] SchoolCommentUpdateRequest request) =>
        ApiResponse<SchoolCommentDto>.Success(await content.UpdateCommentAsync(
            await viewers.RequireMemberAsync(User, Aborted), id, request, Aborted), "更新成功，正在重新审核");

    [HttpDelete("{id}")]
    public async Task<ApiResponse> Delete(string id)
    {
        await content.DeleteCommentAsync(await viewers.RequireMemberAsync(User, Aborted), id, Aborted);
        return ApiResponse.Success("删除成功");
    }

    [HttpPut("{id}/review")]
    public async Task<ApiResponse<SchoolCommentDto>> Review(string id, [FromBody] SchoolReviewRequest request) =>
        ApiResponse<SchoolCommentDto>.Success(await content.ReviewCommentAsync(
            await viewers.RequireModeratorAsync(User, Aborted), id, request, Aborted), "审核成功");
}
