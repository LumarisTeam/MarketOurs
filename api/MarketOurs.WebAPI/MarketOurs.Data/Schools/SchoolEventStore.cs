using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Data.Schools;

/// <summary>已领取的事件。Version 是本次租约的凭证，提交结果时必须仍然一致。</summary>
public sealed record ClaimedEvent(string Id, string SchoolId, string Type, string TargetId, string? MemberId, string? Payload,
    int Version, int Attempts, bool HandedOff, DateTime CreatedAt);

/// <summary>
/// 待投递事件的领取与收尾。这里只改事件自身的调度字段；业务结果由处理器在学校上下文内与事件完成状态同事务提交，
/// 因而停校后既不能领取，也不能提交。
/// </summary>
public interface ISchoolEventStore
{
    /// <summary>领取一校到期的事件。学校未在运营或投递被暂停时返回空。</summary>
    Task<IReadOnlyList<ClaimedEvent>> ClaimAsync(string schoolId, int limit, TimeSpan lease, CancellationToken ct = default);

    /// <summary>放回队列。countAttempt 为 false 用于停校等非自身原因。</summary>
    Task RescheduleAsync(ClaimedEvent item, DateTime? nextAttemptAt, string? error, bool countAttempt, CancellationToken ct = default);

    /// <summary>不附带业务写入的终结：失败、隔离，或外发已经完成。</summary>
    Task FinishAsync(ClaimedEvent item, SchoolEventStatus status, string? error, CancellationToken ct = default);

    /// <summary>目标是否属于其他学校。只返回是否存在，不返回归属。</summary>
    Task<bool> IsForeignTargetAsync(string schoolId, string targetType, string targetId, CancellationToken ct = default);
}

public sealed class SchoolEventStore(MarketContextPool pool) : ISchoolEventStore
{
    public async Task<IReadOnlyList<ClaimedEvent>> ClaimAsync(string schoolId, int limit, TimeSpan lease, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        await using var context = pool.Lease(SchoolContext.ForBackground(schoolId));
        if (await context.Schools.AnyAsync(s => s.Id == schoolId && s.DeliveryPaused, ct)) return [];
        var due = await context.SchoolEvents.AsNoTracking()
            .Where(e => (e.Status == SchoolEventStatus.Pending && (e.NextAttemptAt == null || e.NextAttemptAt <= now)) ||
                        (e.Status == SchoolEventStatus.Processing && e.LeaseUntil < now))
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).Take(limit).ToListAsync(ct);
        if (due.Count == 0) return [];

