using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Repos;

/// <summary>平台经旧入口执行的高风险操作。</summary>
public sealed record AdminOperation(string ActorAccountId, string Reason, string? RequestId);

public interface IUserRepo
{
    Task<List<UserModel>> GetAllAsync(int pageIndex, int pageSize);
    Task<int> CountAsync();
    Task<List<UserModel>> SearchAsync(string keyword, int pageIndex, int pageSize);
    Task<int> SearchCountAsync(string keyword);
    Task<UserModel?> GetByIdAsync(string id);
    Task<UserModel?> GetByAccountAsync(string account);
    Task UpdateByPlatformAsync(UserModel user, AdminOperation operation);

    /// <summary>按平台账号 ID 查找，仍限于当前学校有成员记录的账号</summary>
    Task<UserModel?> GetByAccountIdAsync(string accountId);

    /// <summary>账号 ID 到当前学校成员 ID 的映射</summary>
    Task<Dictionary<string, string>> GetMemberIdsAsync(IReadOnlyCollection<string> accountIds);
    Task<PublicUserProfileDto?> GetPublicProfileByIdAsync(string id);
    Task<UserModel?> GetByThirdPartyIdAsync(string provider, string providerId);
    Task<List<UserModel>> GetByDateAsync(DateTime before, DateTime after);
    Task<List<PostModel>?> GetPostsAsync(string id);
    Task<List<CommentModel>?> GetCommentsAsync(string id);
    Task<List<PostModel>?> GetLikePostsAsync(string id);
    Task<List<CommentModel>?> GetLikeCommentsAsync(string id);
    Task<List<PostModel>?> GetDislikePostsAsync(string id);
    Task<List<CommentModel>?> GetDislikeCommentsAsync(string id);

    // 关注操作
    Task<List<UserModel>?> GetFollowersAsync(string userId, int pageIndex, int pageSize);
    Task<List<UserModel>?> GetFollowingAsync(string userId, int pageIndex, int pageSize);
    Task<int> GetFollowerCountAsync(string userId);
    Task<int> GetFollowingCountAsync(string userId);
    Task<bool> IsFollowingAsync(string followerId, string followingId);
    Task<List<string>> GetFollowerIdsAsync(string userId);
    Task<List<string>> GetFollowingIdsAsync(string userId);

    // 屏蔽操作
    Task<List<UserModel>?> GetBlockedUsersAsync(string userId);
    Task<bool> IsBlockedAsync(string blockerId, string blockedId);
    Task<List<string>> GetBlockedUserIdsAsync(string userId);
    Task<List<string>> GetBlockedUserIdsByMeAsync(string userId);

    Task CreateAsync(UserModel user);
    Task UpdateAsync(UserModel user);
    Task DeleteAsync(string id);
}

public class UserRepo(IDbContextFactory<MarketContext> factory) : IUserRepo
{
    public async Task<List<UserModel>> GetAllAsync(int pageIndex, int pageSize)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await CurrentMember.Accounts(context)
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<int> CountAsync()
    {
        await using var context = await factory.CreateDbContextAsync();
        return await CurrentMember.Accounts(context).CountAsync();
    }

    public async Task<List<UserModel>> SearchAsync(string keyword, int pageIndex, int pageSize)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await CurrentMember.Accounts(context)
            .AsNoTracking()
            .Where(x => x.Name.Contains(keyword) || x.Email.Contains(keyword) || x.Phone.Contains(keyword))
            .OrderByDescending(x => x.CreatedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<int> SearchCountAsync(string keyword)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await CurrentMember.Accounts(context)
            .Where(x => x.Name.Contains(keyword) || x.Email.Contains(keyword) || x.Phone.Contains(keyword))
            .CountAsync();
    }

