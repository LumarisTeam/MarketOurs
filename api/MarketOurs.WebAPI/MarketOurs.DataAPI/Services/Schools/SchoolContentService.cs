using System.Linq.Expressions;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.DataAPI.Services.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;

namespace MarketOurs.DataAPI.Services.Schools;

public interface ISchoolContentService
{
    Task<SchoolPage<SchoolPostDto>> ListPostsAsync(SchoolViewer viewer, int page, int pageSize, string? tagId, CancellationToken ct);
    Task<SchoolPage<SchoolPostDto>> ListPendingPostsAsync(SchoolViewer viewer, int page, int pageSize, CancellationToken ct);

    /// <summary>本人的全部投稿，含待审。</summary>
    Task<SchoolPage<SchoolPostDto>> ListMyPostsAsync(SchoolViewer viewer, int page, int pageSize, CancellationToken ct);
    Task<SchoolPage<SchoolPostDto>> ListMemberPostsAsync(SchoolViewer viewer, string memberId, int page, int pageSize, CancellationToken ct);
    Task<SchoolPage<SchoolPostDto>> SearchPostsAsync(SchoolViewer viewer, string keyword, int page, int pageSize, string? tagId, CancellationToken ct);
    Task<IReadOnlyList<SchoolPostDto>> ListHotPostsAsync(SchoolViewer viewer, int count, CancellationToken ct);
    Task<LikeToggleResult> ReactToPostAsync(SchoolViewer viewer, string id, bool like, CancellationToken ct);
    Task<SchoolPostDto> SetPostTagAsync(SchoolViewer viewer, string id, string? tagId, CancellationToken ct);
    Task<SchoolPage<SchoolCommentDto>> ListPendingCommentsAsync(SchoolViewer viewer, int page, int pageSize, CancellationToken ct);
    Task<LikeToggleResult> ReactToCommentAsync(SchoolViewer viewer, string id, bool like, CancellationToken ct);
    Task<SchoolPostDto> GetPostAsync(SchoolViewer viewer, string id, CancellationToken ct);
    Task<SchoolPostDto> CreatePostAsync(SchoolViewer viewer, SchoolPostRequest request, CancellationToken ct);
    Task<SchoolPostDto> UpdatePostAsync(SchoolViewer viewer, string id, SchoolPostRequest request, CancellationToken ct);
    Task DeletePostAsync(SchoolViewer viewer, string id, CancellationToken ct);
    Task<SchoolPostDto> ReviewPostAsync(SchoolViewer viewer, string id, SchoolReviewRequest request, CancellationToken ct);

    Task<IReadOnlyList<SchoolCommentDto>> ListCommentsAsync(SchoolViewer viewer, string postId, CancellationToken ct);
    Task<SchoolCommentDto> GetCommentAsync(SchoolViewer viewer, string id, CancellationToken ct);
    Task<SchoolCommentDto> CreateCommentAsync(SchoolViewer viewer, SchoolCommentRequest request, CancellationToken ct);
    Task<SchoolCommentDto> UpdateCommentAsync(SchoolViewer viewer, string id, SchoolCommentUpdateRequest request, CancellationToken ct);
    Task DeleteCommentAsync(SchoolViewer viewer, string id, CancellationToken ct);
    Task<SchoolCommentDto> ReviewCommentAsync(SchoolViewer viewer, string id, SchoolReviewRequest request, CancellationToken ct);
}

