using System.Linq.Expressions;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace MarketOurs.Data;

/// <summary>学校绑定、全局过滤与写入守卫。</summary>
public partial class MarketContext
{
    private SchoolContext? _school;
    private SchoolActor? _actor;

    public SchoolContext? SchoolContext => _school;

    /// <summary>发起写入的会话身份；后台任务为空。</summary>
    public SchoolActor? Actor => _actor;

    /// <summary>
    /// 查询过滤器引用的上下文实例属性。没有绑定学校时抛出，因此校内查询不会退化为“全部学校”。
    /// </summary>
    public string RequiredSchoolId => _school is { HasSchool: true, SchoolId: { } id }
        ? id
        : throw new SchoolContextMissingException("没有学校上下文，拒绝访问校内数据");

    /// <summary>绑定本次借用的学校。一次借用只能绑定一次。</summary>
    public MarketContext Bind(SchoolContext context, SchoolActor? actor = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_school != null && _school != context)
            throw new SchoolIsolationException("数据库会话已绑定其他学校上下文");
        if (_school == null)
        {
            _school = context;
            _actor = actor;
            ChangeTracker.Tracking += AssignSchool;
        }

        return this;
    }

    // 归还上下文池之前清除绑定；异常路径同样经过 Dispose。
    public override void Dispose()
    {
        Unbind();
        base.Dispose();
    }

    public override ValueTask DisposeAsync()
    {
        Unbind();
        return base.DisposeAsync();
    }

    private void Unbind()
    {
        if (_school == null) return;
        ChangeTracker.Tracking -= AssignSchool;
        _school = null;
        _actor = null;
    }

    // SchoolId 参与候选键，必须在开始跟踪之前写入。
    private void AssignSchool(object? sender, EntityTrackingEventArgs e)
    {
        if (e is { FromQuery: false, State: EntityState.Added, Entry.Entity: ISchoolOwned owned } &&
            string.IsNullOrEmpty(owned.SchoolId))
            owned.SchoolId = RequiredSchoolId;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        var accounts = PrepareWrites();
        if (_school is not { Kind: SchoolContextKind.School or SchoolContextKind.LegacyXauat } ||
            !ChangeTracker.HasChanges())
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

        await using var transaction = await BeginGuardedWriteAsync(cancellationToken);
        if (accounts.Count > 0)
        {
            var ids = accounts.Select(a => a.Entity.Id).ToList();
            await SyncLegacyAccountsAsync(accounts,
                await Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken),
                await SchoolMembers.Where(m => ids.Contains(m.AccountId))
                    .ToDictionaryAsync(m => m.AccountId, cancellationToken), cancellationToken);
        }

        var count = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (transaction != null) await transaction.CommitAsync(cancellationToken);
        return count;
    }

    /// <summary>
    /// 开始受保护的业务写入：在同一事务内锁定学校、账号与成员，核对学校仍在运营、会话未被撤销。
    /// 停校、撤权与转校会更新同一行，因此与业务写入串行：先提交者生效，之后的旧请求无法提交。
    /// 已处于事务中时沿用该事务并返回空。绕过 SaveChanges 的批量语句须先调用本方法。
    /// </summary>
    public async Task<IDbContextTransaction?> BeginGuardedWriteAsync(CancellationToken cancellationToken = default)
    {
        var schoolId = RequiredSchoolId;
        var transaction = Database.CurrentTransaction == null
            ? await Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            // 会修改账号或成员的写入直接取排他锁，避免两个请求先共享后升级而死锁。
            var changesAccount = ChangeTracker.Entries().Any(e => e.State != EntityState.Unchanged &&
                                                                  e.Entity is UserModel or SchoolMemberModel);
            var npgsql = Database.IsNpgsql();
            // SQLite 的写事务全库串行，不需要行锁。
            var schoolSql = npgsql ? GuardSchoolSql + " FOR SHARE" : GuardSchoolSql;
            var accountSql = !npgsql ? GuardAccountSql : changesAccount ? GuardAccountSql + " FOR NO KEY UPDATE" : GuardAccountSql + " FOR SHARE";
            var memberSql = !npgsql ? GuardMemberSql : changesAccount ? GuardMemberSql + " FOR NO KEY UPDATE" : GuardMemberSql + " FOR SHARE";
            var school = (await Database.SqlQueryRaw<GuardRow>(schoolSql, schoolId).ToListAsync(cancellationToken)).SingleOrDefault();
            if (school is not { State: nameof(SchoolStatus.Active) or nameof(SchoolStatus.Pilot) })
                throw new SchoolOperationException(SchoolFailure.SchoolUnavailable, "学校未在运营，拒绝写入");
            if (_actor != null)
            {
                var account = (await Database.SqlQueryRaw<GuardRow>(accountSql, _actor.AccountId).ToListAsync(cancellationToken)).SingleOrDefault();
                var member = (await Database.SqlQueryRaw<GuardRow>(memberSql, _actor.MemberId, schoolId, _actor.AccountId).ToListAsync(cancellationToken)).SingleOrDefault();
                if (school.Generation != _actor.SchoolEpoch ||
                    account is not { State: "Active" } || account.Generation != _actor.AccountVersion ||
                    member is not { State: nameof(SchoolMemberStatus.Active) } || member.Generation != _actor.AccessVersion)
                    throw new SchoolOperationException(SchoolFailure.AccessRevoked, "会话已失效，请重新登录");
            }

            return transaction;
        }
        catch
        {
            if (transaction != null) await transaction.DisposeAsync();
            throw;
        }
    }

    private const string GuardSchoolSql = "SELECT \"Status\" AS \"State\", \"SessionEpoch\" AS \"Generation\" FROM \"schools\" WHERE \"Id\" = {0}";
    private const string GuardAccountSql =
        "SELECT CASE WHEN \"IsActive\" THEN 'Active' ELSE 'Disabled' END AS \"State\", \"SessionVersion\" AS \"Generation\" FROM \"users\" WHERE \"id\" = {0}";
    private const string GuardMemberSql =
        "SELECT \"Status\" AS \"State\", \"AccessVersion\" AS \"Generation\" FROM \"school_members\" WHERE \"Id\" = {0} AND \"SchoolId\" = {1} AND \"AccountId\" = {2}";

    private sealed record GuardRow(string State, int Generation);

    /// <summary>校验全部待写实体，返回需要同步旧成员的账号。</summary>
    private List<EntityEntry<UserModel>> PrepareWrites()
    {
        ChangeTracker.DetectChanges();
        List<EntityEntry<UserModel>> accounts = [];
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (_school == null)
                throw new SchoolContextMissingException("没有上下文，拒绝写入");

            switch (entry.Entity)
            {
                case ISchoolOwned:
                    RequireOwnSchool(entry);
                    if (entry.Entity is PostTagModel tag && entry.State != EntityState.Deleted)
                        tag.NormalizedName = PostTagModel.Normalize(tag.Name);
                    break;
                case AuditEventModel audit:
                    if (entry.State != EntityState.Added || _school.Kind == SchoolContextKind.PlatformRead ||
                        (_school.Kind is SchoolContextKind.School or SchoolContextKind.LegacyXauat && audit.SchoolId != _school.SchoolId))
                        throw new SchoolIsolationException("审计记录只能追加到当前学校");
                    break;
                case ExternalIdentityModel when _school.Kind == SchoolContextKind.LegacyXauat:
                    break;
                case UserModel when _school.Kind == SchoolContextKind.LegacyXauat:
                    if (entry.State != EntityState.Deleted) accounts.Add(Entry((UserModel)entry.Entity));
                    break;
                case SchoolModel school when _school.Kind == SchoolContextKind.Lifecycle:
                    if (school.Id != _school.SchoolId)
                        throw new SchoolIsolationException("流程会话只能修改自己的学校");
                    break;
                case PlatformRoleModel when _school.Kind == SchoolContextKind.Lifecycle:
                    throw new SchoolIsolationException("流程会话不能授予平台权限");
                default:
                    if (_school.Kind == SchoolContextKind.Lifecycle) break;
                    if (_school.Kind != SchoolContextKind.PlatformWrite)
                        throw new SchoolIsolationException($"当前上下文不能写入平台数据 {entry.Metadata.ClrType.Name}");
                    break;
            }
        }

        return accounts;
    }

    private void RequireOwnSchool(EntityEntry entry)
    {
        var expected = RequiredSchoolId;
        var property = entry.Property(nameof(ISchoolOwned.SchoolId));
        if (!string.Equals((string?)property.CurrentValue, expected, StringComparison.Ordinal) ||
            (entry.State != EntityState.Added &&
             !string.Equals((string?)property.OriginalValue, expected, StringComparison.Ordinal)))
            throw new SchoolIsolationException($"{entry.Metadata.ClrType.Name} 不属于当前学校，拒绝写入");
    }

    /// <summary>
    /// 旧版入口的同事务双写：新账号获得同 Id 的 xauat 成员；旧字段实际发生变化时才同步到成员，
    /// 不会因整行更新而覆盖校内单独修改过的资料，也不会解除与账号启停无关的校级冻结。
    /// </summary>
    private async Task SyncLegacyAccountsAsync(List<EntityEntry<UserModel>> accounts,
        IReadOnlyDictionary<string, UserModel> stored, IReadOnlyDictionary<string, SchoolMemberModel> members,
        CancellationToken cancellationToken)
    {
        foreach (var entry in accounts)
        {
            var user = entry.Entity;
            members.TryGetValue(user.Id, out var member);
            stored.TryGetValue(user.Id, out var old);
            await SyncExternalIdentitiesAsync(user, old, cancellationToken);
            if (entry.State == EntityState.Added)
            {
                if (member != null || SchoolMembers.Local.Any(m => m.AccountId == user.Id)) continue;
                SchoolMembers.Add(new SchoolMemberModel
                {
                    Id = user.Id,
                    AccountId = user.Id,
                    Name = user.Name,
                    Avatar = user.Avatar,
                    Info = user.Info,
                    Role = LegacyRole(user.Role),
                    Status = user.IsActive ? SchoolMemberStatus.Active : SchoolMemberStatus.Suspended,
                    JoinSource = SchoolJoinSource.Open,
                    PushSettings = user.PushSettings,
                    JoinedAt = user.CreatedAt,
                    UpdatedAt = DateTime.UtcNow
                });
                continue;
            }

            if (old == null) continue;
            // 代次始终以数据库为准递增，不接受脱离跟踪的旧实体写回旧值。
            user.SessionVersion = old.SessionVersion +
                                  (old.Password != user.Password || old.IsActive != user.IsActive || old.Role != user.Role ? 1 : 0);
            if (member == null) continue;
            var before = (member.Name, member.Avatar, member.Info, member.PushSettings, member.Role, member.Status);
            if (old.Name != user.Name) member.Name = user.Name;
            if (old.Avatar != user.Avatar) member.Avatar = user.Avatar;
            if (old.Info != user.Info) member.Info = user.Info;
            if (old.PushSettings != user.PushSettings) member.PushSettings = user.PushSettings;
            if (old.Role != user.Role) member.Role = LegacyRole(user.Role);
            if (old.IsActive != user.IsActive && member.Status != SchoolMemberStatus.Left)
                member.Status = user.IsActive ? SchoolMemberStatus.Active : SchoolMemberStatus.Suspended;
            if (before == (member.Name, member.Avatar, member.Info, member.PushSettings, member.Role, member.Status))
                continue;
            if (before.Role != member.Role || before.Status != member.Status) member.AccessVersion++;
            if (before.Status != member.Status && member.Status == SchoolMemberStatus.Suspended)
                (member.SuspendedAt, member.SuspensionReason) = (DateTime.UtcNow, "account-disabled");
            member.Version++;
            member.UpdatedAt = DateTime.UtcNow;
        }
    }

    /// <summary>旧账号上的第三方字段与 external_identities 同事务保持一致；命名空间内的唯一约束拒绝静默改绑。</summary>
    private async Task SyncExternalIdentitiesAsync(UserModel user, UserModel? old, CancellationToken cancellationToken)
    {
        foreach (var (ns, read) in ExternalIdentityModel.LegacyColumns)
        {
            var (before, after) = (old == null ? null : read(old), read(user));
            if (string.IsNullOrEmpty(before) && string.IsNullOrEmpty(after) || before == after) continue;
            var existing = await ExternalIdentities
                .Where(e => e.AccountId == user.Id && e.Namespace == ns).ToListAsync(cancellationToken);
            ExternalIdentities.RemoveRange(existing.Where(e => e.Subject != after));
            if (!string.IsNullOrEmpty(after) && existing.All(e => e.Subject != after))
                ExternalIdentities.Add(new ExternalIdentityModel { AccountId = user.Id, Namespace = ns, Subject = after });
        }
    }

    /// <summary>旧 Admin 只映射为本校管理员；旧 School 按普通成员处理，另行核定。均不授予平台权限。</summary>
    internal static SchoolMemberRole LegacyRole(string role) =>
        role == "Admin" ? SchoolMemberRole.SchoolAdmin : SchoolMemberRole.Member;

    private void ConfigureSchoolIsolation(ModelBuilder modelBuilder)
    {
        foreach (var type in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(ISchoolOwned).IsAssignableFrom(t.ClrType)).ToList())
        {
            var entity = Expression.Parameter(type.ClrType, "e");
            var filter = Expression.Lambda(
                Expression.Equal(
                    Expression.Property(entity, nameof(ISchoolOwned.SchoolId)),
                    Expression.Property(Expression.Constant(this), nameof(RequiredSchoolId))),
                entity);
            modelBuilder.Entity(type.ClrType).HasQueryFilter(filter);
            // 更新与删除语句的匹配条件同时包含 SchoolId；归属不符时影响 0 行并抛出并发异常。
            modelBuilder.Entity(type.ClrType).Property(nameof(ISchoolOwned.SchoolId))
                .HasMaxLength(64).IsRequired().IsConcurrencyToken();
        }
    }
}
