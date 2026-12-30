using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using static MarketOurs.Data.Schools.SchoolStoreSupport;

namespace MarketOurs.Data.Schools;

/// <summary>账号凭据（仅在服务内部使用，不对外返回）。</summary>
public sealed record AccountCredential(string Id, string Name, string Email, string Phone, bool EmailVerified, bool PhoneVerified, string PasswordHash, bool IsActive, int SessionVersion);

/// <summary>可凭联系方式找回的账号。AccountId 为空表示归属有歧义，只能由平台处理。</summary>
public sealed record RecoveryTarget(string? AccountId, int AccountVersion);

public interface IAccountStore
{
    Task<AccountCredential?> FindByContactAsync(string contact, CancellationToken ct = default);
    Task<AccountCredential?> FindByIdAsync(string accountId, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListIdentitiesAsync(string accountId, CancellationToken ct = default);

    /// <summary>重置密码并撤销该账号的全部会话。不改变学校绑定、角色或账号启停状态。</summary>
    Task ResetPasswordAsync(string accountId, string passwordHash, string reason, string? actorAccountId, string? requestId, CancellationToken ct = default);

    /// <summary>登录态修改密码：核对代次并撤销旧凭据。</summary>
    Task ChangePasswordAsync(string accountId, int expectedVersion, string newPasswordHash, string? requestId, CancellationToken ct = default);

    /// <summary>显式绑定：身份已属于其他账号时拒绝，不做任何合并。</summary>
    Task BindIdentityAsync(string accountId, string ns, string subject, string? requestId, CancellationToken ct = default);

    /// <summary>解绑后必须仍保留至少一种可登录方式。</summary>
    Task UnbindIdentityAsync(string accountId, string ns, string? requestId, CancellationToken ct = default);

    /// <summary>平台经旧入口删除只属于一校的账号：核对平台权限、本人、最后校管理员与其他学校记录，并与删除同事务审计。</summary>
    Task DeleteAsync(string platformAccountId, string accountId, string schoolId, string reason, string? requestId, CancellationToken ct = default);

    /// <summary>联系方式是否已被任何学校或平台的其他账号使用（按规范化值，含未验证）。</summary>
    Task<bool> IsContactTakenAsync(string contact, string? exceptAccountId, CancellationToken ct = default);

    /// <summary>
    /// 保存本人刚刚用验证码证明过的联系方式。同一规范化值在平台内最多一个已验证持有人，也不能挤掉尚未认领的历史账号。
    /// onlyIfCurrent 用于旧验证码：账号当前的联系方式已变更时不写入并返回 false。
    /// </summary>
    Task<bool> SetVerifiedContactAsync(string accountId, string contact, string? requestId, CancellationToken ct = default, bool onlyIfCurrent = false);

    /// <summary>联系方式对应的可找回账号；没有任何持有人时返回空。</summary>
    Task<RecoveryTarget?> FindRecoverableAsync(string contact, CancellationToken ct = default);

    /// <summary>
    /// 以刚刚证明的联系方式重置密码。持有人尚未验证时即为认领：同一事务内记为已验证，撤销会话、推送设备与原有第三方绑定；
    /// 账号、成员与历史内容不变。归属有歧义时抛出冲突，账号或代次已变化时返回 false。
    /// </summary>
    Task<bool> RecoverAsync(string contact, string? accountId, int accountVersion, string passwordHash, string? requestId, CancellationToken ct = default);

    /// <summary>平台经旧入口建立 xauat 账号。账号、成员、角色与审计同事务。</summary>
    Task CreateLegacyAsync(string platformAccountId, UserModel account, string reason, string? requestId, CancellationToken ct = default);

    Task SetActiveAsync(string platformAccountId, string accountId, bool active, string reason, bool acknowledgeLastAdmin, string? requestId, CancellationToken ct = default);

    /// <summary>部署时按明确清单一次性授予平台管理员；逐项校验账号存在，返回新授予数量。</summary>
    Task<int> GrantPlatformAdminsAsync(IReadOnlyCollection<string> accountIds, string grantedBy, string reason, CancellationToken ct = default);
}

public sealed class AccountStore(MarketContextPool pool) : IAccountStore
{
    public async Task<AccountCredential?> FindByContactAsync(string contact, CancellationToken ct = default)
    {
        var value = SchoolDigests.NormalizeContact(contact);
        if (value.Length == 0) return null;
        await using var context = pool.LeasePlatformRead();
        var query = Holders(context, value);
        // 已验证的持有人优先，未验证的占用不能影响他。只有没有任何已验证持有人时，才返回唯一的未验证账号，
        // 调用方须另有证明（密码）才能使用；验证码匹配只认已验证的联系方式，找回密码见 RecoverAsync。
        var matches = await Project(query.Where(VerifiedHolder(value))).Take(2).ToListAsync(ct);
        if (matches.Count == 0) matches = await Project(query).Take(2).ToListAsync(ct);
        // 历史重复联系方式不能确定归属，视为不可用，不任选其一。
        return matches.Count == 1 ? matches[0] : null;
    }

