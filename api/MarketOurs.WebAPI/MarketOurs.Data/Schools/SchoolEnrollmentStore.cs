using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using static MarketOurs.Data.Schools.SchoolStoreSupport;

namespace MarketOurs.Data.Schools;

/// <summary>
/// 服务端已经验证过的身份证明。只有实际完成验证的字段才能填写：
/// 联系方式来自验证码，第三方身份来自提供方回调，账号来自密码或已验证的会话。
/// </summary>
public sealed record IdentityProof
{
    public string? AccountId { get; init; }
    public string? VerifiedEmail { get; init; }
    public string? VerifiedPhone { get; init; }
    public string? ExternalNamespace { get; init; }
    public string? ExternalSubject { get; init; }
}

public sealed record NewAccountProfile(string Name, string PasswordHash, string Avatar = "");

public sealed record EnrollmentCommand(string SchoolId, string RequestId, IdentityProof Proof, NewAccountProfile Profile)
{
    public bool AllowReview { get; init; }
    public string? Reason { get; init; }
    public string? InviteCode { get; init; }

    /// <summary>首位或增补管理员接受定向邀请；角色由服务端邀请记录决定。</summary>
    public bool AcceptAdminInvitation { get; init; }
    public string? AuditRequestId { get; init; }
}

public enum JoinReviewStatus { Pending, Rejected }

public sealed record EnrollmentResult(string AccountId, string? MemberId, SchoolMemberRole Role, bool Created, JoinReviewStatus? Review = null);

/// <summary>按已验证身份解析账号的结果。</summary>
public sealed record AccountMatch(string? AccountId, bool AccountActive, bool ContactBelongsToExistingAccount);

public interface ISchoolEnrollmentStore
{
    /// <summary>按已验证身份查找账号。第三方身份只按命名空间与 Subject 匹配，邮箱相同只报告冲突，不合并。</summary>
    Task<AccountMatch> MatchAsync(IdentityProof proof, string? unverifiedEmail = null, CancellationToken cancellationToken = default);

    Task<JoinReviewStatus?> ReviewStatusAsync(string schoolId, string accountId, CancellationToken ct);

    Task<EnrollmentResult> EnrollAsync(EnrollmentCommand command, CancellationToken cancellationToken = default);
}

/// <summary>
/// 唯一的入校服务：密码注册、验证码注册、OAuth 首登、邀请与管理员接任都经由此处。
/// 准入、核销邀请、建立账号与成员、审计在一个事务内完成；任一步失败全部回滚。
/// </summary>
public sealed class SchoolEnrollmentStore(MarketContextPool pool) : ISchoolEnrollmentStore
{
    public async Task<AccountMatch> MatchAsync(IdentityProof proof, string? unverifiedEmail = null,
        CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeasePlatformRead();
        var accountId = await FindAccountAsync(context, proof, cancellationToken);
        if (accountId != null)
            return new AccountMatch(accountId,
                await context.Users.AnyAsync(u => u.Id == accountId && u.IsActive, cancellationToken), false);
        var conflict = unverifiedEmail != null &&
                       await Holders(context, SchoolDigests.NormalizeContact(unverifiedEmail)).AnyAsync(cancellationToken);
        return new AccountMatch(null, false, conflict);
    }