        var claimed = new List<ClaimedEvent>();
        try
        {
            await using var transaction = await context.BeginGuardedWriteAsync(ct);
            foreach (var e in due)
                // 多个实例争用同一行时只有一方的条件更新生效。
                if (await context.SchoolEvents.Where(x => x.Id == e.Id && x.Version == e.Version)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SchoolEventStatus.Processing)
                            .SetProperty(x => x.Version, x => x.Version + 1).SetProperty(x => x.LeaseUntil, now + lease), ct) == 1)
                    claimed.Add(new ClaimedEvent(e.Id, schoolId, e.Type, e.TargetId, e.MemberId, e.Payload, e.Version + 1, e.Attempts, e.HandedOffAt != null, e.CreatedAt));
            await transaction!.CommitAsync(ct);
        }
        catch (SchoolOperationException)
        {
            return [];
        }

        return claimed;
    }

    public Task RescheduleAsync(ClaimedEvent item, DateTime? nextAttemptAt, string? error, bool countAttempt, CancellationToken ct = default) =>
        UpdateAsync(item, s => s.SetProperty(e => e.Status, SchoolEventStatus.Pending).SetProperty(e => e.NextAttemptAt, nextAttemptAt)
            .SetProperty(e => e.LeaseUntil, (DateTime?)null).SetProperty(e => e.HandedOffAt, (DateTime?)null)
            .SetProperty(e => e.Error, SchoolStoreSupport.Trim(error, 512)).SetProperty(e => e.Attempts, item.Attempts + (countAttempt ? 1 : 0))
            .SetProperty(e => e.Version, e => e.Version + 1), ct);

    public Task FinishAsync(ClaimedEvent item, SchoolEventStatus status, string? error, CancellationToken ct = default) =>
        UpdateAsync(item, s => s.SetProperty(e => e.Status, status).SetProperty(e => e.ProcessedAt, DateTime.UtcNow)
            .SetProperty(e => e.LeaseUntil, (DateTime?)null).SetProperty(e => e.Error, SchoolStoreSupport.Trim(error, 512))
            .SetProperty(e => e.Version, e => e.Version + 1), ct);

    private async Task UpdateAsync(ClaimedEvent item, Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<SchoolEventModel>> set, CancellationToken ct)
    {
        await using var context = pool.LeasePlatformWrite();
        await context.SchoolEvents.IgnoreQueryFilters()
            .Where(e => e.Id == item.Id && e.SchoolId == item.SchoolId && e.Version == item.Version).ExecuteUpdateAsync(set, ct);
    }

    public async Task<bool> IsForeignTargetAsync(string schoolId, string targetType, string targetId, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformRead();
        return targetType switch
        {
            "Post" => await context.Posts.IgnoreQueryFilters().AnyAsync(p => p.Id == targetId && p.SchoolId != schoolId, ct),
            "Comment" => await context.Commits.IgnoreQueryFilters().AnyAsync(c => c.Id == targetId && c.SchoolId != schoolId, ct),
            "TeacherComment" => await context.TeacherComments.IgnoreQueryFilters().AnyAsync(c => c.Key == targetId && c.SchoolId != schoolId, ct),
            "Member" => await context.SchoolMembers.IgnoreQueryFilters().AnyAsync(m => m.Id == targetId && m.SchoolId != schoolId, ct),
            _ => false
        };
    }
}

/// <summary>推送设备绑定。跨校解除旧绑定是平台级动作，因此集中在这里。</summary>
public interface IDeviceBindingStore
{
    Task BindAsync(SchoolActor actor, string schoolId, string sessionId, string provider, string token, CancellationToken ct = default);
    Task UnbindAsync(string sessionId, CancellationToken ct = default);
}

public sealed class DeviceBindingStore(MarketContextPool pool) : IDeviceBindingStore
{
    public async Task BindAsync(SchoolActor actor, string schoolId, string sessionId, string provider, string token, CancellationToken ct = default)
    {
        var hash = SchoolStoreSupport.Hash($"device:{provider}:{token}");
        for (var attempt = 0; ; attempt++)
        {
            await using var context = pool.Lease(SchoolContext.ForBackground(schoolId), actor);
            try
            {
                await using var transaction = await context.BeginGuardedWriteAsync(ct);
                // 设备换号、换校或同一会话更换令牌：旧绑定立即失效。
                await context.DeviceBindings.IgnoreQueryFilters().Where(d => d.TokenHash == hash || d.SessionId == sessionId).ExecuteDeleteAsync(ct);
                context.DeviceBindings.Add(new DeviceBindingModel
                {
                    MemberId = actor.MemberId, AccountId = actor.AccountId, SessionId = sessionId, AccountVersion = actor.AccountVersion,
                    AccessVersion = actor.AccessVersion, SchoolEpoch = actor.SchoolEpoch, Provider = provider, Token = token, TokenHash = hash
                });
                await context.SaveChangesAsync(ct);
                await transaction!.CommitAsync(ct);
                return;
            }
            catch (DbUpdateException ex) when (attempt == 0 && SchoolStoreSupport.IsUniqueViolation(ex)) { }
        }
    }

    public async Task UnbindAsync(string sessionId, CancellationToken ct = default)
    {
        await using var context = pool.LeasePlatformWrite();
        await context.DeviceBindings.IgnoreQueryFilters().Where(d => d.SessionId == sessionId).ExecuteDeleteAsync(ct);
    }
}
