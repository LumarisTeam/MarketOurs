using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Data.Schools;

/// <summary>会话对应的当前数据库状态。每次受限请求重新读取，撤权不依赖令牌自然过期。</summary>
public sealed record SessionState(
    string AccountId, string AccountName, bool AccountActive, int AccountVersion,
    string? SchoolId, string? SchoolSlug, SchoolStatus? SchoolStatus, int SchoolEpoch,
    string? MemberId, string? MemberName, SchoolMemberStatus? MemberStatus, SchoolMemberRole? MemberRole, int AccessVersion,
    PlatformRole? PlatformRole);

public interface ISessionStateStore
{
    /// <summary>账号在指定学校的成员状态。没有成员记录时成员字段为空。</summary>
    Task<SessionState?> LoadSchoolAsync(string accountId, string schoolId, CancellationToken cancellationToken = default);

    /// <summary>账号状态与有效平台角色，不含任何学校信息。</summary>
    Task<SessionState?> LoadAccountAsync(string accountId, CancellationToken cancellationToken = default);

    /// <summary>账号当前绑定的学校，只在身份验证完成后用于提示。</summary>
    Task<(SchoolDirectoryEntry School, SchoolMemberStatus Status)?> FindCurrentSchoolAsync(string accountId, CancellationToken cancellationToken = default);
}

public sealed class SessionStateStore(MarketContextPool pool) : ISessionStateStore
{
    public async Task<SessionState?> LoadSchoolAsync(string accountId, string schoolId, CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeasePlatformRead();
        return await (from user in context.Users.AsNoTracking()
            where user.Id == accountId
            from school in context.Schools.Where(s => s.Id == schoolId)
            from member in context.SchoolMembers.IgnoreQueryFilters()
                .Where(m => m.SchoolId == schoolId && m.AccountId == user.Id).DefaultIfEmpty()
            select new SessionState(user.Id, user.Name, user.IsActive, user.SessionVersion,
                school.Id, school.Slug, school.Status, school.SessionEpoch,
                member == null ? null : member.Id, member == null ? null : member.Name,
                member == null ? null : member.Status, member == null ? null : member.Role,
                member == null ? 0 : member.AccessVersion, null)).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<SessionState?> LoadAccountAsync(string accountId, CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeasePlatformRead();
        var user = await context.Users.AsNoTracking().Where(u => u.Id == accountId)
            .Select(u => new { u.Id, u.Name, u.IsActive, u.SessionVersion }).SingleOrDefaultAsync(cancellationToken);
        if (user == null) return null;
        var roles = await context.PlatformRoles.AsNoTracking()
            .Where(r => r.AccountId == accountId && r.RevokedAt == null).Select(r => r.Role).ToListAsync(cancellationToken);
        PlatformRole? role = roles.Contains(PlatformRole.PlatformAdmin) ? PlatformRole.PlatformAdmin
            : roles.Contains(PlatformRole.PlatformAuditor) ? PlatformRole.PlatformAuditor : null;
        return new SessionState(user.Id, user.Name, user.IsActive, user.SessionVersion,
            null, null, null, 0, null, null, null, null, 0, role);
    }

    public async Task<(SchoolDirectoryEntry School, SchoolMemberStatus Status)?> FindCurrentSchoolAsync(string accountId,
        CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeasePlatformRead();
        var member = await SchoolStoreSupport.CurrentMembershipAsync(context, accountId, cancellationToken);
        if (member == null) return null;
        var school = await context.Schools.AsNoTracking().SingleAsync(s => s.Id == member.SchoolId, cancellationToken);
        return (SchoolDirectory.ToEntry(school), member.Status);
    }
}