    public async Task<JoinReviewStatus?> ReviewStatusAsync(string schoolId, string accountId, CancellationToken ct)
    {
        await using var context = pool.LeaseLifecycle(schoolId);
        return await context.SchoolJoinRequests.Where(r => r.AccountId == accountId)
            .Select(r => (JoinReviewStatus?)(r.Rejected ? JoinReviewStatus.Rejected : JoinReviewStatus.Pending))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<EnrollmentResult> EnrollAsync(EnrollmentCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command.RequestId);
        var proof = command.Proof;
        if (proof is { AccountId: null, VerifiedEmail: null, VerifiedPhone: null, ExternalSubject: null })
            throw Fail(SchoolFailure.AccessRevoked, "尚未完成身份验证");
        await using var context = pool.LeaseLifecycle(command.SchoolId);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // 相同联系方式或第三方身份的并发首登在此串行，避免建立重复账号。
            foreach (var key in new[]
                     {
                         "request:" + command.RequestId,
                         proof.VerifiedEmail is { } email ? "contact:" + SchoolDigests.NormalizeContact(email) : null,
                         proof.VerifiedPhone is { } phone ? "contact:" + SchoolDigests.NormalizeContact(phone) : null,
                         proof.ExternalSubject is { } subject ? $"external:{proof.ExternalNamespace}\n{subject}" : null
                     }.OfType<string>().Order(StringComparer.Ordinal))
                await LockKeyAsync(context, key, cancellationToken);

            // 独占锁使名额、管理员变更与停校和入校串行裁决。
            var school = await LockSchoolAsync(context, command.SchoolId, exclusive: true, cancellationToken);
            var result = await EnrollCoreAsync(context, school, command, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw Fail(SchoolFailure.BoundElsewhere, "账号已绑定学校或身份已被使用，请重新登录确认");
        }
    }

    private static async Task<EnrollmentResult> EnrollCoreAsync(MarketContext context, SchoolModel school,
        EnrollmentCommand command, CancellationToken ct)
    {
        var proof = command.Proof;
        var payload = HashPayload(new
        {
            proof.AccountId, proof.VerifiedEmail, proof.VerifiedPhone, proof.ExternalNamespace, proof.ExternalSubject,
            command.InviteCode, command.AcceptAdminInvitation
        });
        var previous = await context.SchoolEnrollments.AsNoTracking()
            .SingleOrDefaultAsync(e => e.RequestId == command.RequestId, ct);
        if (previous != null)
        {
            if (previous.PayloadHash != payload)
                throw Fail(SchoolFailure.IdempotencyConflict, "同一请求号的内容不一致");
            var role = await context.SchoolMembers.Where(m => m.Id == previous.MemberId).Select(m => m.Role).SingleAsync(ct);
            return new EnrollmentResult(previous.AccountId, previous.MemberId, role, false);
        }

        if (!school.IsOperational && !(command.AcceptAdminInvitation && school.Status == SchoolStatus.Draft))
            throw Fail(SchoolFailure.SchoolUnavailable, "学校当前不接受加入");

        var accountId = await FindAccountAsync(context, proof, ct);
        var account = accountId == null ? null : await LockAccountAsync(context, accountId, ct);
        if (account is { IsActive: false }) throw Fail(SchoolFailure.AccountDisabled, "账号已被停用");

        var current = account == null ? null : await CurrentMembershipAsync(context, account.Id, ct);
        if (current != null && current.SchoolId != school.Id)
            throw Fail(SchoolFailure.BoundElsewhere, "账号当前绑定其他学校，请申请转校");
        if (current is { Status: SchoolMemberStatus.Suspended })
            throw Fail(SchoolFailure.MemberSuspended, "成员身份已被本校冻结");
        // 已是本校成员：普通入校直接返回，不重复核销邀请。
        if (current != null && !command.AcceptAdminInvitation)
        {
            await BackfillProofAsync(context, account!, proof, ct);
            await context.SaveChangesAsync(ct);
            return new EnrollmentResult(account!.Id, current.Id, current.Role, false);
        }

        var review = command.AllowReview && !command.AcceptAdminInvitation && string.IsNullOrWhiteSpace(command.InviteCode)
                     && school.Status == SchoolStatus.Active && school.JoinPolicy == SchoolJoinPolicy.InviteOrReview;
        var invite = review ? null : await AdmitAsync(context, school, account, proof, command.InviteCode, command.AcceptAdminInvitation, ct);

        var now = DateTime.UtcNow;
        var created = account == null;
        if (account == null)
        {
            if (proof.AccountId != null) throw Fail(SchoolFailure.AccessRevoked, "账号不存在");
            // 第三方返回的邮箱已属于其他账号：必须先登录原账号再显式绑定，绝不按邮箱合并或另建重复账号。
            if (proof is { ExternalSubject: not null, VerifiedEmail: not null } &&
                await Holders(context, SchoolDigests.NormalizeContact(proof.VerifiedEmail)).AnyAsync(ct))
                throw Fail(SchoolFailure.IdentityConflict, "该邮箱已有账号，请先登录原账号再绑定第三方身份");
            account = new UserModel
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = Trim(command.Profile.Name.Trim(), 128) is { Length: > 0 } name ? name : "User",
                Password = command.Profile.PasswordHash,
                Avatar = Trim(command.Profile.Avatar, 128) ?? "",
                Email = proof.VerifiedEmail == null ? "" : SchoolDigests.NormalizeContact(proof.VerifiedEmail),
                Phone = proof.VerifiedPhone == null ? "" : SchoolDigests.NormalizeContact(proof.VerifiedPhone),
                IsEmailVerified = proof.VerifiedEmail != null,
                IsPhoneVerified = proof.VerifiedPhone != null,
                Role = "User",
                CreatedAt = now,
                LastLoginAt = now
            };
            context.Users.Add(account);
        }

