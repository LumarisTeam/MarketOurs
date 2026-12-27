using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Services;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Repos;

public interface ICommentRepo
{
    public Task<List<CommentModel>> GetAllAsync(int pageIndex, int pageSize, bool includeUnreviewed = false);
    public Task<int> CountAsync(bool includeUnreviewed = false);

    public Task<List<CommentModel>> SearchAsync(string keyword, int pageIndex, int pageSize,
        bool includeUnreviewed = false);

    public Task<int> SearchCountAsync(string keyword, bool includeUnreviewed = false);
    public Task<CommentModel?> GetByIdAsync(string id);
    public Task<CommentModel?> GetReviewedByIdAsync(string id);
    public Task<List<CommentModel>?> GetByDateAsync(DateTimeOffset before, DateTimeOffset after);
    public Task<List<UserModel>?> GetLikeUsersAsync(string id);
    public Task<List<UserModel>?> GetLikeUsersAsync(string id, DateTime before, DateTime after);
    public Task<List<UserModel>?> GetDislikeUsersAsync(string id);
    public Task<List<UserModel>?> GetDislikeUsersAsync(string id, DateTime before, DateTime after);
    public Task<UserModel?> GetAuthorAsync(string id);
    public Task<List<CommentModel>?> GetCommentsAsync(string id);

    /// <summary>
    /// 批量获取指定用户在某帖子下点赞/点踩的评论 ID 集合（替代逐条判断，避免 N+1 查询）
    /// </summary>
    public Task<(HashSet<string> Liked, HashSet<string> Disliked)> GetUserCommentReactionsAsync(
        string postId, string userId);

    public Task CreateAsync(CommentModel comment);

    public Task UpdateAsync(UserModel user);

    public Task UpdateAsync(CommentModel comment);
    public Task SetReviewStatusAsync(string id, bool isReview, string? reason = null);

    public Task SetLikesAsync(UserModel user, string id);
    public Task SetDislikesAsync(UserModel user, string id);
    public Task SetComment(UserModel user, string id);

    public Task DeleteAsync(string id);
    public Task DeleteCommentAsync(string id, string commentId);
    public Task DeleteLikesAsync(string id, string userId);
    public Task DeleteDislikesAsync(string id, string userId);
}

public class CommentRepo(IDbContextFactory<MarketContext> factory) : ICommentRepo
{
    public async Task<List<CommentModel>> GetAllAsync(int pageIndex, int pageSize, bool includeUnreviewed = false)
    {
        await using var context = await factory.CreateDbContextAsync();

        var query = context.Commits
            .AsNoTracking()
            .Include(x => x.Member)
            .AsQueryable();

        if (!includeUnreviewed)
        {
            query = query.Where(x => x.IsReview);
        }

        return await query
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<int> CountAsync(bool includeUnreviewed = false)
    {
        await using var context = await factory.CreateDbContextAsync();
        var query = context.Commits.AsQueryable();
        if (!includeUnreviewed)
        {
            query = query.Where(x => x.IsReview);
        }

        return await query.CountAsync();
    }

    public async Task<List<CommentModel>> SearchAsync(string keyword, int pageIndex, int pageSize,
        bool includeUnreviewed = false)
    {
        await using var context = await factory.CreateDbContextAsync();

        IQueryable<CommentModel> query = context.Commits
            .AsNoTracking()
            .Include(x => x.Member)
            .Include(x => x.Post)
            .Where(x => x.Content.Contains(keyword));

        if (!includeUnreviewed)
        {
            query = query.Where(x => x.IsReview);
        }

        return await query
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<int> SearchCountAsync(string keyword, bool includeUnreviewed = false)
    {
        await using var context = await factory.CreateDbContextAsync();
        var query = context.Commits.Where(x => x.Content.Contains(keyword));
        if (!includeUnreviewed)
        {
            query = query.Where(x => x.IsReview);
        }

        return await query.CountAsync();
    }

    public async Task<CommentModel?> GetByIdAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();

        return await context.Commits
            .AsNoTracking()
            .Include(x => x.Member)
            .Where(x => x.Id == id)
            .FirstOrDefaultAsync();
    }

    public async Task<CommentModel?> GetReviewedByIdAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();

        return await context.Commits
            .AsNoTracking()
            .Include(x => x.Member)
            .Where(x => x.Id == id && x.IsReview)
            .FirstOrDefaultAsync();
    }

