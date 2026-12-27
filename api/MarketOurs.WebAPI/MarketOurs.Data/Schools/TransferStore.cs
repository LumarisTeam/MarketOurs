using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using static MarketOurs.Data.Schools.SchoolStoreSupport;

namespace MarketOurs.Data.Schools;

public sealed record TransferView(string Id, string AccountId, string SourceSchoolId, string SourceMemberId, bool SourceSuspended,
    string TargetSchoolId, string? TargetMemberId, TransferRequestStatus Status, string Reason, string? DecisionReason,
    DateTime CreatedAt, DateTime? ExpiresAt, DateTime? DecidedAt);

/// <summary>审批选项。处分与停用学校只能由平台显式复核，不会因为批准而被静默越过。</summary>
public sealed record TransferDecision(string Reason, bool ReviewedSanction = false, bool ReviewedSuspendedSchool = false);

public sealed record AppealView(string Id, string AccountId, string SchoolId, string MemberId, AccountAppealKind Kind, string? TargetType,
    string? TargetId, string Statement, AccountAppealStatus Status, string? DecisionReason, DateTime CreatedAt, DateTime? DecidedAt);

public interface ITransferStore
{
    Task<TransferView> ApplyAsync(string accountId, string targetSlug, string? inviteCode, string reason, string? requestId, CancellationToken ct = default);
    Task<TransferView> CancelAsync(string accountId, string transferId, string? requestId, CancellationToken ct = default);
    Task<TransferView> ApproveAsync(string platformAccountId, string transferId, TransferDecision decision, string? requestId, CancellationToken ct = default);
    Task<TransferView> RejectAsync(string platformAccountId, string transferId, string reason, string? requestId, CancellationToken ct = default);
    Task<IReadOnlyList<TransferView>> ListAsync(string? accountId, TransferRequestStatus? status, int page, int pageSize, CancellationToken ct = default);

    Task<AppealView> AppealAsync(string accountId, AccountAppealKind kind, string schoolSlug, string? targetType, string? targetId, string statement, string? requestId, CancellationToken ct = default);
    Task<AppealView> DecideAppealAsync(string platformAccountId, string appealId, bool approve, string reason, string? requestId, CancellationToken ct = default);
    Task<IReadOnlyList<AppealView>> ListAppealsAsync(string? accountId, AccountAppealStatus? status, int page, int pageSize, CancellationToken ct = default);
}

/// <summary>
/// 转校与申诉。申请不改变现有绑定；批准在一个事务内复核资格、核销邀请、关闭原成员、建立目标成员并撤销会话与设备。
/// 原校内容、评论与处分始终留在原成员上。
/// </summary>
public sealed class TransferStore(MarketContextPool pool) : ITransferStore
{
    private static readonly TimeSpan RequestLifetime = TimeSpan.FromDays(14);

    public async Task<TransferView> ApplyAsync(string accountId, string targetSlug, string? inviteCode, string reason,
        string? requestId, CancellationToken ct = default)
    {
        string targetId;
        await using (var read = pool.LeasePlatformRead())
            targetId = await read.Schools.Where(s => s.Slug == targetSlug).Select(s => s.Id).SingleOrDefaultAsync(ct)
                       ?? throw Fail(SchoolFailure.SchoolNotFound, "学校不存在或未开放");
        await using var context = pool.LeaseLifecycle(targetId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var target = await LockSchoolAsync(context, targetId, exclusive: false, ct);
        var account = await LockAccountAsync(context, accountId, ct);
        if (account is not { IsActive: true }) throw Fail(SchoolFailure.AccountDisabled, "账号已被停用");
        var source = await CurrentMembershipAsync(context, accountId, ct) ?? throw Fail(SchoolFailure.InvalidTransition, "账号未绑定学校，请直接加入");
        if (source.SchoolId == targetId) throw Fail(SchoolFailure.InvalidTransition, "已是该校成员");
        var invite = await AdmitAsync(context, target, account, inviteCode, ct);
        var now = DateTime.UtcNow;
        await ExpireStaleAsync(context, accountId, now, ct);
        var transfer = new TransferRequestModel
        {
            AccountId = accountId, SourceSchoolId = source.SchoolId, SourceMemberId = source.Id, SourceMemberVersion = source.AccessVersion,
            TargetSchoolId = targetId, InviteId = invite?.Id, Reason = Trim(reason, 512) ?? "",
            ExpiresAt = invite != null && invite.ExpiresAt < now + RequestLifetime ? invite.ExpiresAt : now + RequestLifetime
        };
        context.TransferRequests.Add(transfer);
        Audit(context, transfer.Id, "transfer.apply", source.SchoolId, accountId, source.Id, "Transfer", transfer.Id, null, "Pending", reason, requestId);
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw Fail(SchoolFailure.InvalidTransition, "已有待处理的转校申请");
        }

        await transaction.CommitAsync(ct);
        return View(transfer, source.Status == SchoolMemberStatus.Suspended);
    }