        await BackfillProofAsync(context, account, proof, ct);
        if (review)
        {
            var application = await context.SchoolJoinRequests.SingleOrDefaultAsync(r => r.AccountId == account.Id, ct);
            if (application == null)
            {
                application = new SchoolJoinRequestModel { AccountId = account.Id, Reason = Trim(command.Reason?.Trim(), 256) };
                context.SchoolJoinRequests.Add(application);
                Audit(context, command.RequestId, "join.apply", school.Id, account.Id, null, "JoinRequest", application.Id,
                    null, "Pending", null, command.AuditRequestId);
            }
            await context.SaveChangesAsync(ct);
            return new EnrollmentResult(account.Id, null, SchoolMemberRole.Member, created,
                application.Rejected ? JoinReviewStatus.Rejected : JoinReviewStatus.Pending);
        }

        var memberRole = command.AcceptAdminInvitation ? SchoolMemberRole.SchoolAdmin : SchoolMemberRole.Member;
        var source = invite?.Purpose switch
        {
            SchoolInvitePurpose.SchoolAdmin => SchoolJoinSource.AdminInvite,
            SchoolInvitePurpose.Member => SchoolJoinSource.Invite,
            _ => school.JoinPolicy switch
            {
                SchoolJoinPolicy.VerifiedDomain => SchoolJoinSource.VerifiedDomain,
                SchoolJoinPolicy.CampusSSO => SchoolJoinSource.CampusSSO,
                _ => SchoolJoinSource.Open
            }
        };
        var member = await JoinAsync(context, school, account, memberRole, source, proof.VerifiedEmail != null, ct);

        if (invite != null)
        {
            await ConsumeAsync(context, invite, ct);
            // 同一账号重入时允许再次使用另一邀请；同一邀请对同一账号只有一条记录。
            context.SchoolInviteUses.Add(new SchoolInviteUseModel
                { InviteId = invite.Id, AccountId = account.Id, RequestId = command.RequestId });
        }

