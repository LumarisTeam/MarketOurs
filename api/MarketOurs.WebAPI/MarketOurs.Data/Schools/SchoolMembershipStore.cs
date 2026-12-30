using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using static MarketOurs.Data.Schools.SchoolStoreSupport;

namespace MarketOurs.Data.Schools;

/// <summary>校管理员可见的成员资料：不含邮箱、手机号、第三方身份、平台账号 ID 或其他学校履历。</summary>
public sealed record SchoolMemberView(string Id, string Name, string Avatar, SchoolMemberRole Role, SchoolMemberStatus Status,
    SchoolJoinSource JoinSource, DateTime JoinedAt, DateTime? VerifiedAt, DateTime? SuspendedAt, string? SuspensionReason, int Version);

public sealed record SchoolStatistics(int ActiveMembers, int SuspendedMembers, int Posts, int PendingPosts, int PendingComments, int PendingReports);

public sealed record JoinRequestView(string Id, string Name, string? Reason, DateTime CreatedAt);

public interface ISchoolMembershipStore
{
    Task<List<JoinRequestView>> PendingAsync(string schoolId, int page, CancellationToken ct);
    Task ReviewAsync(SchoolActor actor, string schoolId, string id, bool approve, string requestId, CancellationToken ct);
    Task<IReadOnlyList<SchoolMemberView>> ListAsync(string schoolId, int page, int pageSize, CancellationToken ct = default);
    Task<SchoolStatistics> StatisticsAsync(string schoolId, CancellationToken ct = default);
    Task<SchoolMemberView> SetRoleAsync(SchoolActor actor, string schoolId, string memberId, SchoolMemberRole role, string? requestId, CancellationToken ct = default);
    Task<SchoolMemberView> SetSuspendedAsync(SchoolActor actor, string schoolId, string memberId, bool suspended, string reason, string? requestId, CancellationToken ct = default);
    Task LeaveAsync(string accountId, string reason, string? requestId, CancellationToken ct = default);

    Task<InvitationView> CreateInvitationAsync(SchoolActor actor, string schoolId, string code, string? recipient, int maxUses, DateTime expiresAt, string? requestId, CancellationToken ct = default);
    Task<IReadOnlyList<InvitationView>> ListInvitationsAsync(string schoolId, CancellationToken ct = default);
    Task RevokeInvitationAsync(SchoolActor actor, string schoolId, string invitationId, string? requestId, CancellationToken ct = default);
}