    public async Task<AccountCredential?> FindByIdAsync(string accountId, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        return await Project(context.Users.Where(u => u.Id == accountId)).SingleOrDefaultAsync(ct);
    }

    public async Task<bool> IsContactTakenAsync(string contact, string? exceptAccountId, CancellationToken ct = default)
    {
        var value = SchoolDigests.NormalizeContact(contact);
        if (value.Length == 0) return false;
        await using var context = pool.LeasePlatformRead();
        return await Holders(context, value).AnyAsync(u => u.Id != exceptAccountId, ct);
    }

    public async Task<bool> SetVerifiedContactAsync(string accountId, string contact, string? requestId, CancellationToken ct = default, bool onlyIfCurrent = false)
    {
        var value = SchoolDigests.NormalizeContact(contact);
        if (value.Length == 0) throw Fail(SchoolFailure.Validation, "联系方式不能为空");
        var saved = true;
        await ChangeAsync(accountId, "account.verify-contact", accountId, value.Contains('@') ? "email" : "phone", requestId, async (context, account) =>
        {
            if (!account.IsActive) throw Fail(SchoolFailure.AccountDisabled, "账号已被停用");
            var isEmail = value.Contains('@');
            var current = SchoolDigests.NormalizeContact(isEmail ? account.Email : account.Phone) == value;
            if (onlyIfCurrent && !current)
            {
                saved = false;
                return;
            }

            if (await Holders(context, value).Where(VerifiedHolder(value)).AnyAsync(u => u.Id != accountId, ct))
                throw Fail(SchoolFailure.ContactTaken, "该联系方式已被其他账号使用");
            // 已验证的持有人不受他人占用影响；其余情况不能替历史账号决定归属。
            if (!(current && (isEmail ? account.IsEmailVerified : account.IsPhoneVerified)) &&
                await Holders(context, value).AnyAsync(u => u.Id != accountId, ct)) throw Unclaimed();
            if (value.Contains('@')) (account.Email, account.IsEmailVerified) = (value, true);
            else (account.Phone, account.IsPhoneVerified) = (value, true);
        }, ct, "contact:" + value);
        return saved;
    }

    public async Task<RecoveryTarget?> FindRecoverableAsync(string contact, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        var (account, _, known) = await ResolveHolderAsync(context, SchoolDigests.NormalizeContact(contact), ct);
        return known ? new RecoveryTarget(account?.Id, account?.SessionVersion ?? 0) : null;
    }