    public async Task<UserModel?> GetByIdAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var user = await CurrentMember.Accounts(context, id)
            .AsNoTracking()
            .FirstOrDefaultAsync();
        // 昵称、头像、简介与推送偏好以校内成员为准：新版接口只修改成员，旧入口读到的也必须一致。
        if (user != null && await context.SchoolMembers.AsNoTracking().Where(m => m.Id == id)
                .Select(m => new { m.Name, m.Avatar, m.Info, m.PushSettings }).FirstOrDefaultAsync() is { } member)
            (user.Name, user.Avatar, user.Info, user.PushSettings) = (member.Name, member.Avatar, member.Info, member.PushSettings);
        return user;
    }

    public async Task<UserModel?> GetByAccountAsync(string account)
    {
        if (string.IsNullOrWhiteSpace(account)) return null;

        await using var context = await factory.CreateDbContextAsync();

        // 邮箱按规范化值比较，兼容历史上以大写保存的写法。已验证的持有人优先；他人已验证的联系方式不能由未验证的账号代表。
        var value = MarketOurs.Data.Schools.SchoolDigests.NormalizeContact(account);
        var query = CurrentMember.Accounts(context).AsNoTracking();
        query = value.Contains('@')
            ? query.Where(x => x.Email.ToLower() == value && (x.IsEmailVerified || !context.Users.Any(o => o.Id != x.Id && o.IsEmailVerified && o.Email.ToLower() == value)))
                .OrderByDescending(x => x.IsEmailVerified).ThenByDescending(x => x.Email == account).ThenBy(x => x.Id)
            : query.Where(x => x.Phone == value && (x.IsPhoneVerified || !context.Users.Any(o => o.Id != x.Id && o.IsPhoneVerified && o.Phone == value)))
                .OrderByDescending(x => x.IsPhoneVerified).ThenBy(x => x.Id);
        return await query.FirstOrDefaultAsync();
    }

    public async Task<UserModel?> GetByAccountIdAsync(string accountId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await CurrentMember.Accounts(context).AsNoTracking().FirstOrDefaultAsync(x => x.Id == accountId);
    }

    public async Task<Dictionary<string, string>> GetMemberIdsAsync(IReadOnlyCollection<string> accountIds)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers.AsNoTracking().Where(m => accountIds.Contains(m.AccountId))
            .ToDictionaryAsync(m => m.AccountId, m => m.Id);
    }

    public async Task<PublicUserProfileDto?> GetPublicProfileByIdAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();

        return await context.SchoolMembers
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new PublicUserProfileDto
            {
                Id = x.Id,
                Name = x.Name,
                Role = x.Role == SchoolMemberRole.SchoolAdmin ? "Admin" : "User",
                Avatar = x.Avatar,
                Info = x.Info,
                CreatedAt = x.JoinedAt
            })
            .FirstOrDefaultAsync();
    }

    public async Task<UserModel?> GetByThirdPartyIdAsync(string provider, string providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId)) return null;

        await using var context = await factory.CreateDbContextAsync();

        return provider.ToLower() switch
        {
            "github" => await CurrentMember.Accounts(context).AsNoTracking().FirstOrDefaultAsync(x => x.GithubId == providerId),
            "google" => await CurrentMember.Accounts(context).AsNoTracking().FirstOrDefaultAsync(x => x.GoogleId == providerId),
            "weixin" => await CurrentMember.Accounts(context).AsNoTracking().FirstOrDefaultAsync(x => x.WeixinId == providerId),
            "ours" => await CurrentMember.Accounts(context).AsNoTracking().FirstOrDefaultAsync(x => x.OursId == providerId),
            _ => null
        };
    }

    public async Task<List<UserModel>> GetByDateAsync(DateTime before, DateTime after)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await CurrentMember.Accounts(context)
            .Where(x => x.CreatedAt >= before && x.CreatedAt <= after)
            .ToListAsync();
    }

    public async Task<List<PostModel>?> GetPostsAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Include(x => x.Posts)
            .Where(x => x.Id == id)
            .Select(x => x.Posts)
            .FirstOrDefaultAsync();
    }

    public async Task<List<CommentModel>?> GetCommentsAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Include(x => x.Comments)
            .Where(x => x.Id == id)
            .Select(x => x.Comments)
            .FirstOrDefaultAsync();
    }

    public async Task<List<PostModel>?> GetLikePostsAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Include(x => x.LikePosts)
            .Where(x => x.Id == id)
            .Select(x => x.LikePosts)
            .FirstOrDefaultAsync();
    }

    public async Task<List<CommentModel>?> GetLikeCommentsAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Include(x => x.LikeComments)
            .Where(x => x.Id == id)
            .Select(x => x.LikeComments)
            .FirstOrDefaultAsync();
    }

    public async Task<List<PostModel>?> GetDislikePostsAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Include(x => x.DislikesPosts)
            .Where(x => x.Id == id)
            .Select(x => x.DislikesPosts)
            .FirstOrDefaultAsync();
    }

    public async Task<List<CommentModel>?> GetDislikeCommentsAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Include(x => x.DislikesComments)
            .Where(x => x.Id == id)
            .Select(x => x.DislikesComments)
            .FirstOrDefaultAsync();
    }

    public async Task CreateAsync(UserModel user)
    {
        await using var context = await factory.CreateDbContextAsync();

        var account = string.IsNullOrEmpty(user.Email) ? user.Phone : user.Email;

        if (await context.Users.AnyAsync(x =>
                account.Contains('@') ? x.Email == account : x.Phone == account || x.Name == user.Name))
        {
            throw new BusinessException(ErrorCode.AccountAlreadyExists, "已有相关验证", 409, "账号或用户名已存在");
        }

        user.Id = user.GetHashKey();
        await context.Users.AddAsync(user);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAsync(UserModel user)
    {
        await using var context = await factory.CreateDbContextAsync();
        await CurrentMember.RequireAccountAsync(context, user.Id);
        context.Users.Update(user);
        await context.SaveChangesAsync();
    }

    public async Task UpdateByPlatformAsync(UserModel user, AdminOperation operation)
    {
        await using var context = await factory.CreateDbContextAsync();
        await CurrentMember.RequireAccountAsync(context, user.Id);
        context.Users.Update(user);
        context.AuditEvents.Add(new AuditEventModel
        {
            OperationId = Guid.NewGuid().ToString("N"), SchoolId = context.RequiredSchoolId, ActorAccountId = operation.ActorAccountId, Action = "account.update",
            TargetType = "Account", TargetId = user.Id, Reason = operation.Reason, RequestId = operation.RequestId, Result = AuditResult.Succeeded
        });
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        await using var context = await factory.CreateDbContextAsync();
        var user = await CurrentMember.Accounts(context, id).FirstOrDefaultAsync();
        if (user == null) return;

        await using var transaction = await context.BeginGuardedWriteAsync();
        await CurrentMember.PrepareAccountDeletionAsync(context, user.Id);
        context.Users.Remove(user);
        await context.SaveChangesAsync();
        await transaction!.CommitAsync();
    }

    // 关注相关方法
    public async Task<List<UserModel>?> GetFollowersAsync(string userId, int pageIndex, int pageSize)
    {
        await using var context = await factory.CreateDbContextAsync();
        var members = await context.SchoolMembers
            .AsNoTracking()
            .Where(x => x.Id == userId)
            .SelectMany(x => x.Followers)
            .OrderByDescending(x => x.JoinedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return members.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<List<UserModel>?> GetFollowingAsync(string userId, int pageIndex, int pageSize)
    {
        await using var context = await factory.CreateDbContextAsync();
        var members = await context.SchoolMembers
            .AsNoTracking()
            .Where(x => x.Id == userId)
            .SelectMany(x => x.Following)
            .OrderByDescending(x => x.JoinedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return members.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<int> GetFollowerCountAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Where(x => x.Id == userId)
            .Select(x => x.Followers.Count)
            .FirstOrDefaultAsync();
    }

    public async Task<int> GetFollowingCountAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Where(x => x.Id == userId)
            .Select(x => x.Following.Count)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> IsFollowingAsync(string followerId, string followingId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Where(x => x.Id == followerId)
            .SelectMany(x => x.Following)
            .AnyAsync(u => u.Id == followingId);
    }

    public async Task<List<string>> GetFollowerIdsAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Where(x => x.Id == userId)
            .SelectMany(x => x.Followers)
            .Select(u => u.Id)
            .ToListAsync();
    }

    public async Task<List<string>> GetFollowingIdsAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Where(x => x.Id == userId)
            .SelectMany(x => x.Following)
            .Select(u => u.Id)
            .ToListAsync();
    }

    // 屏蔽相关方法
    public async Task<List<UserModel>?> GetBlockedUsersAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        var members = await context.SchoolMembers
            .AsNoTracking()
            .Where(x => x.Id == userId)
            .SelectMany(x => x.BlockedUsers)
            .ToListAsync();
        return members.Select(m => m.ToProfileView()).ToList();
    }

    public async Task<bool> IsBlockedAsync(string blockerId, string blockedId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Where(x => x.Id == blockerId)
            .SelectMany(x => x.BlockedUsers)
            .AnyAsync(u => u.Id == blockedId);
    }

    public async Task<List<string>> GetBlockedUserIdsAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();

        // 获取用户屏蔽的人 + 屏蔽用户的人（双向屏蔽）
        var blockedByMe = await context.SchoolMembers
            .Where(x => x.Id == userId)
            .SelectMany(x => x.BlockedUsers)
            .Select(u => u.Id)
            .ToListAsync();

        var blockedMe = await context.SchoolMembers
            .Where(x => x.Id == userId)
            .SelectMany(x => x.BlockedBy)
            .Select(u => u.Id)
            .ToListAsync();

        return blockedByMe.Union(blockedMe).Distinct().ToList();
    }

    public async Task<List<string>> GetBlockedUserIdsByMeAsync(string userId)
    {
        await using var context = await factory.CreateDbContextAsync();
        return await context.SchoolMembers
            .Where(x => x.Id == userId)
            .SelectMany(x => x.BlockedUsers)
            .Select(u => u.Id)
            .ToListAsync();
    }
}
