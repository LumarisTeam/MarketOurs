using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Services;
using Microsoft.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.DataAPI.Repos;

public interface IPostRepo
{
    Task<List<PostModel>> GetAllAsync(int pageIndex, int pageSize, string? tagId = null);
    Task<List<PostDto>> GetAllDtosAsync(int pageIndex, int pageSize, string? tagId = null);
    Task<int> CountAsync(string? tagId = null);
    Task<List<PostDto>> GetAllDtosVisibleToAsync(string requesterUserId,
        int pageIndex, int pageSize, string? tagId = null);
    Task<int> CountVisibleToAsync(string requesterUserId, string? tagId = null);
    Task<List<PostModel>> GetByUserIdAsync(string userId, int pageIndex, int pageSize);
    Task<List<PostDto>> GetByUserDtosAsync(string userId, int pageIndex, int pageSize);
    Task<int> CountByUserIdAsync(string userId);
    Task<List<PostModel>> GetHotAsync(int count);
    Task<List<PostDto>> GetHotDtosAsync(int count);
    Task<PostModel?> GetByIdAsync(string id);
    Task<PostModel?> GetReviewedByIdAsync(string id);

    /// <summary>当前仍已过审的帖子及其更新时间，用于在返回缓存内容前复核。</summary>
    Task<Dictionary<string, DateTime>> GetReviewedRevisionsAsync(IReadOnlyCollection<string> ids);
    Task<List<PostModel>?> GetByDateAsync(DateTime before, DateTime after);
    Task<List<UserModel>?> GetLikeUsersAsync(string id);
    Task<List<UserModel>?> GetLikeUsersAsync(string id, DateTime before, DateTime after);
    Task<List<UserModel>?> GetDislikeUsersAsync(string id);
    Task<List<UserModel>?> GetDislikeUsersAsync(string id, DateTime before, DateTime after);
    Task<UserModel?> GetAuthorAsync(string id);
    Task<List<CommentModel>> GetCommentsAsync(string id, string? requesterUserId, bool isAdmin);
    Task<List<PostModel>> SearchAsync(string keyword, int pageIndex, int pageSize, string? tagId = null);
    Task<List<PostDto>> SearchDtosAsync(string keyword, int pageIndex, int pageSize, string? tagId = null);
    Task<int> SearchCountAsync(string keyword, string? tagId = null);
    Task<List<PostDto>> SearchDtosVisibleToAsync(string keyword,
        string requesterUserId, int pageIndex, int pageSize, string? tagId = null);
    Task<int> SearchCountVisibleToAsync(string keyword, string requesterUserId, string? tagId = null);

    Task CreateAsync(PostModel post);
    Task UpdateAsync(PostModel post);
    Task SetReviewStatusAsync(string id, bool isReview, string? reason = null);
    Task SetTagAsync(string id, string? tagId);

    Task SetLikesAsync(UserModel user, string id);
    Task SetDislikesAsync(UserModel user, string id);
    Task IncrementWatchAsync(string id);
    Task AddWatchCountAsync(string id, int count);
    Task SetAuthorAsync(UserModel user, string id);

    Task DeleteAsync(string id);
    Task DeleteCommentAsync(string id, string commentId);
    Task DeleteLikesAsync(string id, string userId);
    Task DeleteDislikesAsync(string id, string userId);
}

public class PostRepo(IDbContextFactory<MarketContext> factory, HotListConfig hotListConfig) : IPostRepo
{
    private readonly TimeSpan hotListMaxPostAge = hotListConfig.MaxPostAge;