        context.SchoolEnrollments.Add(new SchoolEnrollmentModel
            { RequestId = command.RequestId, AccountId = account.Id, MemberId = member.Id, PayloadHash = payload });
        Audit(context, command.RequestId, command.AcceptAdminInvitation ? "member.accept-admin" : "member.join", school.Id,
            account.Id, member.Id, "Member", member.Id, current?.Role.ToString() ?? "None", $"{member.Role}:{source}", null,
            command.AuditRequestId);
        await context.SaveChangesAsync(ct);
        return new EnrollmentResult(account.Id, member.Id, member.Role, created);
    }

    /// <summary>建立成员，或找回曾加入本校的原成员。重入一律为普通角色，历史处分须先经平台复核。</summary>
    internal static async Task<SchoolMemberModel> JoinAsync(MarketContext context, SchoolModel school, UserModel account,
        SchoolMemberRole role, SchoolJoinSource source, bool verified, CancellationToken ct, bool sanctionReviewed = false)
    {
        var now = DateTime.UtcNow;
        // 邀请、转校或审核通过均清理目标学校的旧申请，避免离校后再次被批准。
        await context.SchoolJoinRequests.Where(r => r.AccountId == account.Id).ExecuteDeleteAsync(ct);
        var member = await context.SchoolMembers.SingleOrDefaultAsync(m => m.AccountId == account.Id, ct);
        // 新成员与重入的原成员占用同一名额；调用方已独占锁定学校。
        if (member is null or { Status: SchoolMemberStatus.Left } && school.MemberLimit is { } limit &&
            await context.SchoolMembers.CountAsync(m => m.Status != SchoolMemberStatus.Left, ct) >= limit)
            throw Fail(SchoolFailure.JoinClosed, "本校名额已满");
        if (member == null)
        {
            member = new SchoolMemberModel
            {
                Id = Guid.NewGuid().ToString("N"), AccountId = account.Id, Name = account.Name, Avatar = account.Avatar,
                Info = account.Info, JoinSource = source, Role = role, JoinedAt = now, UpdatedAt = now,
                VerifiedAt = verified && source is SchoolJoinSource.VerifiedDomain ? now : null
            };
            context.SchoolMembers.Add(member);
            return member;
        }

        if (member.Status == SchoolMemberStatus.Left)
        {
            if (member.SuspendedAt != null && !sanctionReviewed)
                throw Fail(SchoolFailure.SanctionReview, "原成员留有处分记录，须经平台复核后重入");
            member.Status = SchoolMemberStatus.Active;
            member.LeftAt = null;
            member.JoinSource = source;
        }
        else if (member.Role == role)
        {
            return member;
        }

        member.Role = role;
        member.AccessVersion++;
        member.Version++;
        member.UpdatedAt = now;
        return member;
    }

    /// <summary>核对准入规则，返回需要核销的邀请。邀请只证明获准加入，不代表校籍认证。</summary>
    internal static async Task<SchoolInviteModel?> AdmitAsync(MarketContext context, SchoolModel school, UserModel? account,
        IdentityProof proof, string? inviteCode, bool adminInvitation, CancellationToken ct)
    {
        var email = proof.VerifiedEmail ?? (account is { IsEmailVerified: true, Email.Length: > 0 } ? account.Email : null);
        var phone = proof.VerifiedPhone ?? (account is { IsPhoneVerified: true, Phone.Length: > 0 } ? account.Phone : null);
        if (adminInvitation)
        {
            // 管理员邀请只认本次验证过的受邀邮箱，不接受历史上的验证标记。
            return await FindInviteAsync(context, inviteCode, SchoolInvitePurpose.SchoolAdmin, [proof.VerifiedEmail], ct);
        }

        if (school.JoinPolicy == SchoolJoinPolicy.Closed) throw Fail(SchoolFailure.JoinClosed, "本校暂不接受加入");
        if (!string.IsNullOrWhiteSpace(inviteCode))
            return await FindInviteAsync(context, inviteCode, SchoolInvitePurpose.Member, [email, phone], ct);
        // 内测期间无论准入策略如何，都只能凭邀请加入。
        if (school.Status != SchoolStatus.Active) throw Fail(SchoolFailure.EligibilityRequired, "内测学校仅凭邀请加入");
        switch (school.JoinPolicy)
        {
            case SchoolJoinPolicy.Open:
                return null;
            case SchoolJoinPolicy.VerifiedDomain when email != null &&
                                                      school.SplitDomains().Contains(SchoolDigests.Domain(email), StringComparer.Ordinal):
                return null;
            case SchoolJoinPolicy.CampusSSO when proof.ExternalNamespace != null && proof.ExternalSubject != null &&
                                                 school.SplitCampusNamespaces().Contains(proof.ExternalNamespace, StringComparer.Ordinal):
                return null;
            default:
                throw Fail(SchoolFailure.EligibilityRequired, "尚未满足本校准入条件");
        }
    }

    private static async Task<SchoolInviteModel> FindInviteAsync(MarketContext context, string? code,
        SchoolInvitePurpose purpose, string?[] contacts, CancellationToken ct)
    {
        var digest = string.IsNullOrWhiteSpace(code) ? "" : SchoolDigests.InviteCode(code);
        var now = DateTime.UtcNow;
        var invite = await context.SchoolInvites.AsNoTracking().SingleOrDefaultAsync(i => i.CodeDigest == digest, ct);
        // 不区分失败原因，避免探测邀请的用途、收件人或使用情况。
        if (invite == null || invite.Purpose != purpose || invite.RevokedAt != null || invite.ExpiresAt <= now ||
            invite.UsedCount >= invite.MaxUses ||
            (invite.RecipientDigest != null &&
             !contacts.Any(c => c != null && SchoolDigests.Recipient(c) == invite.RecipientDigest)) ||
            (purpose == SchoolInvitePurpose.SchoolAdmin && invite.RecipientDigest == null))
            throw Fail(SchoolFailure.InviteInvalid, "邀请无效、已过期或不适用于当前身份");
        return invite;
    }

    /// <summary>条件核销：并发争用同一邀请时，只有仍有名额的请求能更新成功。</summary>
    internal static async Task ConsumeAsync(MarketContext context, SchoolInviteModel invite, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (await context.SchoolInvites
                .Where(i => i.Id == invite.Id && i.UsedCount < i.MaxUses && i.RevokedAt == null && i.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.UsedCount, i => i.UsedCount + 1)
                    .SetProperty(i => i.Version, i => i.Version + 1), ct) != 1)
            throw Fail(SchoolFailure.InviteInvalid, "邀请无效、已过期或不适用于当前身份");
    }

    private static async Task BackfillProofAsync(MarketContext context, UserModel account, IdentityProof proof, CancellationToken ct)
    {
        if (proof.VerifiedEmail != null && !account.IsEmailVerified &&
            SchoolDigests.NormalizeContact(account.Email) == SchoolDigests.NormalizeContact(proof.VerifiedEmail) &&
            (await FindByContactAsync(context, proof.VerifiedEmail, ct)).Count == 0)
            account.IsEmailVerified = true;
        if (proof.VerifiedPhone != null && !account.IsPhoneVerified && account.Phone.Trim() == proof.VerifiedPhone.Trim() &&
            (await FindByContactAsync(context, proof.VerifiedPhone, ct)).Count == 0)
            account.IsPhoneVerified = true;
        if (proof.ExternalSubject == null || proof.ExternalNamespace == null) return;
        if (await context.ExternalIdentities.AnyAsync(e => e.Namespace == proof.ExternalNamespace && e.Subject == proof.ExternalSubject, ct))
            return;
        context.ExternalIdentities.Add(new ExternalIdentityModel
            { AccountId = account.Id, Namespace = proof.ExternalNamespace, Subject = proof.ExternalSubject, Source = "FirstLogin" });
        ExternalIdentityModel.WriteLegacyColumn(account, proof.ExternalNamespace, proof.ExternalSubject);
    }

    private static async Task<string?> FindAccountAsync(MarketContext context, IdentityProof proof, CancellationToken ct)
    {
        if (proof.AccountId != null)
            return await context.Users.Where(u => u.Id == proof.AccountId).Select(u => u.Id).SingleOrDefaultAsync(ct);
        if (proof.ExternalSubject != null)
            return await context.ExternalIdentities
                .Where(e => e.Namespace == proof.ExternalNamespace && e.Subject == proof.ExternalSubject)
                .Select(e => e.AccountId).SingleOrDefaultAsync(ct);
        var contact = proof.VerifiedEmail ?? proof.VerifiedPhone!;
        var matches = await FindByContactAsync(context, contact, ct);
        return matches.Count switch
        {
            // 未验证的持有人可能是历史本人，也可能是占用者：既不进入该账号，也不另建重复账号。
            0 when await Holders(context, SchoolDigests.NormalizeContact(contact)).AnyAsync(ct) => throw Unclaimed(),
            0 => null,
            1 => matches[0],
            _ => throw Fail(SchoolFailure.IdentityConflict, "该联系方式对应多个历史账号，请联系平台处理")
        };
    }

    private static Task<List<string>> FindByContactAsync(MarketContext context, string contact, CancellationToken ct)
    {
        // 只认已验证的持有人：未验证的占用不能接收他人的验证结果。
        var value = SchoolDigests.NormalizeContact(contact);
        return Holders(context, value).Where(VerifiedHolder(value)).Select(u => u.Id).Take(2).ToListAsync(ct);
    }
}