/// <summary>本校成员与普通邀请管理。每次操作都在独占学校的事务内重新核对操作者的管理员身份与代次。</summary>
public sealed class SchoolMembershipStore(MarketContextPool pool) : ISchoolMembershipStore
{
    public async Task<List<JoinRequestView>> PendingAsync(string schoolId, int page, CancellationToken ct)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        return await (from r in context.SchoolJoinRequests
                      join u in context.Users on r.AccountId equals u.Id
                      where !r.Rejected
                      orderby r.CreatedAt, r.Id
                      select new JoinRequestView(r.Id, u.Name, r.Reason, r.CreatedAt))
            .Skip((page - 1) * 20).Take(20).ToListAsync(ct);
    }

    public async Task ReviewAsync(SchoolActor actor, string schoolId, string id, bool approve, string requestId, CancellationToken ct)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var school = await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        await RequireAdminAsync(context, school, actor, ct);
        var application = await context.SchoolJoinRequests.SingleOrDefaultAsync(r => r.Id == id && !r.Rejected, ct)
                          ?? throw Fail(SchoolFailure.NotFound, "申请不存在或已处理");
        if (approve)
        {
            if (school.Status != SchoolStatus.Active || school.JoinPolicy != SchoolJoinPolicy.InviteOrReview)
                throw Fail(SchoolFailure.JoinClosed, "本校当前不允许审核入校");
            var account = await LockAccountAsync(context, application.AccountId, ct);
            if (account is not { IsActive: true } || await CurrentMembershipAsync(context, account.Id, ct) != null)
                throw Fail(SchoolFailure.InvalidTransition, "该账号当前无法加入");
            await SchoolEnrollmentStore.JoinAsync(context, school, account, SchoolMemberRole.Member, SchoolJoinSource.Review, false, ct);
        }
        else
        {
            application.Rejected = true;
        }
        Audit(context, Guid.NewGuid().ToString("N"), "join.review", schoolId, actor.AccountId, actor.MemberId,
            "JoinRequest", id, "Pending", approve ? "Approved" : "Rejected", null, requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<SchoolMemberView>> ListAsync(string schoolId, int page, int pageSize, CancellationToken ct = default)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        return (await context.SchoolMembers.AsNoTracking().OrderByDescending(m => m.JoinedAt).ThenBy(m => m.Id)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct)).Select(ToView).ToList();
    }

    public async Task<SchoolStatistics> StatisticsAsync(string schoolId, CancellationToken ct = default)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        return new SchoolStatistics(
            await context.SchoolMembers.CountAsync(m => m.Status == SchoolMemberStatus.Active, ct),
            await context.SchoolMembers.CountAsync(m => m.Status == SchoolMemberStatus.Suspended, ct),
            await context.Posts.CountAsync(ct),
            await context.Posts.CountAsync(p => !p.IsReview, ct),
            await context.Commits.CountAsync(c => !c.IsReview, ct),
            await context.Reports.CountAsync(r => r.Status == ReportStatus.Pending, ct));
    }

    public Task<SchoolMemberView> SetRoleAsync(SchoolActor actor, string schoolId, string memberId, SchoolMemberRole role,
        string? requestId, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(role)) throw Fail(SchoolFailure.Validation, "角色取值无效");
        return ChangeAsync(actor, schoolId, memberId, "member.role", null, requestId, async (context, member) =>
        {
            if (member.Status != SchoolMemberStatus.Active) throw Fail(SchoolFailure.InvalidTransition, "只能调整有效成员的角色");
            if (role != SchoolMemberRole.SchoolAdmin) await RequireAnotherAdminAsync(context, member, ct);
            member.Role = role;
        }, ct);
    }

    public Task<SchoolMemberView> SetSuspendedAsync(SchoolActor actor, string schoolId, string memberId, bool suspended,
        string reason, string? requestId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写原因");
        return ChangeAsync(actor, schoolId, memberId, suspended ? "member.suspend" : "member.restore", reason, requestId, async (context, member) =>
        {
            if (member.Status != (suspended ? SchoolMemberStatus.Active : SchoolMemberStatus.Suspended))
                throw Fail(SchoolFailure.InvalidTransition, "成员当前状态不允许该操作");
            if (suspended)
            {
                if (member.Id == actor.MemberId) throw Fail(SchoolFailure.InvalidTransition, "不能冻结自己");
                await RequireAnotherAdminAsync(context, member, ct);
                (member.SuspendedAt, member.SuspensionReason) = (DateTime.UtcNow, Trim(reason, 512));
            }
            else
            {
                // 本校主动解除：处分撤销，审计保留全过程。
                (member.SuspendedAt, member.SuspensionReason) = (null, null);
            }

            member.Status = suspended ? SchoolMemberStatus.Suspended : SchoolMemberStatus.Active;
        }, ct);
    }

    public async Task LeaveAsync(string accountId, string reason, string? requestId, CancellationToken ct = default)
    {
        string schoolId;
        await using (var read = pool.LeasePlatformRead())
            schoolId = (await CurrentMembershipAsync(read, accountId, ct))?.SchoolId ?? throw Fail(SchoolFailure.NotFound, "账号未绑定学校");
        await using var context = pool.LeaseLifecycle(schoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        var account = await LockAccountAsync(context, accountId, ct) ?? throw Fail(SchoolFailure.NotFound, "账号不存在");
        var member = await context.SchoolMembers.SingleOrDefaultAsync(m => m.AccountId == accountId && m.Status != SchoolMemberStatus.Left, ct)
                     ?? throw Fail(SchoolFailure.NotFound, "账号未绑定学校");
        if (member.Status == SchoolMemberStatus.Suspended)
            throw Fail(SchoolFailure.MemberSuspended, "冻结期间不能自行离校，请提交申诉或转校复核");
        await RequireAnotherAdminAsync(context, member, ct);
        if (await context.TransferRequests.AnyAsync(t => t.AccountId == accountId && t.Status == TransferRequestStatus.Pending, ct))
            throw Fail(SchoolFailure.InvalidTransition, "请先取消待处理的转校申请");
        var before = $"{member.Status}:{member.Role}";
        Close(member, account);
        Audit(context, Guid.NewGuid().ToString("N"), "member.leave", schoolId, accountId, member.Id, "Member", member.Id, before, "Left", reason, requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>关闭成员身份：撤销校内角色与全部会话、解除旧设备。帖子、评论与处分记录都保留在原成员上。</summary>
    internal static void Close(SchoolMemberModel member, UserModel account)
    {
        var now = DateTime.UtcNow;
        member.Status = SchoolMemberStatus.Left;
        member.Role = SchoolMemberRole.Member;
        member.LeftAt = member.UpdatedAt = now;
        member.AccessVersion++;
        member.Version++;
        RevokeAccount(account);
    }

    internal static void RevokeAccount(UserModel account)
    {
        account.SessionVersion++;
        account.PushToken = null;
        account.PushProvider = null;
    }

    public async Task<InvitationView> CreateInvitationAsync(SchoolActor actor, string schoolId, string code, string? recipient,
        int maxUses, DateTime expiresAt, string? requestId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        if (maxUses is < 1 or > 1000 || (recipient != null && maxUses != 1)) throw Fail(SchoolFailure.Validation, "可用次数无效；定向邀请只能使用一次");
        if (expiresAt <= now || expiresAt > now.AddDays(90)) throw Fail(SchoolFailure.Validation, "有效期须在 90 天以内");
        await using var context = pool.LeaseLifecycle(schoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var school = await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        await RequireAdminAsync(context, school, actor, ct);
        if (school.JoinPolicy == SchoolJoinPolicy.Closed) throw Fail(SchoolFailure.JoinClosed, "本校已关闭加入");
        if (school.MemberLimit is { } limit)
        {
            var reserved = await context.SchoolInvites.Where(i => i.RevokedAt == null && i.ExpiresAt > now && i.Purpose == SchoolInvitePurpose.Member)
                .SumAsync(i => i.MaxUses - i.UsedCount, ct);
            if (await context.SchoolMembers.CountAsync(m => m.Status != SchoolMemberStatus.Left, ct) + reserved + maxUses > limit)
                throw Fail(SchoolFailure.JoinClosed, "邀请数量超出本校名额");
        }

        // 普通邀请的用途固定为 Member，不能换取管理权限。
        var invite = new SchoolInviteModel
        {
            Purpose = SchoolInvitePurpose.Member, CodeDigest = SchoolDigests.InviteCode(code), MaxUses = maxUses, ExpiresAt = expiresAt,
            RecipientDigest = recipient == null ? null : SchoolDigests.Recipient(recipient),
            IssuedByAccountId = actor.AccountId, IssuedByMemberId = actor.MemberId
        };
        context.SchoolInvites.Add(invite);
        Audit(context, Guid.NewGuid().ToString("N"), "invite.create", schoolId, actor.AccountId, actor.MemberId, "Invite", invite.Id, null, $"Member x{maxUses}", null, requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ToView(invite);
    }

    public async Task<IReadOnlyList<InvitationView>> ListInvitationsAsync(string schoolId, CancellationToken ct = default)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        return (await context.SchoolInvites.AsNoTracking().Where(i => i.Purpose == SchoolInvitePurpose.Member)
            .OrderByDescending(i => i.CreatedAt).Take(200).ToListAsync(ct)).Select(ToView).ToList();
    }

    public async Task RevokeInvitationAsync(SchoolActor actor, string schoolId, string invitationId, string? requestId, CancellationToken ct = default)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var school = await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        await RequireAdminAsync(context, school, actor, ct);
        var invite = await context.SchoolInvites.SingleOrDefaultAsync(i => i.Id == invitationId && i.Purpose == SchoolInvitePurpose.Member, ct)
                     ?? throw Fail(SchoolFailure.NotFound, "邀请不存在");
        if (invite.RevokedAt == null)
        {
            invite.RevokedAt = DateTime.UtcNow;
            invite.Version++;
            Audit(context, Guid.NewGuid().ToString("N"), "invite.revoke", schoolId, actor.AccountId, actor.MemberId, "Invite", invite.Id, "Issued", "Revoked", null, requestId);
            await context.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private async Task<SchoolMemberView> ChangeAsync(SchoolActor actor, string schoolId, string memberId, string action, string? reason,
        string? requestId, Func<MarketContext, SchoolMemberModel, Task> change, CancellationToken ct)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var school = await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        await RequireAdminAsync(context, school, actor, ct);
        var member = await context.SchoolMembers.SingleOrDefaultAsync(m => m.Id == memberId && m.Status != SchoolMemberStatus.Left, ct)
                     ?? throw Fail(SchoolFailure.NotFound, "成员不存在");
        var before = $"{member.Status}:{member.Role}";
        await change(context, member);
        var after = $"{member.Status}:{member.Role}";
        if (after != before)
        {
            member.AccessVersion++;
            member.Version++;
            member.UpdatedAt = DateTime.UtcNow;
            Audit(context, Guid.NewGuid().ToString("N"), action, schoolId, actor.AccountId, actor.MemberId, "Member", memberId, before, after, reason, requestId);
            await context.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return ToView(member);
    }

    private static async Task RequireAdminAsync(MarketContext context, SchoolModel school, SchoolActor actor, CancellationToken ct)
    {
        if (!school.IsOperational || school.SessionEpoch != actor.SchoolEpoch) throw Fail(SchoolFailure.SchoolUnavailable, "学校未在运营");
        if (!await context.SchoolMembers.AnyAsync(m => m.Id == actor.MemberId && m.AccountId == actor.AccountId &&
                m.Status == SchoolMemberStatus.Active && m.AccessVersion == actor.AccessVersion &&
                m.Account!.IsActive && m.Account.SessionVersion == actor.AccountVersion, ct))
            throw Fail(SchoolFailure.AccessRevoked, "会话已失效，请重新登录");
        if (!await context.SchoolMembers.AnyAsync(m => m.Id == actor.MemberId && m.Role == SchoolMemberRole.SchoolAdmin, ct))
            throw Fail(SchoolFailure.Forbidden, "仅限本校管理员");
    }

    private static SchoolMemberView ToView(SchoolMemberModel m) => new(m.Id, m.Name, m.Avatar, m.Role, m.Status, m.JoinSource,
        m.JoinedAt, m.VerifiedAt, m.SuspendedAt, m.SuspensionReason, m.Version);

    internal static InvitationView ToView(SchoolInviteModel i) =>
        new(i.Id, i.Purpose, i.RecipientDigest != null, i.MaxUses, i.UsedCount, i.CreatedAt, i.ExpiresAt, i.RevokedAt);
}