/// <summary>
/// 新版校内帖子与评论。所有读写都经由绑定学校的会话，他校或不可见的对象统一视为不存在；
///业务写入、附件认领、审计与待审事件在同一事务提交，拒绝时没有任何副作用。读取以数据库为准，只有热榜排名与互动计数来自按校缓存。
/// </summary>
public sealed class SchoolContentService(
    IDbContextFactory<MarketContext> factory,
    ISchoolContextAccessor school,
    IMemoryCache memoryCache,
    IDistributedCache distributedCache,
    ReviewMessageQueue reviewQueue,
    ILikeManager likes,
    IPostRepo postRepo,
    IPostService postService,
    IAttachmentService attachments) : ISchoolContentService
{
    private const int MaxPostImages = 9;
    private const int MaxCommentImages = 3;
    private SchoolKeys Keys => SchoolKeys.For(school);

    private static readonly Expression<Func<PostModel, SchoolPostDto>> ToPost = p => new SchoolPostDto(
        p.Id, p.Title, p.Content, p.Images, new SchoolAuthorDto(p.Member.Id, p.Member.Name, p.Member.Avatar),
        p.TagId, p.Tag == null ? null : p.Tag.Name, p.Likes, p.Dislikes, p.Watch, p.IsReview, p.CreatedAt, p.UpdatedAt) { RejectionReason = p.IsReview ? null : p.AiReason };

    private static readonly Expression<Func<CommentModel, SchoolCommentDto>> ToComment = c => new SchoolCommentDto(
        c.Id, c.PostId, c.ParentCommentId, c.Content, c.Images,
        new SchoolAuthorDto(c.Member.Id, c.Member.Name, c.Member.Avatar),
        c.Likes, c.Dislikes, c.IsReview, c.CreatedAt, c.UpdatedAt) { RejectionReason = c.IsReview ? null : c.AiReason };

    private SchoolContext School => school.Current
        ?? throw new SchoolContextMissingException("没有学校上下文");

    private string SchoolId => School.SchoolId!;

    /// <summary>本校是否先审后发；缺少策略信息时按需要审核处理。</summary>
    private bool ReviewRequired => School.Features?.PostReviewRequired ?? true;

    private async Task RequestReviewAsync(string id, ReviewType type)
    {
        if (ReviewRequired) await reviewQueue.EnqueueAsync(new ReviewMessage(id, type, SchoolId));
    }

    public async Task<SchoolPage<SchoolPostDto>> ListPostsAsync(SchoolViewer viewer, int page, int pageSize,
        string? tagId, CancellationToken ct)
    {
        SchoolAccess.RequireList(School, viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        var query = SchoolAccess.ListedPosts(context, viewer);
        if (!string.IsNullOrWhiteSpace(tagId)) query = query.Where(p => p.TagId == tagId);
        return await PageAsync(query, viewer, page, pageSize, ct);
    }

    public async Task<SchoolPage<SchoolPostDto>> ListPendingPostsAsync(SchoolViewer viewer, int page, int pageSize,
        CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        return await PageAsync(context.Posts.AsNoTracking().Where(p => !p.IsReview), viewer, page, pageSize, ct);
    }

    public async Task<SchoolPage<SchoolPostDto>> ListMyPostsAsync(SchoolViewer viewer, int page, int pageSize, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        var memberId = viewer.MemberId;
        return await PageAsync(context.Posts.AsNoTracking().Where(p => p.UserId == memberId), viewer, page, pageSize, ct);
    }

    public async Task<SchoolPage<SchoolPostDto>> ListMemberPostsAsync(SchoolViewer viewer, string memberId, int page, int pageSize, CancellationToken ct)
    {
        SchoolAccess.RequireList(School, viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        if (!await context.SchoolMembers.AnyAsync(m => m.Id == memberId, ct)) throw new ResourceAccessException(ErrorCode.UserNotFound, "成员不存在");
        return await PageAsync(SchoolAccess.ListedPosts(context, viewer).Where(p => p.UserId == memberId), viewer, page, pageSize, ct);
    }

    public async Task<SchoolPage<SchoolPostDto>> SearchPostsAsync(SchoolViewer viewer, string keyword, int page, int pageSize, string? tagId, CancellationToken ct)
    {
        SchoolAccess.RequireList(School, viewer);
        (page, pageSize) = (Math.Clamp(page, 1, 100_000), Math.Clamp(pageSize, 1, 100));
        keyword = keyword.Trim();
        if (keyword.Length == 0) return new SchoolPage<SchoolPostDto>([], 0, page, pageSize);
        if (keyword.Length > 64) throw new BusinessException(ErrorCode.ParameterOutOfRange, "关键词过长", 400, null);
        // 仓储在排名、计数与分页之前已限定本校、过审与屏蔽关系。
        var (total, found) = viewer.MemberId is { } memberId
            ? (await postRepo.SearchCountVisibleToAsync(keyword, memberId, tagId), await postRepo.SearchDtosVisibleToAsync(keyword, memberId, page, pageSize, tagId))
            : (await postRepo.SearchCountAsync(keyword, tagId), await postRepo.SearchDtosAsync(keyword, page, pageSize, tagId));
        return new SchoolPage<SchoolPostDto>(await LoadInOrderAsync(viewer, found.Select(p => p.Id).ToList(), ct), total, page, pageSize);
    }

    public async Task<IReadOnlyList<SchoolPostDto>> ListHotPostsAsync(SchoolViewer viewer, int count, CancellationToken ct)
    {
        SchoolAccess.RequireList(School, viewer);
        // 缓存只决定名次；内容、审核状态与屏蔽关系重新从数据库取得。
        var ranking = await postService.GetHotAsync(Math.Clamp(count, 1, 50));
        return await LoadInOrderAsync(viewer, ranking.Select(p => p.Id).ToList(), ct);
    }

    private async Task<List<SchoolPostDto>> LoadInOrderAsync(SchoolViewer viewer, List<string> ids, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var posts = await SchoolAccess.ListedPosts(context, viewer).Where(p => ids.Contains(p.Id)).Select(ToPost).ToListAsync(ct);
        return await WithReactionsAsync(viewer, posts.OrderBy(p => ids.IndexOf(p.Id)).ToList());
    }

    public async Task<LikeToggleResult> ReactToPostAsync(SchoolViewer viewer, string id, bool like, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using (var context = await factory.CreateDbContextAsync(ct))
            if (!await SchoolAccess.ListedPosts(context, viewer).AnyAsync(p => p.Id == id, ct)) throw PostNotFound();
        return like ? await likes.SetPostLikeAsync(id, viewer.MemberId!) : await likes.SetPostDislikeAsync(id, viewer.MemberId!);
    }

    public async Task<LikeToggleResult> ReactToCommentAsync(SchoolViewer viewer, string id, bool like, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using (var context = await factory.CreateDbContextAsync(ct))
            if (!await context.Commits.AnyAsync(c => c.Id == id && c.IsReview && c.Post.IsReview &&
                !context.MemberBlocks.Any(b =>
                    (b.FromMemberId == viewer.MemberId && (b.ToMemberId == c.UserId || b.ToMemberId == c.Post.UserId)) ||
                    (b.ToMemberId == viewer.MemberId && (b.FromMemberId == c.UserId || b.FromMemberId == c.Post.UserId))), ct)) throw CommentNotFound();
        return like ? await likes.SetCommentLikeAsync(id, viewer.MemberId!) : await likes.SetCommentDislikeAsync(id, viewer.MemberId!);
    }

    public async Task<SchoolPostDto> SetPostTagAsync(SchoolViewer viewer, string id, string? tagId, CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        var post = await context.Posts.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw PostNotFound();
        var tag = string.IsNullOrWhiteSpace(tagId) ? null
            : await context.PostTags.Where(t => t.Id == tagId).Select(t => t.Id).SingleOrDefaultAsync(ct)
              ?? throw new BusinessException(ErrorCode.ParameterValidationFailed, "标签不存在", 400, null);
        AddAudit(context, viewer, "post.tag", "Post", id, post.TagId ?? "", tag ?? "", null);
        post.TagId = tag;
        post.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);
        await InvalidatePostAsync(id);
        return await ReadPostAsync(context, viewer, id, ct);
    }

    public async Task<SchoolPage<SchoolCommentDto>> ListPendingCommentsAsync(SchoolViewer viewer, int page, int pageSize, CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        (page, pageSize) = (Math.Clamp(page, 1, 100_000), Math.Clamp(pageSize, 1, 100));
        await using var context = await factory.CreateDbContextAsync(ct);
        var query = context.Commits.AsNoTracking().Where(c => !c.IsReview);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Skip((page - 1) * pageSize).Take(pageSize).Select(ToComment).ToListAsync(ct);
        return new SchoolPage<SchoolCommentDto>(items.Select(c => Trim(viewer, c)).ToList(), total, page, pageSize);
    }

    public async Task<SchoolPostDto> GetPostAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var post = await SchoolAccess.VisiblePosts(context, School, viewer).Where(p => p.Id == id).Select(ToPost).SingleOrDefaultAsync(ct)
                   ?? throw PostNotFound();
        if (!post.IsReview) return Trim(viewer, post);
        // 通过可见性校验之后才计数，且语句同样受学校过滤与停校、撤权守卫约束。
        await using var write = await context.BeginGuardedWriteAsync(ct);
        await context.Posts.Where(p => p.Id == id && p.IsReview)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Watch, p => p.Watch + 1), ct);
        await write!.CommitAsync(ct);
        return (await WithReactionsAsync(viewer, [post with { Watch = post.Watch + 1 }])).Single();
    }

    public async Task<SchoolPostDto> CreatePostAsync(SchoolViewer viewer, SchoolPostRequest request, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        var content = (request.Content ?? "").Trim();
        if (string.IsNullOrEmpty(content) && (request.Images == null || request.Images.Count == 0))
            throw new BusinessException(ErrorCode.ParameterValidationFailed, "帖子内容和图片不能同时为空", 400, null);
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid().ToString("N");
        var post = new PostModel
        {
            Id = id,
            Images = await attachments.AttachAsync(context, AttachmentService.PostOwner, id, viewer.MemberId!, request.Images, MaxPostImages, ct),
            Title = request.Title.Trim(),
            Content = content,
            UserId = viewer.MemberId!,
            TagId = await ResolveTagAsync(context, request.TagId, ct),
            IsReview = !ReviewRequired,
            CreatedAt = now,
            UpdatedAt = now
        };
        context.Posts.Add(post);
        if (ReviewRequired) AddReviewRequest(context, "post.review_requested", post.Id, viewer);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        await RequestReviewAsync(post.Id, ReviewType.Post);
        return await ReadPostAsync(context, viewer, post.Id, ct);
    }

    public async Task<SchoolPostDto> UpdatePostAsync(SchoolViewer viewer, string id, SchoolPostRequest request,
        CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        var content = (request.Content ?? "").Trim();
        await using var context = await factory.CreateDbContextAsync(ct);
        var post = await SchoolAccess.VisiblePosts(context, School, viewer).AsTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
                   ?? throw PostNotFound();
        if (post.UserId != viewer.MemberId)
            throw new AuthException(ErrorCode.PostEditDenied, "无权修改他人的帖子", 403);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        var nextImages = request.Images != null
            ? await AttachKeepingLegacyAsync(context, AttachmentService.PostOwner, id, viewer, post.Images, request.Images, MaxPostImages, ct)
            : post.Images;
        if (string.IsNullOrEmpty(content) && nextImages.Count == 0)
            throw new BusinessException(ErrorCode.ParameterValidationFailed, "帖子内容和图片不能同时为空", 400, null);
        post.Images = nextImages;
        post.Title = request.Title.Trim();
        post.Content = content;
        post.TagId = await ResolveTagAsync(context, request.TagId, ct);
        post.IsReview = !ReviewRequired;
        post.ReviewedOn = null;
        post.ReviewedBy = null;
        (post.AiReason, post.AiReviewedOn) = (null, null);
        post.UpdatedAt = DateTime.UtcNow;
        if (ReviewRequired) AddReviewRequest(context, "post.review_requested", post.Id, viewer);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        await InvalidatePostAsync(id);
        await RequestReviewAsync(post.Id, ReviewType.Post);
        return await ReadPostAsync(context, viewer, id, ct);
    }

    public async Task DeletePostAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        var post = await SchoolAccess.VisiblePosts(context, School, viewer).AsTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
                   ?? throw PostNotFound();
        if (post.UserId != viewer.MemberId && !viewer.CanModerate)
            throw new AuthException(ErrorCode.PostDeleteDenied, "无权删除他人的帖子", 403);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        await attachments.ReleaseAsync(context, AttachmentService.CommentOwner, await context.Commits.Where(c => c.PostId == id).Select(c => c.Id).ToListAsync(ct), ct);
        await attachments.ReleaseAsync(context, AttachmentService.PostOwner, [id], ct);
        context.Posts.Remove(post);
        AddAudit(context, viewer, "post.delete", "Post", id, State(post.IsReview), "Deleted", null);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        await InvalidatePostAsync(id);
    }

    public async Task<SchoolPostDto> ReviewPostAsync(SchoolViewer viewer, string id, SchoolReviewRequest request,
        CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        // 先锁定目标行，使并发的相同审核依次裁决，只有真正改变结果的一次通知作者。
        await context.Posts.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsReview, p => p.IsReview), ct);
        var post = await context.Posts.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw PostNotFound();
        if (SchoolEvents.AddManualReview(context, post.UserId, id, "post", "帖子", post.Title, post.IsReview, post.ReviewedOn, request.Approved, request.Reason) || request.Approved)
            post.AiReason = SchoolEvents.ReviewReason(request.Approved, request.Reason);
        AddAudit(context, viewer, "post.review", "Post", id, State(post.IsReview), State(request.Approved), request.Reason);
        post.IsReview = request.Approved;
        post.ReviewedOn = post.UpdatedAt = DateTime.UtcNow;
        post.ReviewedBy = viewer.MemberId;
        await context.SaveChangesAsync(ct);
        if (write != null) await write.CommitAsync(ct);
        await InvalidatePostAsync(id);
        return await ReadPostAsync(context, viewer, id, ct);
    }

    public async Task<IReadOnlyList<SchoolCommentDto>> ListCommentsAsync(SchoolViewer viewer, string postId,
        CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        if (!await SchoolAccess.VisiblePosts(context, School, viewer).AnyAsync(p => p.Id == postId, ct)) throw PostNotFound();
        return await WithReactionsAsync(viewer, await SchoolAccess.VisibleComments(context, School, viewer).Where(c => c.PostId == postId)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Select(ToComment).ToListAsync(ct));
    }

    public async Task<SchoolCommentDto> GetCommentAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var comment = await SchoolAccess.VisibleComments(context, School, viewer).Where(c => c.Id == id).Select(ToComment).SingleOrDefaultAsync(ct)
                      ?? throw CommentNotFound();
        return (await WithReactionsAsync(viewer, [comment])).Single();
    }

    public async Task<SchoolCommentDto> CreateCommentAsync(SchoolViewer viewer, SchoolCommentRequest request,
        CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        var content = (request.Content ?? "").Trim();
        if (string.IsNullOrEmpty(content) && (request.Images == null || request.Images.Count == 0))
            throw new BusinessException(ErrorCode.ParameterValidationFailed, "评论内容和图片不能同时为空", 400, null);
        await using var context = await factory.CreateDbContextAsync(ct);
        if (!await context.Posts.AnyAsync(p => p.Id == request.PostId && p.IsReview, ct)) throw PostNotFound();
        var parentId = string.IsNullOrWhiteSpace(request.ParentCommentId) ? null : request.ParentCommentId;
        if (parentId != null &&
            !await context.Commits.AnyAsync(c => c.Id == parentId && c.PostId == request.PostId && c.IsReview, ct))
            throw new ResourceAccessException(ErrorCode.ParentCommentNotFound, "要回复的评论不存在");

        await using var write = await context.BeginGuardedWriteAsync(ct);
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid().ToString("N");
        var comment = new CommentModel
        {
            Id = id,
            Images = await attachments.AttachAsync(context, AttachmentService.CommentOwner, id, viewer.MemberId!, request.Images, MaxCommentImages, ct),
            PostId = request.PostId,
            ParentCommentId = parentId,
            Content = content,
            UserId = viewer.MemberId!,
            IsReview = !ReviewRequired,
            CreatedAt = now,
            UpdatedAt = now
        };
        context.Commits.Add(comment);
        if (ReviewRequired) AddReviewRequest(context, "comment.review_requested", comment.Id, viewer);
        else await SchoolEvents.AddCommentPublishedAsync(context, comment, ct);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        await RequestReviewAsync(comment.Id, ReviewType.Comment);
        return await ReadCommentAsync(context, viewer, comment.Id, ct);
    }

    public async Task<SchoolCommentDto> UpdateCommentAsync(SchoolViewer viewer, string id,
        SchoolCommentUpdateRequest request, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        var content = (request.Content ?? "").Trim();
        await using var context = await factory.CreateDbContextAsync(ct);
        var comment = await SchoolAccess.VisibleComments(context, School, viewer).AsTracking().SingleOrDefaultAsync(c => c.Id == id, ct)
                      ?? throw CommentNotFound();
        if (comment.UserId != viewer.MemberId)
            throw new AuthException(ErrorCode.CommentEditDenied, "无权修改他人的评论", 403);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        var nextImages = request.Images != null
            ? await AttachKeepingLegacyAsync(context, AttachmentService.CommentOwner, id, viewer, comment.Images, request.Images, MaxCommentImages, ct)
            : comment.Images;
        if (string.IsNullOrEmpty(content) && nextImages.Count == 0)
            throw new BusinessException(ErrorCode.ParameterValidationFailed, "评论内容和图片不能同时为空", 400, null);
        comment.Images = nextImages;
        comment.Content = content;
        comment.IsReview = !ReviewRequired;
        comment.ReviewedOn = null;
        comment.ReviewedBy = null;
        (comment.AiReason, comment.AiReviewedOn) = (null, null);
        comment.UpdatedAt = DateTime.UtcNow;
        if (ReviewRequired) AddReviewRequest(context, "comment.review_requested", id, viewer);
        else await SchoolEvents.AddCommentPublishedAsync(context, comment, ct);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        await InvalidateCommentAsync(id, comment.PostId);
        await RequestReviewAsync(id, ReviewType.Comment);
        return await ReadCommentAsync(context, viewer, id, ct);
    }

    public async Task DeleteCommentAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        var comment = await SchoolAccess.VisibleComments(context, School, viewer).AsTracking().SingleOrDefaultAsync(c => c.Id == id, ct)
                      ?? throw CommentNotFound();
        if (comment.UserId != viewer.MemberId && !viewer.CanModerate)
            throw new AuthException(ErrorCode.CommentDeleteDenied, "无权删除他人的评论", 403);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        await attachments.ReleaseAsync(context, AttachmentService.CommentOwner, await DescendantsAsync(context, id, comment.PostId, ct), ct);
        context.Commits.Remove(comment);
        AddAudit(context, viewer, "comment.delete", "Comment", id, State(comment.IsReview), "Deleted", null);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        await InvalidateCommentAsync(id, comment.PostId);
    }

    public async Task<SchoolCommentDto> ReviewCommentAsync(SchoolViewer viewer, string id, SchoolReviewRequest request,
        CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        await context.Commits.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsReview, c => c.IsReview), ct);
        var comment = await context.Commits.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw CommentNotFound();
        if (SchoolEvents.AddManualReview(context, comment.UserId, id, "comment", "评论", comment.Content, comment.IsReview, comment.ReviewedOn, request.Approved, request.Reason) || request.Approved)
            comment.AiReason = SchoolEvents.ReviewReason(request.Approved, request.Reason);
        AddAudit(context, viewer, "comment.review", "Comment", id, State(comment.IsReview), State(request.Approved),
            request.Reason);
        comment.IsReview = request.Approved;
        comment.ReviewedOn = comment.UpdatedAt = DateTime.UtcNow;
        comment.ReviewedBy = viewer.MemberId;
        if (request.Approved) await SchoolEvents.AddCommentPublishedAsync(context, comment, ct);
        await context.SaveChangesAsync(ct);
        if (write != null) await write.CommitAsync(ct);
        await InvalidateCommentAsync(id, comment.PostId);
        return await ReadCommentAsync(context, viewer, id, ct);
    }

    private async Task<SchoolPage<SchoolPostDto>> PageAsync(IQueryable<PostModel> query, SchoolViewer viewer, int page, int pageSize,
        CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 100_000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(ToPost).ToListAsync(ct);
        return new SchoolPage<SchoolPostDto>(await WithReactionsAsync(viewer, items), total, page, pageSize);
    }

    /// <summary>计数取自本校缓存，个人状态按当前成员单独读取；游客只得到公共字段。</summary>
    private async Task<List<SchoolPostDto>> WithReactionsAsync(SchoolViewer viewer, List<SchoolPostDto> posts)
    {
        if (posts.Count == 0) return posts;
        var ids = posts.Select(p => p.Id).ToArray();
        var liked = await likes.GetPostCountsBatchAsync(ids, Keys.PostLikes, posts.ToDictionary(p => p.Id, p => p.Likes));
        var disliked = await likes.GetPostCountsBatchAsync(ids, Keys.PostDislikes, posts.ToDictionary(p => p.Id, p => p.Dislikes));
        var own = viewer.MemberId is { } memberId
            ? await Task.WhenAll(ids.Select(async id => (Liked: await likes.IsPostLikedAsync(id, memberId), Disliked: await likes.IsPostDislikedAsync(id, memberId))))
            : null;
        return posts.Select((p, i) => Trim(viewer, p with
        {
            Likes = liked.GetValueOrDefault(p.Id, p.Likes), Dislikes = disliked.GetValueOrDefault(p.Id, p.Dislikes),
            IsLiked = own?[i].Liked, IsDisliked = own?[i].Disliked
        })).ToList();
    }

    private async Task<List<SchoolCommentDto>> WithReactionsAsync(SchoolViewer viewer, List<SchoolCommentDto> comments)
    {
        if (comments.Count == 0) return comments;
        var ids = comments.Select(c => c.Id).ToArray();
        var liked = await likes.GetCommentCountsBatchAsync(ids, Keys.CommentLikes, comments.ToDictionary(c => c.Id, c => c.Likes));
        var disliked = await likes.GetCommentCountsBatchAsync(ids, Keys.CommentDislikes, comments.ToDictionary(c => c.Id, c => c.Dislikes));
        var own = viewer.MemberId is { } memberId
            ? await Task.WhenAll(ids.Select(async id => (Liked: await likes.IsCommentLikedAsync(id, memberId), Disliked: await likes.IsCommentDislikedAsync(id, memberId))))
            : null;
        return comments.Select((c, i) => Trim(viewer, c with
        {
            Likes = liked.GetValueOrDefault(c.Id, c.Likes), Dislikes = disliked.GetValueOrDefault(c.Id, c.Dislikes),
            IsLiked = own?[i].Liked, IsDisliked = own?[i].Disliked
        })).ToList();
    }

    private static SchoolPostDto Trim(SchoolViewer viewer, SchoolPostDto post) =>
        viewer.CanModerate || (viewer.MemberId != null && viewer.MemberId == post.Author.Id) ? post : post with { RejectionReason = null };

    private static SchoolCommentDto Trim(SchoolViewer viewer, SchoolCommentDto comment) =>
        viewer.CanModerate || (viewer.MemberId != null && viewer.MemberId == comment.Author.Id) ? comment : comment with { RejectionReason = null };

    private static async Task<SchoolPostDto> ReadPostAsync(MarketContext context, SchoolViewer viewer, string id, CancellationToken ct) =>
        Trim(viewer, await context.Posts.AsNoTracking().Where(p => p.Id == id).Select(ToPost).SingleAsync(ct));

    private static async Task<SchoolCommentDto> ReadCommentAsync(MarketContext context, SchoolViewer viewer, string id, CancellationToken ct) =>
        Trim(viewer, await context.Commits.AsNoTracking().Where(c => c.Id == id).Select(ToComment).SingleAsync(ct));

    /// <summary>修改时允许原样保留内容已有的旧公开图片；新增图片必须是本人的未使用附件。</summary>
    private async Task<List<string>> AttachKeepingLegacyAsync(MarketContext context, string ownerType, string id, SchoolViewer viewer,
        List<string> current, List<string> requested, int maximum, CancellationToken ct)
    {
        var legacy = requested.Where(i => current.Contains(i) && !i.StartsWith("/v2/s/", StringComparison.Ordinal)).Distinct().ToList();
        var attached = await attachments.AttachAsync(context, ownerType, id, viewer.MemberId!, requested.Except(legacy).ToList(), maximum, ct);
        if (legacy.Count + attached.Count > maximum) throw new BusinessException(ErrorCode.ParameterOutOfRange, $"最多 {maximum} 张图片", 400, null);
        return [.. legacy, .. attached];
    }

    /// <summary>数据库会级联删除全部下级回复，其附件须在同一事务内解除引用。</summary>
    private static async Task<List<string>> DescendantsAsync(MarketContext context, string id, string postId, CancellationToken ct)
    {
        var children = (await context.Commits.Where(c => c.PostId == postId && c.ParentCommentId != null)
            .Select(c => new { c.Id, c.ParentCommentId }).ToListAsync(ct)).ToLookup(c => c.ParentCommentId!, c => c.Id);
        var found = new List<string> { id };
        for (var i = 0; i < found.Count; i++) found.AddRange(children[found[i]]);
        return found;
    }

    private static async Task<string?> ResolveTagAsync(MarketContext context, string? tagId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(tagId)) return null;
        return await context.PostTags.Where(t => t.Id == tagId && t.IsActive).Select(t => t.Id).SingleOrDefaultAsync(ct)
               ?? throw new BusinessException(ErrorCode.ParameterValidationFailed, "标签不存在或已停用", 400, null);
    }

    private static void AddReviewRequest(MarketContext context, string type, string targetId, SchoolViewer viewer) =>
        SchoolEvents.AddReview(context, type, targetId, viewer.MemberId);

    private void AddAudit(MarketContext context, SchoolViewer viewer, string action, string targetType, string targetId,
        string before, string after, string? reason) => context.AuditEvents.Add(new AuditEventModel
    {
        OperationId = Guid.NewGuid().ToString("N"),
        SchoolId = SchoolId,
        ActorAccountId = viewer.AccountId,
        ActorMemberId = viewer.MemberId,
        Action = action,
        TargetType = targetType,
        TargetId = targetId,
        BeforeState = before,
        AfterState = after,
        Reason = reason,
        Result = AuditResult.Succeeded
    });

    private static string State(bool reviewed) => reviewed ? "Approved" : "Pending";

    // 新旧入口共用本校缓存键。清除失败不影响正确性：读取缓存前总会向数据库复核。
    private async Task InvalidatePostAsync(string id)
    {
        memoryCache.Remove(Keys.PostMem(id));
        foreach (var count in SchoolKeys.HotSizes) memoryCache.Remove(Keys.HotPostsMem(count));
        await RemoveAsync([Keys.PostDist(id), .. SchoolKeys.HotSizes.Select(Keys.HotPostsDist)]);
    }

    private async Task InvalidateCommentAsync(string id, string postId)
    {
        memoryCache.Remove(Keys.CommentMem(id));
        memoryCache.Remove(Keys.PostComments(postId));
        await RemoveAsync([Keys.CommentDist(id)]);
    }

    private async Task RemoveAsync(string[] keys)
    {
        try
        {
            await Task.WhenAll(keys.Select(k => distributedCache.RemoveAsync(k)));
        }
        catch (Exception ex) when (ex is StackExchange.Redis.RedisException or TimeoutException) { }
    }

    private static ResourceAccessException PostNotFound() => new(ErrorCode.PostNotFound, "帖子不存在");
    private static ResourceAccessException CommentNotFound() => new(ErrorCode.CommentNotFound, "评论不存在");
}