    public async Task<bool> RecoverAsync(string contact, string? accountId, int accountVersion, string passwordHash, string? requestId, CancellationToken ct = default)
    {
        var value = SchoolDigests.NormalizeContact(contact);
        await using var context = pool.LeasePlatformWrite();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockKeyAsync(context, "contact:" + value, ct);
        var (holder, verified, known) = await ResolveHolderAsync(context, value, ct);
        if (!known) return false;
        if (holder == null) throw Unclaimed();
        var account = holder.Id == accountId ? await LockAccountAsync(context, holder.Id, ct) : null;
        // 代次在发码时记录：并发的找回只有一个成功，期间改密或停用也使验证码作废。
        if (account == null || account.SessionVersion != accountVersion) return false;

        account.Password = passwordHash;
        SchoolMembershipStore.RevokeAccount(account);
        if (!verified)
        {
            // 此前的占用者可能不是联系方式的控制者：清除他留下的一切登录途径，本人须重新绑定。
            if (value.Contains('@')) (account.Email, account.IsEmailVerified) = (value, true);
            else (account.Phone, account.IsPhoneVerified) = (value, true);
            foreach (var identity in await context.ExternalIdentities.Where(e => e.AccountId == account.Id).ToListAsync(ct)) context.ExternalIdentities.Remove(identity);
            foreach (var (ns, _) in ExternalIdentityModel.LegacyColumns) ExternalIdentityModel.WriteLegacyColumn(account, ns, null);
            await context.DeviceBindings.IgnoreQueryFilters().Where(d => d.AccountId == account.Id).ExecuteDeleteAsync(ct);
        }

        Audit(context, Guid.NewGuid().ToString("N"), verified ? "account.reset-password" : "account.claim-contact", null, account.Id, null, "Account", account.Id,
            verified ? null : "unverified", verified ? null : "verified", "self-service", requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    /// <summary>
    /// 联系方式的唯一归属。已验证的持有人优先；没有时只接受唯一的未验证持有人，且他没有另一个已验证的联系方式，
    /// 否则该账号已有经证明的主人，不能凭未验证的联系方式交出。Known 为真而账号为空表示有歧义。
    /// </summary>
    private static async Task<(UserModel? Account, bool Verified, bool Known)> ResolveHolderAsync(MarketContext context, string value, CancellationToken ct)
    {
        if (value.Length == 0) return (null, false, false);
        var verified = await Holders(context, value).Where(VerifiedHolder(value)).AsNoTracking().Take(2).ToListAsync(ct);
        if (verified.Count > 0) return (verified.Count == 1 ? verified[0] : null, true, true);
        var holders = await Holders(context, value).AsNoTracking().Take(2).ToListAsync(ct);
        if (holders.Count == 0) return (null, false, false);
        var only = holders[0];
        var owned = value.Contains('@') ? only is { IsPhoneVerified: true, Phone.Length: > 0 } : only is { IsEmailVerified: true, Email.Length: > 0 };
        return (holders.Count == 1 && !owned ? only : null, false, true);
    }

    public async Task CreateLegacyAsync(string platformAccountId, UserModel account, string reason, string? requestId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写原因");
        var value = SchoolDigests.NormalizeContact(account.Email.Length > 0 ? account.Email : account.Phone);
        await using var context = pool.Lease(SchoolContext.LegacyXauat);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockKeyAsync(context, "contact:" + value, ct);
        await RequirePlatformAsync(context, platformAccountId, ct);
        // 旧入口以手机号建号时昵称也须唯一。
        if (await Holders(context, value).AnyAsync(ct) || (account.Email.Length == 0 && await context.Users.AnyAsync(u => u.Name == account.Name, ct)))
            throw Fail(SchoolFailure.AccountExists, "该账号已被注册");
        context.Users.Add(account);
        Audit(context, Guid.NewGuid().ToString("N"), "account.create", XauatSchool.Id, platformAccountId, null, "Account", account.Id, null,
            MarketContext.LegacyRole(account.Role).ToString(), reason, requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static IQueryable<AccountCredential> Project(IQueryable<UserModel> users) => users.AsNoTracking()
        .Select(u => new AccountCredential(u.Id, u.Name, u.Email, u.Phone, u.IsEmailVerified, u.IsPhoneVerified, u.Password, u.IsActive, u.SessionVersion));

    public async Task<IReadOnlyList<string>> ListIdentitiesAsync(string accountId, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        return await context.ExternalIdentities.Where(e => e.AccountId == accountId).Select(e => e.Namespace).OrderBy(n => n).ToListAsync(ct);
    }

    public Task ResetPasswordAsync(string accountId, string passwordHash, string reason, string? actorAccountId, string? requestId, CancellationToken ct = default) =>
        ChangeAsync(accountId, "account.reset-password", actorAccountId ?? accountId, reason, requestId, async (context, account) =>
        {
            if (actorAccountId != null) await RequirePlatformAsync(context, actorAccountId, ct);
            account.Password = passwordHash;
            SchoolMembershipStore.RevokeAccount(account);
        }, ct);

    public Task ChangePasswordAsync(string accountId, int expectedVersion, string newPasswordHash, string? requestId, CancellationToken ct = default) =>
        ChangeAsync(accountId, "account.change-password", accountId, null, requestId, async (context, account) =>
        {
            if (!account.IsActive) throw Fail(SchoolFailure.AccountDisabled, "账号已被停用");
            if (account.SessionVersion != expectedVersion) throw Fail(SchoolFailure.PreconditionFailed, "账号凭据已变更，请重新登录");
            account.Password = newPasswordHash;
            SchoolMembershipStore.RevokeAccount(account);
        }, ct);

    public async Task BindIdentityAsync(string accountId, string ns, string subject, string? requestId, CancellationToken ct = default)
    {
        try
        {
            await ChangeAsync(accountId, "account.bind-identity", accountId, ns, requestId, async (context, account) =>
            {
                if (!account.IsActive) throw Fail(SchoolFailure.AccountDisabled, "账号已被停用");
                await LockKeyAsync(context, $"external:{ns}\n{subject}", ct);
                var owner = await context.ExternalIdentities.Where(e => e.Namespace == ns && e.Subject == subject).Select(e => e.AccountId).SingleOrDefaultAsync(ct);
                if (owner == accountId) return;
                if (owner != null) throw Fail(SchoolFailure.IdentityConflict, "该第三方身份已绑定其他账号");
                if (await context.ExternalIdentities.AnyAsync(e => e.AccountId == accountId && e.Namespace == ns, ct))
                    throw Fail(SchoolFailure.IdentityConflict, "请先解绑当前平台的身份");
                context.ExternalIdentities.Add(new ExternalIdentityModel { AccountId = accountId, Namespace = ns, Subject = subject });
                ExternalIdentityModel.WriteLegacyColumn(account, ns, subject);
            }, ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw Fail(SchoolFailure.IdentityConflict, "该第三方身份已绑定其他账号");
        }
    }

    public Task UnbindIdentityAsync(string accountId, string ns, string? requestId, CancellationToken ct = default) =>
        ChangeAsync(accountId, "account.unbind-identity", accountId, ns, requestId, async (context, account) =>
        {
            var identities = await context.ExternalIdentities.Where(e => e.AccountId == accountId).ToListAsync(ct);
            var bound = identities.Where(e => e.Namespace == ns).ToList();
            if (bound.Count == 0) throw Fail(SchoolFailure.InvalidTransition, "该第三方身份尚未绑定");
            var hasContact = account is { IsEmailVerified: true, Email.Length: > 0 } or { IsPhoneVerified: true, Phone.Length: > 0 };
            if (!hasContact && identities.Count == bound.Count)
                throw Fail(SchoolFailure.PreconditionFailed, "解绑后账号将无法登录，请先绑定并验证邮箱或手机号");
            context.ExternalIdentities.RemoveRange(bound);
            ExternalIdentityModel.WriteLegacyColumn(account, ns, null);
        }, ct);

    public async Task DeleteAsync(string platformAccountId, string accountId, string schoolId, string reason, string? requestId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写原因");
        if (platformAccountId == accountId) throw Fail(SchoolFailure.InvalidTransition, "不能删除自己的账号");
        await using var context = pool.LeasePlatformWrite();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await RequirePlatformAsync(context, platformAccountId, ct);
        // 与撤销、停用管理员争用同一把学校独占锁。
        await LockSchoolAsync(context, schoolId, exclusive: true, ct);
        var account = await LockAccountAsync(context, accountId, ct) ?? throw Fail(SchoolFailure.NotFound, "账号不存在");
        var members = await context.SchoolMembers.IgnoreQueryFilters().AsNoTracking().Where(m => m.AccountId == accountId).ToListAsync(ct);
        if (members.Any(m => m.SchoolId != schoolId)) throw Fail(SchoolFailure.PreconditionFailed, "账号在其他学校留有成员记录，不能由旧入口删除");
        if (await context.PlatformRoles.AnyAsync(r => r.AccountId == accountId && r.RevokedAt == null, ct)) throw Fail(SchoolFailure.PreconditionFailed, "账号仍有平台权限，不能删除");
        foreach (var member in members)
        {
            await RequireAnotherAdminAsync(context, member, ct);
            // 保留举报原始记录与文件登记，只解除成员外键。
            await context.Reports.IgnoreQueryFilters().Where(r => r.SchoolId == schoolId && r.ReporterMemberId == member.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ReporterMemberId, (string?)null), ct);
            await context.Reports.IgnoreQueryFilters().Where(r => r.SchoolId == schoolId && r.ReviewerMemberId == member.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ReviewerMemberId, (string?)null), ct);
            await context.Attachments.IgnoreQueryFilters().Where(a => a.SchoolId == schoolId && a.MemberId == member.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.MemberId, (string?)null), ct);
        }

        context.Users.Remove(account);
        Audit(context, Guid.NewGuid().ToString("N"), "account.delete", schoolId, platformAccountId, null, "Account", accountId, $"active={account.IsActive}", "Deleted", reason, requestId);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public Task SetActiveAsync(string platformAccountId, string accountId, bool active, string reason, bool acknowledgeLastAdmin,
        string? requestId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Fail(SchoolFailure.Validation, "须填写原因");
        if (platformAccountId == accountId) throw Fail(SchoolFailure.InvalidTransition, "不能修改自己的账号状态");
        return ChangeAsync(accountId, active ? "account.enable" : "account.disable", platformAccountId, reason, requestId, async (context, account) =>
        {
            await RequirePlatformAsync(context, platformAccountId, ct);
            if (account.IsActive == active) return;
            if (!active && !acknowledgeLastAdmin && await CurrentMembershipAsync(context, accountId, ct) is
                    { Role: SchoolMemberRole.SchoolAdmin, Status: SchoolMemberStatus.Active } member &&
                await CountAdminsAsync(context, member.SchoolId, member.Id, ct) == 0)
                throw Fail(SchoolFailure.LastAdmin, "该账号是学校最后一位管理员，请先移交或明确确认");
            account.IsActive = active;
            SchoolMembershipStore.RevokeAccount(account);
        }, ct);
    }

    public async Task<int> GrantPlatformAdminsAsync(IReadOnlyCollection<string> accountIds, string grantedBy, string reason, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformWrite();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await LockKeyAsync(context, "platform-roles", ct);
        var granted = 0;
        foreach (var id in accountIds.Distinct())
        {
            if (!await context.Users.AnyAsync(u => u.Id == id, ct)) throw Fail(SchoolFailure.NotFound, $"账号 {id} 不存在，未授予任何权限");
            if (await context.PlatformRoles.AnyAsync(r => r.AccountId == id && r.Role == PlatformRole.PlatformAdmin && r.RevokedAt == null, ct)) continue;
            context.PlatformRoles.Add(new PlatformRoleModel { AccountId = id, Role = PlatformRole.PlatformAdmin, GrantedBy = grantedBy, Reason = reason });
            Audit(context, Guid.NewGuid().ToString("N"), "platform-role.grant", null, null, null, "Account", id, null, "PlatformAdmin", reason, null);
            granted++;
        }

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return granted;
    }

    private async Task ChangeAsync(string accountId, string action, string actor, string? reason, string? requestId,
        Func<MarketContext, UserModel, Task> change, CancellationToken ct, string? key = null)
    {
        await using var context = pool.LeasePlatformWrite();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        // 与入校使用同一把联系方式锁，并发改为同一联系方式时最多一个成功。
        if (key != null) await LockKeyAsync(context, key, ct);
        var account = await LockAccountAsync(context, accountId, ct) ?? throw Fail(SchoolFailure.NotFound, "账号不存在");
        var before = $"active={account.IsActive}";
        await change(context, account);
        if (context.ChangeTracker.HasChanges())
        {
            Audit(context, Guid.NewGuid().ToString("N"), action, null, actor, null, "Account", accountId, before, $"active={account.IsActive}", reason, requestId);
            await context.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }
}