    public Task<TransferView> CancelAsync(string accountId, string transferId, string? requestId, CancellationToken ct = default) =>
        CloseAsync(transferId, TransferRequestStatus.Cancelled, accountId, null, null, requestId, ct);

    public Task<TransferView> RejectAsync(string platformAccountId, string transferId, string reason, string? requestId, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(reason)
            ? throw Fail(SchoolFailure.Validation, "须填写拒绝原因")
            : CloseAsync(transferId, TransferRequestStatus.Rejected, null, platformAccountId, reason, requestId, ct);

    public async Task<TransferView> ApproveAsync(string platformAccountId, string transferId, TransferDecision decision,
        string? requestId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(decision.Reason)) throw Fail(SchoolFailure.Validation, "须填写审批说明");
        TransferRequestModel ids;
        await using (var read = pool.LeasePlatformRead())
            ids = await read.TransferRequests.AsNoTracking().SingleOrDefaultAsync(t => t.Id == transferId, ct)
                  ?? throw Fail(SchoolFailure.NotFound, "申请不存在");
        await using var context = pool.LeaseLifecycle(ids.TargetSchoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        // 固定按学校 Id 加锁，避免两校互转时死锁；原校独占使管理员交接检查与并发撤权串行。
        var schools = new Dictionary<string, SchoolModel>();
        foreach (var id in new[] { ids.SourceSchoolId, ids.TargetSchoolId }.Order(StringComparer.Ordinal))
            schools[id] = await LockSchoolAsync(context, id, exclusive: true, ct);
        var account = await LockAccountAsync(context, ids.AccountId, ct);
        var transfer = await LockTransferAsync(context, transferId, ct);
        await RequirePlatformAsync(context, platformAccountId, ct);
        RequirePending(transfer);
        var (sourceSchool, target) = (schools[transfer.SourceSchoolId], schools[transfer.TargetSchoolId]);
        if (account is not { IsActive: true }) throw Fail(SchoolFailure.AccountDisabled, "账号已被停用");
        var source = await context.SchoolMembers.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(m => m.SchoolId == transfer.SourceSchoolId && m.Id == transfer.SourceMemberId, ct);
        if (source.Status == SchoolMemberStatus.Left) throw Fail(SchoolFailure.InvalidTransition, "原成员身份已变化，请重新申请");
        if (!sourceSchool.IsOperational && !decision.ReviewedSuspendedSchool)
            throw Fail(SchoolFailure.PreconditionFailed, "原校未在运营，须平台特批");
        if (source.Status == SchoolMemberStatus.Suspended && !decision.ReviewedSanction)
            throw Fail(SchoolFailure.MemberSuspended, "申请人处于冻结状态，须平台复核处分");
        await RequireAnotherAdminAsync(context, source, ct);

        var now = DateTime.UtcNow;
        SchoolInviteModel? invite = null;
        if (transfer.InviteId != null)
        {
            invite = await context.SchoolInvites.AsNoTracking().SingleAsync(i => i.Id == transfer.InviteId, ct);
            if (invite.ExpiresAt <= now || invite.RevokedAt != null || invite.UsedCount >= invite.MaxUses) invite = null;
        }

        if (transfer.ExpiresAt <= now || (transfer.InviteId != null && invite == null))
        {
            // 凭证已失效：保留原学校，申请记为过期。
            Decide(transfer, TransferRequestStatus.Expired, platformAccountId, "入校凭证已过期或失效");
            Audit(context, transfer.Id, "transfer.expire", transfer.SourceSchoolId, platformAccountId, null, "Transfer", transfer.Id, "Pending", "Expired", decision.Reason, requestId);
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return View(transfer, source.Status == SchoolMemberStatus.Suspended);
        }

        var admin = invite?.Purpose == SchoolInvitePurpose.SchoolAdmin;
        // 普通转校要求目标校已开放；唯一例外是定向首位管理员接任筹备中的学校。
        if (!target.IsOperational && !(admin && target.Status == SchoolStatus.Draft))
            throw Fail(SchoolFailure.SchoolUnavailable, "目标校当前不接受转入");
        if (invite == null)
            await SchoolEnrollmentStore.AdmitAsync(context, target, account, new IdentityProof(), null, false, ct);

        var before = $"{source.Status}:{source.Role}";
        var version = source.Version;
        SchoolMembershipStore.Close(source, account);
        // 流程会话只跟踪目标校数据；原校成员以带学校与版本条件的语句关闭。先关闭再建立，唯一有效校籍由数据库索引保证。
        if (await context.SchoolMembers.IgnoreQueryFilters()
                .Where(m => m.SchoolId == source.SchoolId && m.Id == source.Id && m.Version == version)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, source.Status).SetProperty(m => m.Role, source.Role)
                    .SetProperty(m => m.LeftAt, source.LeftAt).SetProperty(m => m.UpdatedAt, source.UpdatedAt)
                    .SetProperty(m => m.AccessVersion, source.AccessVersion).SetProperty(m => m.Version, source.Version), ct) != 1)
            throw Fail(SchoolFailure.VersionConflict, "原成员身份已变化，请重试");
        var member = await SchoolEnrollmentStore.JoinAsync(context, target, account,
            admin ? SchoolMemberRole.SchoolAdmin : SchoolMemberRole.Member, SchoolJoinSource.Transfer, false, ct, decision.ReviewedSanction);
        if (invite != null)
        {
            await SchoolEnrollmentStore.ConsumeAsync(context, invite, ct);
            context.SchoolInviteUses.Add(new SchoolInviteUseModel { InviteId = invite.Id, AccountId = account.Id, RequestId = transfer.Id });
        }