    public async Task<List<PostModel>> GetAllAsync(int pageIndex, int pageSize, string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts
            .AsNoTracking()
            .Include(x => x.Member)
            .Include(x => x.Tag)
            .Where(x => x.IsReview && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId))
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<List<PostDto>> GetAllDtosAsync(int pageIndex, int pageSize, string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await ProjectPostDtos(context.Posts
            .AsNoTracking()
            .Where(x => x.IsReview && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId))
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize))
            .ToListAsync();
    }

    public async Task<int> CountAsync(string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts.CountAsync(x => x.IsReview && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId));
    }

    public async Task<List<PostDto>> GetAllDtosVisibleToAsync(string requesterUserId,
        int pageIndex, int pageSize, string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await ProjectPostDtos(context.Posts
            .AsNoTracking()
            .Where(x => x.IsReview
                && !x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
                && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)
                && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId))
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize))
            .ToListAsync();
    }

    public async Task<int> CountVisibleToAsync(string requesterUserId, string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts.CountAsync(x => x.IsReview
            && !x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
            && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)
            && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId));
    }

    public async Task<List<PostModel>> GetByUserIdAsync(string userId, int pageIndex, int pageSize)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts
            .AsNoTracking()
            .Include(x => x.Member)
            .Include(x => x.Tag)
            .Where(x => x.UserId == userId && x.IsReview)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<List<PostDto>> GetByUserDtosAsync(string userId, int pageIndex, int pageSize)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await ProjectPostDtos(context.Posts
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.IsReview)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize))
            .ToListAsync();
    }

    public async Task<int> CountByUserIdAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts.CountAsync(x => x.UserId == userId && x.IsReview);
    }

    public async Task<List<PostModel>> GetHotAsync(int count)
    {
        await using var context = await factory.CreateDbContextAsync();
        var ids = await HotIdsAsync(context, count);
        var posts = await context.Posts.AsNoTracking().Include(x => x.Member).Include(x => x.Tag)
            .Where(x => ids.Contains(x.Id)).ToListAsync();
        return posts.OrderBy(x => ids.IndexOf(x.Id)).ToList();
    }

    public async Task<List<PostDto>> GetHotDtosAsync(int count)
    {
        await using var context = await factory.CreateDbContextAsync();
        var ids = await HotIdsAsync(context, count);
        var posts = await ProjectPostDtos(context.Posts.AsNoTracking().Where(x => ids.Contains(x.Id))).ToListAsync();
        return posts.OrderBy(x => ids.IndexOf(x.Id)).ToList();
    }

    /// <summary>本校热度排名。先限学校、审核状态与时间窗口，再取前 N 条。</summary>
    private async Task<List<string>> HotIdsAsync(MarketContext context, int count)
    {
        var now = DateTime.UtcNow;
        var earliestCreatedAt = now - hotListMaxPostAge;
        const double gravity = 1.3;
        var candidates = context.Posts.AsNoTracking().Where(x => x.IsReview && x.CreatedAt >= earliestCreatedAt);
        if (context.Database.IsNpgsql())
            return await candidates
                .OrderByDescending(x => (x.Watch + (x.Likes * 3) - (x.Dislikes * 2)) / Math.Pow((now - x.CreatedAt).TotalDays + 2, gravity))
                .ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
                .Take(count).Select(x => x.Id).ToListAsync();

        // SQLite 没有对应的时间差函数：只取窗口内的排序字段，在内存中使用同一公式。
        var rows = await candidates.Select(x => new { x.Id, x.Watch, x.Likes, x.Dislikes, x.CreatedAt }).ToListAsync();
        return rows
            .OrderByDescending(x => (x.Watch + (x.Likes * 3) - (x.Dislikes * 2)) / Math.Pow((now - x.CreatedAt).TotalDays + 2, gravity))
            .ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id, StringComparer.Ordinal)
            .Take(count).Select(x => x.Id).ToList();
    }

    public async Task<PostModel?> GetByIdAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts
            .AsNoTracking()
            .Include(x => x.Member)
            .Include(x => x.Tag)
            .Where(x => x.Id == id)
            .FirstOrDefaultAsync();
    }

    public async Task<PostModel?> GetReviewedByIdAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts
            .AsNoTracking()
            .Include(x => x.Member)
            .Include(x => x.Tag)
            .Where(x => x.Id == id && x.IsReview)
            .FirstOrDefaultAsync();
    }

    public async Task<Dictionary<string, DateTime>> GetReviewedRevisionsAsync(IReadOnlyCollection<string> ids)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts.AsNoTracking().Where(x => ids.Contains(x.Id) && x.IsReview)
            .ToDictionaryAsync(x => x.Id, x => x.UpdatedAt);
    }

    public async Task<List<PostModel>?> GetByDateAsync(DateTime before, DateTime after)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.Posts
            .Where(x => x.CreatedAt >= before && x.CreatedAt <= after)
            .ToListAsync();
    }

    public async Task<List<UserModel>?> GetLikeUsersAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var members = await context.Posts
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.LikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<List<UserModel>?> GetLikeUsersAsync(string id, DateTime before, DateTime after)
    {
        await using var context = await factory.CreateDbContextAsync();
        var members = await context.Posts
            .AsNoTracking()
            .Where(x => x.Id == id && x.CreatedAt >= before && x.CreatedAt <= after)
            .Select(x => x.LikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<List<UserModel>?> GetDislikeUsersAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var members = await context.Posts
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.DislikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<List<UserModel>?> GetDislikeUsersAsync(string id, DateTime before, DateTime after)
    {
        await using var context = await factory.CreateDbContextAsync();
        var members = await context.Posts
            .AsNoTracking()
            .Where(x => x.Id == id && x.CreatedAt >= before && x.CreatedAt <= after)
            .Select(x => x.DislikeUsers)
            .FirstOrDefaultAsync();
        return members?.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<UserModel?> GetAuthorAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var member = await context.Posts
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.Member)
            .FirstOrDefaultAsync();
        return member?.ToProfileView();
    }

    public async Task<List<CommentModel>> GetCommentsAsync(string id, string? requesterUserId, bool isAdmin)
    {
        await using var context = await factory.CreateDbContextAsync();
        var query = context.Commits
            .AsNoTracking()
            .Include(x => x.Member)
            .Where(x => x.PostId == id);

        if (!isAdmin)
        {
            if (string.IsNullOrWhiteSpace(requesterUserId))
            {
                query = query.Where(x => x.IsReview);
            }
            else
            {
                query = query.Where(x => x.IsReview || x.UserId == requesterUserId);
            }
        }

        return await query
            .ToListAsync();
    }

    public async Task<List<PostModel>> SearchAsync(string keyword, int pageIndex, int pageSize, string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        var offset = (pageIndex - 1) * pageSize;

        if (context.Database.IsNpgsql())
        {
            try
            {
                // ParadeDB BM25 全文检索：先按相关性评分排序取出当前页主键，再回填完整实体
                var pageIds = await context.Posts
                    .Where(x => x.IsReview
                        && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                        && (EF.Functions.MatchAny(x.Title, keyword) || EF.Functions.MatchAny(x.Content, keyword)))
                    .Select(x => new { x.Id, Score = EF.Functions.Score(x.Id), x.CreatedAt })
                    .OrderByDescending(x => x.Score)
                    .ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
                    .Skip(offset)
                    .Take(pageSize)
                    .Select(x => x.Id)
                    .ToListAsync();

                if (pageIds.Count == 0)
                {
                    return [];
                }

                var posts = await context.Posts
                    .AsNoTracking()
                    .Include(x => x.Member)
                    .Include(x => x.Tag)
                    .Where(x => pageIds.Contains(x.Id))
                    .ToListAsync();

                return posts.OrderBy(x => pageIds.IndexOf(x.Id)).ToList();
            }
            catch
            {
                return await SearchWithILike(context, keyword, pageIndex, pageSize, tagId);
            }
        }

        return await context.Posts
            .AsNoTracking()
            .Where(x => x.IsReview
                && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                && (x.Title.Contains(keyword) || x.Content.Contains(keyword)))
            .Include(x => x.Member)
            .Include(x => x.Tag)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip(offset)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<List<PostDto>> SearchDtosAsync(string keyword, int pageIndex, int pageSize, string? tagId = null)
    {
        var posts = await SearchAsync(keyword, pageIndex, pageSize, tagId);
        return posts.Select(MapToDto).ToList();
    }

    public async Task<int> SearchCountAsync(string keyword, string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();

        if (context.Database.IsNpgsql())
        {
            try
            {
                return await context.Posts
                    .Where(x => x.IsReview
                        && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                        && (EF.Functions.MatchAny(x.Title, keyword) || EF.Functions.MatchAny(x.Content, keyword)))
                    .AsNoTracking()
                    .CountAsync();
            }
            catch
            {
                return await SearchCountWithILike(context, keyword, tagId);
            }
        }

        return await context.Posts
            .Where(x => x.IsReview
                && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                && (x.Title.Contains(keyword) || x.Content.Contains(keyword)))
            .CountAsync();
    }

    public async Task<List<PostDto>> SearchDtosVisibleToAsync(string keyword,
        string requesterUserId, int pageIndex, int pageSize, string? tagId = null)
    {
        var posts = await SearchVisibleToAsync(keyword, requesterUserId, pageIndex, pageSize, tagId);
        return posts.Select(MapToDto).ToList();
    }

    public async Task<int> SearchCountVisibleToAsync(string keyword, string requesterUserId,
        string? tagId = null)
    {
        await using var context = await factory.CreateDbContextAsync();

        if (context.Database.IsNpgsql())
        {
            try
            {
                return await context.Posts
                    .Where(x => x.IsReview
                        && !x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
                        && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)
                        && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                        && (EF.Functions.MatchAny(x.Title, keyword) || EF.Functions.MatchAny(x.Content, keyword)))
                    .CountAsync();
            }
            catch
            {
                return await SearchCountWithILike(context, keyword, tagId, requesterUserId);
            }
        }

        return await context.Posts.CountAsync(x => x.IsReview
            && !x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
            && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)
            && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
            && (x.Title.Contains(keyword) || x.Content.Contains(keyword)));
    }

    private async Task<List<PostModel>> SearchVisibleToAsync(string keyword,
        string requesterUserId, int pageIndex, int pageSize, string? tagId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var offset = (pageIndex - 1) * pageSize;

        if (context.Database.IsNpgsql())
        {
            try
            {
                var pageIds = await context.Posts
                    .Where(x => x.IsReview
                        && !x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
                        && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)
                        && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                        && (EF.Functions.MatchAny(x.Title, keyword) || EF.Functions.MatchAny(x.Content, keyword)))
                    .Select(x => new { x.Id, Score = EF.Functions.Score(x.Id), x.CreatedAt })
                    .OrderByDescending(x => x.Score)
                    .ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
                    .Skip(offset)
                    .Take(pageSize)
                    .Select(x => x.Id)
                    .ToListAsync();

                if (pageIds.Count == 0) return [];

                var posts = await context.Posts
                    .AsNoTracking()
                    .Include(x => x.Member)
                    .Include(x => x.Tag)
                    .Where(x => pageIds.Contains(x.Id))
                    .ToListAsync();

                return posts.OrderBy(x => pageIds.IndexOf(x.Id)).ToList();
            }
            catch
            {
                return await SearchWithILike(context, keyword, pageIndex, pageSize, tagId, requesterUserId);
            }
        }

        return await context.Posts
            .AsNoTracking()
            .Where(x => x.IsReview
                && !x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
                && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)
                && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                && (x.Title.Contains(keyword) || x.Content.Contains(keyword)))
            .Include(x => x.Member)
            .Include(x => x.Tag)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip(offset)
            .Take(pageSize)
            .ToListAsync();
    }

    /// <summary>关键词按字面匹配，通配符不扩大降级查询的范围。</summary>
    internal static string EscapeLike(string keyword) =>
        keyword.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static Task<List<PostModel>> SearchWithILike(MarketContext context, string keyword, int pageIndex,
        int pageSize, string? tagId, string? requesterUserId = null)
    {
        return context.Posts
            .AsNoTracking()
            .Where(x => x.IsReview
                && (requesterUserId == null || (!x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
                    && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)))
                && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                && EF.Functions.ILike(x.Title + " " + x.Content, "%" + EscapeLike(keyword) + "%", "\\"))
            .Include(x => x.Member)
            .Include(x => x.Tag)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    private static Task<int> SearchCountWithILike(MarketContext context, string keyword, string? tagId,
        string? requesterUserId = null)
    {
        return context.Posts
            .AsNoTracking()
            .Where(x => x.IsReview
                && (requesterUserId == null || (!x.Member.BlockedUsers.Any(member => member.Id == requesterUserId)
                    && !x.Member.BlockedBy.Any(member => member.Id == requesterUserId)))
                && (string.IsNullOrWhiteSpace(tagId) || x.TagId == tagId)
                && EF.Functions.ILike(x.Title + " " + x.Content, "%" + EscapeLike(keyword) + "%", "\\"))
            .CountAsync();
    }

    private static IQueryable<PostDto> ProjectPostDtos(IQueryable<PostModel> query)
    {
        return query.Select(post => new PostDto
        {
            Id = post.Id,
            Title = post.Title,
            Content = post.Content,
            Images = post.Images,
            CreatedAt = post.CreatedAt,
            UpdatedAt = post.UpdatedAt,
            UserId = post.UserId,
            TagId = post.TagId,
            Likes = post.Likes,
            Dislikes = post.Dislikes,
            Watch = post.Watch,
            IpLocation = post.IpLocation,
            IsReview = post.IsReview,
            AiReason = post.AiReason,
            AiReviewedOn = post.AiReviewedOn,
            ReviewedOn = post.ReviewedOn,
            ReviewedBy = post.ReviewedBy,
            Author = new UserSimpleDto
            {
                Id = post.Member.Id,
                Name = post.Member.Name,
                Avatar = post.Member.Avatar
            },
            Tag = post.Tag == null ? null : new PostTagDto
            {
                Id = post.Tag.Id,
                Name = post.Tag.Name,
                IsActive = post.Tag.IsActive,
                CreatedAt = post.Tag.CreatedAt,
                UpdatedAt = post.Tag.UpdatedAt
            }
        });
    }

    private static PostDto MapToDto(PostModel post)
    {
        return new PostDto
        {
            Id = post.Id,
            Title = post.Title,
            Content = post.Content,
            Images = post.Images,
            CreatedAt = post.CreatedAt,
            UpdatedAt = post.UpdatedAt,
            UserId = post.UserId,
            TagId = post.TagId,
            Tag = post.Tag == null ? null : new PostTagDto
            {
                Id = post.Tag.Id,
                Name = post.Tag.Name,
                IsActive = post.Tag.IsActive,
                CreatedAt = post.Tag.CreatedAt,
                UpdatedAt = post.Tag.UpdatedAt
            },
            Author = post.User == null ? null : new UserSimpleDto
            {
                Id = post.User.Id,
                Name = post.User.Name,
                Avatar = post.User.Avatar
            },
            Likes = post.Likes,
            Dislikes = post.Dislikes,
            Watch = post.Watch,
            IpLocation = post.IpLocation,
            IsReview = post.IsReview,
            AiReason = post.AiReason,
            AiReviewedOn = post.AiReviewedOn,
            ReviewedOn = post.ReviewedOn,
            ReviewedBy = post.ReviewedBy
        };
    }

    public async Task CreateAsync(PostModel post)
    {
        await using var context = await factory.CreateDbContextAsync();
        post.Id = post.GetHashKey();

        var entity = new PostModel
        {
            Id = post.Id,
            Title = post.Title,
            Content = post.Content,
            Images = post.Images,
            CreatedAt = post.CreatedAt,
            UpdatedAt = post.UpdatedAt,
            UserId = post.UserId,
            TagId = post.TagId,
            Likes = post.Likes,
            Dislikes = post.Dislikes,
            Watch = post.Watch,
            IpLocation = post.IpLocation,
            IsReview = post.IsReview,
            AiReason = post.AiReason,
            AiReviewedOn = post.AiReviewedOn,
            ReviewedOn = post.ReviewedOn,
            ReviewedBy = post.ReviewedBy
        };

        await context.Posts.AddAsync(entity);
        if (post.RequestReview) SchoolEvents.AddReview(context, SchoolEvents.PostReview, post.Id, post.UserId);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAsync(PostModel post)
    {
        await using var context = await factory.CreateDbContextAsync();
        await using var write = await context.BeginGuardedWriteAsync();
        await context.Posts.Where(x => x.Id == post.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsReview, x => x.IsReview));
        var entity = await context.Posts.FirstOrDefaultAsync(x => x.Id == post.Id);
        if (entity == null)
        {
            return;
        }

        // 旧审核入口：由本校审核员作出的新决定，与状态同事务审计并通知作者。
        if (!post.RequestReview && post.ManualReview && context.Actor is { } reviewer && post.ReviewedBy == reviewer.MemberId)
        {
            context.AuditEvents.Add(new AuditEventModel
            {
                OperationId = Guid.NewGuid().ToString("N"), SchoolId = entity.SchoolId, ActorAccountId = reviewer.AccountId, ActorMemberId = reviewer.MemberId,
                Action = "post.review", TargetType = "Post", TargetId = entity.Id, BeforeState = entity.IsReview ? "Approved" : "Pending",
                AfterState = post.IsReview ? "Approved" : "Pending", Result = AuditResult.Succeeded
            });
            SchoolEvents.AddManualReview(context, entity.UserId, entity.Id, "post", "帖子", entity.Title, entity.IsReview, entity.ReviewedOn, post.IsReview, null);
        }

        entity.Title = post.Title;
        entity.Content = post.Content;
        entity.Images = post.Images;
        entity.CreatedAt = post.CreatedAt;
        entity.UpdatedAt = post.UpdatedAt;
        entity.UserId = post.UserId;
        entity.TagId = post.TagId;
        // 点赞与浏览计数由各自的原子更新维护，不用读取时的旧值覆盖。
        entity.IsReview = post.IsReview;
        entity.AiReason = post.AiReason;
        entity.AiReviewedOn = post.AiReviewedOn;
        entity.ReviewedOn = post.RequestReview ? null : post.ReviewedOn;
        entity.ReviewedBy = post.RequestReview ? null : post.ReviewedBy;
        if (post.RequestReview) SchoolEvents.AddReview(context, SchoolEvents.PostReview, post.Id, entity.UserId);
        await context.SaveChangesAsync();
        if (write != null) await write.CommitAsync();
    }

    public async Task SetReviewStatusAsync(string id, bool isReview, string? reason = null)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.FirstOrDefaultAsync(x => x.Id == id);
        if (post == null)
        {
            return;
        }

        post.IsReview = isReview;
        post.AiReason = isReview ? null : reason;
        post.AiReviewedOn = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }

    public async Task SetTagAsync(string id, string? tagId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.FirstOrDefaultAsync(x => x.Id == id);
        if (post == null)
        {
            return;
        }

        post.TagId = string.IsNullOrWhiteSpace(tagId) ? null : tagId;
        post.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }

    public async Task SetLikesAsync(UserModel user, string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.Include(p => p.LikeUsers).FirstOrDefaultAsync(p => p.Id == id);
        if (post == null) return;

        var member = await CurrentMember.FindByAccountAsync(context, user.Id);
        if (member == null) return;

        if (post.LikeUsers.All(u => u.Id != member.Id))
        {
            post.LikeUsers.Add(member);
            post.Likes++;
            await context.SaveChangesAsync();
        }
    }

    public async Task SetDislikesAsync(UserModel user, string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.Include(p => p.DislikeUsers).FirstOrDefaultAsync(p => p.Id == id);
        if (post == null) return;

        var member = await CurrentMember.FindByAccountAsync(context, user.Id);
        if (member == null) return;

        if (post.DislikeUsers.All(u => u.Id != member.Id))
        {
            post.DislikeUsers.Add(member);
            post.Dislikes++;
            await context.SaveChangesAsync();
        }
    }

    public async Task IncrementWatchAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.FirstOrDefaultAsync(p => p.Id == id);
        if (post != null)
        {
            post.Watch++;
            await context.SaveChangesAsync();
        }
    }

    public async Task AddWatchCountAsync(string id, int count)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.FirstOrDefaultAsync(p => p.Id == id);
        if (post != null)
        {
            post.Watch += count;
            await context.SaveChangesAsync();
        }
    }

    public async Task SetAuthorAsync(UserModel user, string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.FirstOrDefaultAsync(p => p.Id == id);
        if (post == null) return;

        var member = await CurrentMember.FindByAccountAsync(context, user.Id);
        if (member == null) return;

        post.UserId = member.Id;
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.FirstOrDefaultAsync(p => p.Id == id);
        if (post != null)
        {
            context.Posts.Remove(post);
            await context.SaveChangesAsync();
        }
    }

    public async Task DeleteCommentAsync(string id, string commentId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.Include(p => p.Comments).FirstOrDefaultAsync(p => p.Id == id);
        if (post != null)
        {
            var childComment = post.Comments.FirstOrDefault(c => c.Id == commentId);
            if (childComment != null)
            {
                post.Comments.Remove(childComment);
                context.Commits.Remove(childComment);
                await context.SaveChangesAsync();
            }
        }
    }

    public async Task DeleteLikesAsync(string id, string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.Include(p => p.LikeUsers).FirstOrDefaultAsync(p => p.Id == id);
        if (post != null)
        {
            var user = post.LikeUsers.FirstOrDefault(u => u.Id == userId);
            if (user != null)
            {
                post.LikeUsers.Remove(user);
                post.Likes--;
                await context.SaveChangesAsync();
            }
        }
    }

    public async Task DeleteDislikesAsync(string id, string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var post = await context.Posts.Include(p => p.DislikeUsers).FirstOrDefaultAsync(p => p.Id == id);
        if (post != null)
        {
            var user = post.DislikeUsers.FirstOrDefault(u => u.Id == userId);
            if (user != null)
            {
                post.DislikeUsers.Remove(user);
                post.Dislikes--;
                await context.SaveChangesAsync();
            }
        }
    }
}
