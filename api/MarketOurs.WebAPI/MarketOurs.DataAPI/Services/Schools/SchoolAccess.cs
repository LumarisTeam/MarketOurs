using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Services.Schools;

/// <summary>校内可见性与角色要求的唯一实现，列表、详情、搜索、附件与投递复核共用。</summary>
public static class SchoolAccess
{
    /// <summary>可见范围只认目录解析出的策略；没有策略信息时按仅成员可见处理。</summary>
    public static bool CanRead(SchoolContext school, SchoolViewer viewer) =>
        viewer.IsMember || school is { Status: SchoolStatus.Active or SchoolStatus.Pilot, ReadPolicy: SchoolReadPolicy.Public };

    /// <summary>教师评价默认仅校内可见，公开学校也不例外；只有 xauat 保留切换前已约定的公开范围。</summary>
    public static bool CanReadTeacherReviews(SchoolContext school, SchoolViewer viewer) =>
        viewer.IsMember || (school.SchoolId == XauatSchool.Id && CanRead(school, viewer));

    // 游客与外校成员只能看到公开学校的已审核内容；成员另可看到自己的投稿，审核员可看到全部。
    public static IQueryable<PostModel> VisiblePosts(MarketContext context, SchoolContext school, SchoolViewer viewer)
    {
        var posts = context.Posts.AsNoTracking();
        if (!CanRead(school, viewer)) return posts.Where(_ => false);
        if (viewer.CanModerate) return posts;
        var memberId = viewer.MemberId;
        return memberId == null
            ? posts.Where(p => p.IsReview)
            : posts.Where(p => p.IsReview || p.UserId == memberId);
    }

    public static IQueryable<CommentModel> VisibleComments(MarketContext context, SchoolContext school, SchoolViewer viewer)
    {
        var comments = context.Commits.AsNoTracking();
        if (!CanRead(school, viewer)) return comments.Where(_ => false);
        if (viewer.CanModerate) return comments;
        var memberId = viewer.MemberId;
        // 帖子不可见时，其评论同样不可见。
        return memberId == null
            ? comments.Where(c => c.IsReview && c.Post.IsReview)
            : comments.Where(c => (c.IsReview || c.UserId == memberId) && (c.Post.IsReview || c.Post.UserId == memberId));
    }

    /// <summary>已过审且与当前成员没有任一方向屏蔽关系的帖子，用于列表、搜索与热榜。</summary>
    public static IQueryable<PostModel> ListedPosts(MarketContext context, SchoolViewer viewer)
    {
        var posts = context.Posts.AsNoTracking().Where(p => p.IsReview);
        var memberId = viewer.MemberId;
        return memberId == null
            ? posts
            : posts.Where(p => !context.MemberBlocks.Any(b =>
                (b.FromMemberId == memberId && b.ToMemberId == p.UserId) || (b.FromMemberId == p.UserId && b.ToMemberId == memberId)));
    }

    public static void RequireList(SchoolContext school, SchoolViewer viewer)
    {
        if (!CanRead(school, viewer)) RequireMember(viewer);
    }

    public static void RequireMember(SchoolViewer viewer)
    {
        if (viewer.IsMember) return;
        throw viewer.IsForeign
            ? new AuthException(ErrorCode.SchoolMembershipRequired, "仅限本校成员", 403)
            : new AuthException(ErrorCode.Unauthorized, "请先登录本校");
    }

    public static void RequireModerator(SchoolViewer viewer)
    {
        RequireMember(viewer);
        if (!viewer.CanModerate)
            throw new AuthException(ErrorCode.InsufficientPermission, "没有本校审核权限", 403);
    }
}