        transfer.TargetMemberId = member.Id;
        Decide(transfer, TransferRequestStatus.Approved, platformAccountId, decision.Reason);
        Audit(context, transfer.Id, "transfer.out", transfer.SourceSchoolId, platformAccountId, null, "Member", source.Id, before, "Left", decision.Reason, requestId);
        Audit(context, transfer.Id, "transfer.in", transfer.TargetSchoolId, platformAccountId, null, "Member", member.Id, null, $"Active:{member.Role}", decision.Reason, requestId);
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw Fail(SchoolFailure.InviteInvalid, "邀请已被该账号使用过");
        }

        await transaction.CommitAsync(ct);
        return View(transfer, false);
    }

    public async Task<IReadOnlyList<TransferView>> ListAsync(string? accountId, TransferRequestStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        return await (from t in context.TransferRequests.AsNoTracking()
                where (accountId == null || t.AccountId == accountId) && (status == null || t.Status == status)
                join m in context.SchoolMembers.IgnoreQueryFilters() on new { SchoolId = t.SourceSchoolId, Id = t.SourceMemberId } equals new { m.SchoolId, m.Id }
                orderby t.CreatedAt descending, t.Id
                select new TransferView(t.Id, t.AccountId, t.SourceSchoolId, t.SourceMemberId, m.Status == SchoolMemberStatus.Suspended,
                    t.TargetSchoolId, t.TargetMemberId, t.Status, t.Reason, t.DecisionReason, t.CreatedAt, t.ExpiresAt, t.DecidedAt))
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
    }

    public async Task<AppealView> AppealAsync(string accountId, AccountAppealKind kind, string schoolSlug, string? targetType, string? targetId,
        string statement, string? requestId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(statement) || statement.Length > 1024) throw Fail(SchoolFailure.Validation, "申诉说明不能为空或过长");
        string schoolId;
        await using (var read = pool.LeasePlatformRead())
            schoolId = await read.Schools.Where(s => s.Slug == schoolSlug).Select(s => s.Id).SingleOrDefaultAsync(ct) ?? throw Fail(SchoolFailure.NotFound, "没有可申诉的对象");
        await using var context = pool.LeaseLifecycle(schoolId);
        // 停校、冻结或转校后仍可申诉；只接受本人历史成员身份名下的对象。
        var member = await context.SchoolMembers.AsNoTracking().SingleOrDefaultAsync(m => m.AccountId == accountId, ct) ?? throw Fail(SchoolFailure.NotFound, "没有可申诉的对象");
        var owns = kind switch
        {
            AccountAppealKind.Suspension => member.SuspendedAt != null,
            AccountAppealKind.HistoricalContent when targetType == "Post" => await context.Posts.AnyAsync(p => p.Id == targetId && p.UserId == member.Id, ct),
            AccountAppealKind.HistoricalContent when targetType == "Comment" => await context.Commits.AnyAsync(c => c.Id == targetId && c.UserId == member.Id, ct),
            _ => false
        };
        if (!owns) throw Fail(SchoolFailure.NotFound, "没有可申诉的对象");
        var content = kind == AccountAppealKind.HistoricalContent;
        if (await context.AccountAppeals.AnyAsync(a => a.AccountId == accountId && a.SchoolId == schoolId && a.Kind == kind &&
                                                       a.Status == AccountAppealStatus.Pending && (!content || a.TargetId == targetId), ct))
            throw Fail(SchoolFailure.InvalidTransition, "已有待处理的申诉");
        var appeal = new AccountAppealModel
        {
            AccountId = accountId, SchoolId = schoolId, MemberId = member.Id, Kind = kind, TargetType = content ? targetType : null,
            TargetId = content ? targetId : null, Statement = statement.Trim()
        };
        context.AccountAppeals.Add(appeal);
        Audit(context, appeal.Id, "appeal.create", schoolId, accountId, member.Id, "Appeal", appeal.Id, null, "Pending", null, requestId);
        await context.SaveChangesAsync(ct);
        return View(appeal);
    }

    public async Task<AppealView> DecideAppealAsync(string platformAccountId, string appealId, bool approve, string reason, string? requestId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写处理说明");
        string schoolId;
        await using (var read = pool.LeasePlatformRead())
            schoolId = await read.AccountAppeals.Where(a => a.Id == appealId).Select(a => a.SchoolId).SingleOrDefaultAsync(ct) ?? throw Fail(SchoolFailure.NotFound, "申诉不存在");
        await using var context = pool.LeaseLifecycle(schoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        await RequirePlatformAsync(context, platformAccountId, ct);
        var appeal = await context.AccountAppeals.SingleAsync(a => a.Id == appealId, ct);
        if (appeal.Status != AccountAppealStatus.Pending) throw Fail(SchoolFailure.InvalidTransition, "申诉已处理");
        if (approve && appeal.Kind == AccountAppealKind.Suspension)
        {
            var member = await context.SchoolMembers.SingleAsync(m => m.Id == appeal.MemberId, ct);
            if (member.Status == SchoolMemberStatus.Suspended) member.Status = SchoolMemberStatus.Active;
            (member.SuspendedAt, member.SuspensionReason) = (null, null);
            member.AccessVersion++;
            member.Version++;
            member.UpdatedAt = DateTime.UtcNow;
        }
        else if (approve)
        {
            // 撤下历史内容：退回未公开状态，记录仍留在原校。
            if (appeal.TargetType == "Post") await context.Posts.Where(p => p.Id == appeal.TargetId).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsReview, false), ct);
            else await context.Commits.Where(c => c.Id == appeal.TargetId).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsReview, false), ct);
        }

        (appeal.Status, appeal.DecidedByAccountId, appeal.DecisionReason, appeal.DecidedAt) =
            (approve ? AccountAppealStatus.Approved : AccountAppealStatus.Rejected, platformAccountId, Trim(reason, 512), DateTime.UtcNow);
        appeal.Version++;
        Audit(context, appeal.Id, "appeal.decide", schoolId, platformAccountId, null, "Appeal", appeal.Id, "Pending", appeal.Status.ToString(), reason, requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return View(appeal);
    }

    public async Task<IReadOnlyList<AppealView>> ListAppealsAsync(string? accountId, AccountAppealStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        return (await context.AccountAppeals.AsNoTracking()
            .Where(a => (accountId == null || a.AccountId == accountId) && (status == null || a.Status == status))
            .OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct)).Select(View).ToList();
    }

    /// <summary>取消与拒绝不触碰成员与邀请，只裁决申请状态；与批准争用同一行，最多一个成功。</summary>
    private async Task<TransferView> CloseAsync(string transferId, TransferRequestStatus status, string? ownerAccountId,
        string? platformAccountId, string? reason, string? requestId, CancellationToken ct)
    {
        await using var context = pool.LeasePlatformWrite();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var transfer = await LockTransferAsync(context, transferId, ct);
        if (ownerAccountId != null && transfer.AccountId != ownerAccountId) throw Fail(SchoolFailure.NotFound, "申请不存在");
        if (platformAccountId != null) await RequirePlatformAsync(context, platformAccountId, ct);
        RequirePending(transfer);
        if (transfer.ExpiresAt <= DateTime.UtcNow && platformAccountId != null) status = TransferRequestStatus.Expired;
        Decide(transfer, status, platformAccountId, reason);
        Audit(context, transfer.Id, "transfer." + status.ToString().ToLowerInvariant(), transfer.SourceSchoolId,
            ownerAccountId ?? platformAccountId, null, "Transfer", transfer.Id, "Pending", status.ToString(), reason, requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return View(transfer, false);
    }

    private static async Task<SchoolInviteModel?> AdmitAsync(MarketContext context, SchoolModel target, UserModel account, string? inviteCode, CancellationToken ct)
    {
        // 定向管理员邀请可用于老用户接任：收件人必须是账号已验证的邮箱。
        if (!string.IsNullOrWhiteSpace(inviteCode) && account is { IsEmailVerified: true, Email.Length: > 0 })
        {
            var digest = SchoolDigests.InviteCode(inviteCode);
            if (await context.SchoolInvites.AnyAsync(i => i.CodeDigest == digest && i.Purpose == SchoolInvitePurpose.SchoolAdmin, ct) &&
                target.Status is SchoolStatus.Draft or SchoolStatus.Pilot or SchoolStatus.Active)
                return await SchoolEnrollmentStore.AdmitAsync(context, target, account, new IdentityProof { VerifiedEmail = account.Email }, inviteCode, true, ct);
        }

        if (!target.IsOperational) throw Fail(SchoolFailure.SchoolNotFound, "学校不存在或未开放");
        return await SchoolEnrollmentStore.AdmitAsync(context, target, account, new IdentityProof(), inviteCode, false, ct);
    }

    private static async Task ExpireStaleAsync(MarketContext context, string accountId, DateTime now, CancellationToken ct) =>
        await context.TransferRequests
            .Where(t => t.AccountId == accountId && t.Status == TransferRequestStatus.Pending && t.ExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TransferRequestStatus.Expired).SetProperty(t => t.DecidedAt, now), ct);

    private static void RequirePending(TransferRequestModel transfer)
    {
        if (transfer.Status != TransferRequestStatus.Pending) throw Fail(SchoolFailure.InvalidTransition, $"申请已是 {transfer.Status} 状态");
    }

    private static void Decide(TransferRequestModel transfer, TransferRequestStatus status, string? decidedBy, string? reason)
    {
        transfer.Status = status;
        transfer.DecidedByAccountId = decidedBy;
        transfer.DecisionReason = Trim(reason, 512);
        transfer.DecidedAt = DateTime.UtcNow;
        transfer.Version++;
    }

    private static TransferView View(TransferRequestModel t, bool suspended) => new(t.Id, t.AccountId, t.SourceSchoolId, t.SourceMemberId,
        suspended, t.TargetSchoolId, t.TargetMemberId, t.Status, t.Reason, t.DecisionReason, t.CreatedAt, t.ExpiresAt, t.DecidedAt);

    private static AppealView View(AccountAppealModel a) => new(a.Id, a.AccountId, a.SchoolId, a.MemberId, a.Kind, a.TargetType, a.TargetId,
        a.Statement, a.Status, a.DecisionReason, a.CreatedAt, a.DecidedAt);
}
