using System.Security.Claims;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services.Schools;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.WebAPI.Schools;

public static class SchoolClaims
{
    public const string SchoolId = DataAPI.Services.Accounts.SessionClaims.SchoolId;
    public const string MemberId = DataAPI.Services.Accounts.SessionClaims.MemberId;
}

public interface ISchoolViewerResolver
{
    /// <summary>按目标学校计算访问身份。外校成员与没有学校声明的旧令牌一律按游客读取。</summary>
    Task<SchoolViewer> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);

    /// <summary>要求本校有效成员：没有本校会话为 401，已登录外校为 403。</summary>
    Task<SchoolViewer> RequireMemberAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);

    /// <summary>要求本校审核权限。</summary>
    Task<SchoolViewer> RequireModeratorAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);

    /// <summary>要求本校管理员。</summary>
    Task<SchoolViewer> RequireAdminAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}

/// <summary>
/// 会话声明只用于定位成员，状态、角色与归属以数据库为准，因此撤权在下一次请求立即生效。
/// 令牌在认证阶段已核对会话与代次；没有学校声明的账号、平台会话不能当作任何学校的成员。
/// </summary>
public sealed class SchoolViewerResolver(IDbContextFactory<MarketContext> factory, ISchoolContextAccessor school)
    : ISchoolViewerResolver
{
    public async Task<SchoolViewer> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true) return SchoolViewer.Guest;
        var schoolId = principal.FindFirstValue(SchoolClaims.SchoolId);
        var memberId = principal.FindFirstValue(SchoolClaims.MemberId);
        var accountId = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(schoolId) || string.IsNullOrEmpty(memberId) || string.IsNullOrEmpty(accountId))
            return SchoolViewer.Guest;
        if (schoolId != school.Current?.SchoolId) return SchoolViewer.ForeignMember;

        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var role = await context.SchoolMembers.AsNoTracking()
            .Where(m => m.Id == memberId && m.AccountId == accountId &&
                        m.Status == SchoolMemberStatus.Active && m.Account!.IsActive)
            .Select(m => (SchoolMemberRole?)m.Role)
            .SingleOrDefaultAsync(cancellationToken);
        return role is { } current ? SchoolViewer.Member(memberId, accountId, current) : SchoolViewer.Guest;
    }

    public async Task<SchoolViewer> RequireMemberAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var viewer = await ResolveAsync(principal, cancellationToken);
        if (viewer.IsMember) return viewer;
        throw viewer == SchoolViewer.ForeignMember
            ? new AuthException(ErrorCode.SchoolMembershipRequired, "仅限本校成员操作", 403)
            : new AuthException(ErrorCode.Unauthorized, "请先登录本校");
    }

    public async Task<SchoolViewer> RequireAdminAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var viewer = await RequireMemberAsync(principal, cancellationToken);
        return viewer.Role == SchoolMemberRole.SchoolAdmin
            ? viewer
            : throw new AuthException(ErrorCode.InsufficientPermission, "仅限本校管理员", 403);
    }

    public async Task<SchoolViewer> RequireModeratorAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var viewer = await RequireMemberAsync(principal, cancellationToken);
        return viewer.CanModerate
            ? viewer
            : throw new AuthException(ErrorCode.InsufficientPermission, "没有本校审核权限", 403);
    }
}