    public async Task<List<CommentModel>?> GetByDateAsync(DateTimeOffset before, DateTimeOffset after)
    {
        await using var context = await factory.CreateDbContextAsync();

        return await context.Commits.Where(x => x.CreatedAt >= before && x.CreatedAt <= after).ToListAsync();
    }

    public async Task<List<UserModel>?> GetLikeUsersAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();

        var members = await context.Commits
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.LikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<List<UserModel>?> GetLikeUsersAsync(string id, DateTime before, DateTime after)
    {
        await using var context = await factory.CreateDbContextAsync();

        var members = await context.Commits
            .AsNoTracking()
            .Where(x => x.Id == id && x.CreatedAt >= before && x.CreatedAt <= after)
            .Select(x => x.LikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<List<UserModel>?> GetDislikeUsersAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();

        var members = await context.Commits
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.DislikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<List<UserModel>?> GetDislikeUsersAsync(string id, DateTime before, DateTime after)
    {
        await using var context = await factory.CreateDbContextAsync();

        var members = await context.Commits
            .AsNoTracking()
            .Where(x => x.Id == id && x.CreatedAt >= before && x.CreatedAt <= after)
            .Select(x => x.DislikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<UserModel?> GetAuthorAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();

        var member = await context.Commits
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.Member)
            .FirstOrDefaultAsync();
        return member?.ToProfileView();
    }

    public async Task<List<CommentModel>?> GetCommentsAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();

        return await context.Commits
            .Include(x => x.Comments)
            .Where(x => x.Id == id)
            .Select(x => x.Comments)
            .FirstOrDefaultAsync();
    }

    public async Task<(HashSet<string> Liked, HashSet<string> Disliked)> GetUserCommentReactionsAsync(
        string postId, string userId)
    {
        await using var context = await factory.CreateDbContextAsync();

        // 一次性查出该用户在此帖子下点赞的评论 ID（多对多关系表 JOIN，单次往返）
        var likedIds = await context.Commits
            .AsNoTracking()
            .Where(c => c.PostId == postId && c.LikeUsers.Any(u => u.Id == userId))
            .Select(c => c.Id)
            .ToListAsync();

        var dislikedIds = await context.Commits
            .AsNoTracking()
            .Where(c => c.PostId == postId && c.DislikeUsers.Any(u => u.Id == userId))
            .Select(c => c.Id)
            .ToListAsync();

        return (likedIds.ToHashSet(), dislikedIds.ToHashSet());
    }

    public async Task CreateAsync(CommentModel comment)
    {
        await using var context = await factory.CreateDbContextAsync();
        comment.Id = comment.GetHashKey();
        context.Commits.Add(comment);
        if (comment.RequestReview) SchoolEvents.AddReview(context, SchoolEvents.CommentReview, comment.Id, comment.UserId);
        else if (comment.IsReview) await SchoolEvents.AddCommentPublishedAsync(context, comment);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAsync(UserModel user)
    {
        await using var context = await factory.CreateDbContextAsync();
        context.Users.Update(user);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAsync(CommentModel comment)
    {
        await using var context = await factory.CreateDbContextAsync();
        await using var write = await context.BeginGuardedWriteAsync();
        await context.Commits.Where(x => x.Id == comment.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsReview, x => x.IsReview));
        var entity = await context.Commits.FirstOrDefaultAsync(x => x.Id == comment.Id);
        if (entity == null) return;

        if (!comment.RequestReview && comment.ManualReview && context.Actor is { } reviewer && comment.ReviewedBy == reviewer.MemberId)
        {
            context.AuditEvents.Add(new AuditEventModel
            {
                OperationId = Guid.NewGuid().ToString("N"), SchoolId = entity.SchoolId, ActorAccountId = reviewer.AccountId, ActorMemberId = reviewer.MemberId,
                Action = "comment.review", TargetType = "Comment", TargetId = entity.Id, BeforeState = entity.IsReview ? "Approved" : "Pending",
                AfterState = comment.IsReview ? "Approved" : "Pending", Result = AuditResult.Succeeded
            });
            SchoolEvents.AddManualReview(context, entity.UserId, entity.Id, "comment", "评论", entity.Content, entity.IsReview, entity.ReviewedOn, comment.IsReview, null);
        }

        entity.Content = comment.Content;
        entity.Images = comment.Images;
        entity.IpLocation = comment.IpLocation;
        entity.IsReview = comment.IsReview;
        entity.AiReason = comment.AiReason;
        entity.AiReviewedOn = comment.AiReviewedOn;
        entity.ReviewedOn = comment.RequestReview ? null : comment.ReviewedOn;
        entity.ReviewedBy = comment.RequestReview ? null : comment.ReviewedBy;
        entity.UpdatedAt = comment.UpdatedAt;
        if (comment.RequestReview) SchoolEvents.AddReview(context, SchoolEvents.CommentReview, comment.Id, entity.UserId);
        else if (entity.IsReview) await SchoolEvents.AddCommentPublishedAsync(context, entity);
        await context.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
    }

    public async Task SetReviewStatusAsync(string id, bool isReview, string? reason = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.FirstOrDefaultAsync(c => c.Id == id);
        if (comment == null)
        {
            return;
        }

        comment.IsReview = isReview;
        comment.AiReason = isReview ? null : reason;
        comment.AiReviewedOn = DateTime.UtcNow;
        comment.UpdatedAt = DateTime.UtcNow;
        if (isReview) await SchoolEvents.AddCommentPublishedAsync(context, comment);
        await context.SaveChangesAsync();
    }

    public async Task SetLikesAsync(UserModel user, string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.Include(c => c.LikeUsers).FirstOrDefaultAsync(c => c.Id == id);
        if (comment == null) return;

        var member = await CurrentMember.FindByAccountAsync(context, user.Id);
        if (member == null) return;

        if (comment.LikeUsers.All(u => u.Id != member.Id))
        {
            comment.LikeUsers.Add(member);
            comment.Likes++;
            await context.SaveChangesAsync();
        }
    }

    public async Task SetDislikesAsync(UserModel user, string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.Include(c => c.DislikeUsers).FirstOrDefaultAsync(c => c.Id == id);
        if (comment == null) return;

        var member = await CurrentMember.FindByAccountAsync(context, user.Id);
        if (member == null) return;

        if (comment.DislikeUsers.All(u => u.Id != member.Id))
        {
            comment.DislikeUsers.Add(member);
            comment.Dislikes++;
            await context.SaveChangesAsync();
        }
    }

    public async Task SetComment(UserModel user, string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.FirstOrDefaultAsync(c => c.Id == id);
        if (comment == null) return;

        var member = await CurrentMember.FindByAccountAsync(context, user.Id);
        if (member == null) return;

        comment.UserId = member.Id;
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.FirstOrDefaultAsync(c => c.Id == id);
        if (comment != null)
        {
            context.Commits.Remove(comment);
            await context.SaveChangesAsync();
        }
    }

    public async Task DeleteCommentAsync(string id, string commentId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.Include(c => c.Comments).FirstOrDefaultAsync(c => c.Id == id);
        if (comment != null)
        {
            var childComment = comment.Comments.FirstOrDefault(c => c.Id == commentId);
            if (childComment != null)
            {
                comment.Comments.Remove(childComment);
                context.Commits.Remove(childComment);
                await context.SaveChangesAsync();
            }
        }
    }

    public async Task DeleteLikesAsync(string id, string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.Include(c => c.LikeUsers).FirstOrDefaultAsync(c => c.Id == id);
        if (comment != null)
        {
            var user = comment.LikeUsers.FirstOrDefault(u => u.Id == userId);
            if (user != null)
            {
                comment.LikeUsers.Remove(user);
                comment.Likes--;
                await context.SaveChangesAsync();
            }
        }
    }

    public async Task DeleteDislikesAsync(string id, string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var comment = await context.Commits.Include(c => c.DislikeUsers).FirstOrDefaultAsync(c => c.Id == id);
        if (comment != null)
        {
            var user = comment.DislikeUsers.FirstOrDefault(u => u.Id == userId);
            if (user != null)
            {
                comment.DislikeUsers.Remove(user);
                comment.Dislikes--;
                await context.SaveChangesAsync();
            }
        }
    }
}
