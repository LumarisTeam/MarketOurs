using System.Collections.Concurrent;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MarketOurs.DataAPI.Services.Background;

/// <summary>
/// 持久事件的唯一消费者。每校独立执行、独立退避：一校处理变慢或反复失败时，其他学校照常推进。
/// 进程内队列只作为唤醒信号，丢失或重启都不影响事件本身。
/// </summary>
public sealed class SchoolEventBackgroundService(
    ISchoolEventStore store,
    ISchoolDirectory directory,
    IServiceScopeFactory scopes,
    ReviewMessageQueue wakeups,
    ILogger<SchoolEventBackgroundService> logger) : BackgroundService
{
    public const int MaxAttempts = 8;
    private const int BatchSize = 50;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(2);
    private readonly ConcurrentDictionary<string, Task> _running = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var wake = new SemaphoreSlim(0, 1);
        var listener = ListenAsync(wake, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var school in await directory.ListOperationalAsync(stoppingToken))
                    if (!school.DeliveryPaused && (!_running.TryGetValue(school.Id, out var task) || task.IsCompleted))
                        _running[school.Id] = Task.Run(() => DrainAsync(school.Id, stoppingToken), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "School event scheduling failed; retrying");
            }

            try
            {
                await wake.WaitAsync(IdleDelay, stoppingToken);
            }
            catch (OperationCanceledException) { }
        }

        await Task.WhenAll([listener, .. _running.Values]).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    private async Task ListenAsync(SemaphoreSlim wake, CancellationToken ct)
    {
        try
        {
            await foreach (var _ in wakeups.DequeueAllAsync(ct))
                if (wake.CurrentCount == 0)
                    try { wake.Release(); }
                    catch (SemaphoreFullException) { }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>处理所有学校当前到期的事件，直到没有可领取的为止。各校并行，互不等待。</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct = default) =>
        (await Task.WhenAll((await directory.ListOperationalAsync(ct)).Select(s => DrainAsync(s.Id, ct)))).Sum();

    private async Task<int> DrainAsync(string schoolId, CancellationToken ct)
    {
        var handled = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var batch = await store.ClaimAsync(schoolId, BatchSize, Lease, ct);
                if (batch.Count == 0) break;
                foreach (var item in batch)
                {
                    if (ct.IsCancellationRequested) await store.RescheduleAsync(item, null, null, countAttempt: false, CancellationToken.None);
                    else await ProcessAsync(item, ct);
                    handled++;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Event processing stopped early for school {SchoolId}", schoolId);
        }

        return handled;
    }

    private async Task ProcessAsync(ClaimedEvent item, CancellationToken ct)
    {
        var result = "delivered";
        try
        {
            using var scope = scopes.CreateSchoolScope(item.SchoolId);
            await scope.ServiceProvider.GetRequiredService<SchoolEventHandler>().HandleAsync(item, ct);
        }
        catch (SchoolEventLeaseLostException)
        {
            result = "lease-lost";
        }
        catch (Exception ex) when (ex is SchoolEventQuarantinedException or SchoolContextMissingException or SchoolIsolationException)
        {
            result = "quarantined";
            logger.LogError("Event {EventId} ({Type}) of school {SchoolId} was quarantined: {Reason}", item.Id, item.Type, item.SchoolId, ex.Message);
            await store.FinishAsync(item, SchoolEventStatus.Quarantined, ex.Message, CancellationToken.None);
        }
        catch (SchoolOperationException ex) when (ex.Failure == SchoolFailure.SchoolUnavailable)
        {
            // 停校先提交：保留事件，恢复运营后重新授权处理。
            result = "suspended";
            await store.RescheduleAsync(item, null, "school-unavailable", countAttempt: false, CancellationToken.None);
        }
        catch (Exception ex)
        {
            if (ex is OperationCanceledException && ct.IsCancellationRequested)
            {
                await store.RescheduleAsync(item, null, "interrupted", countAttempt: false, CancellationToken.None);
                return;
            }

            var current = ex is SchoolDeliveryFailedException delivery ? delivery.Item : item;
            var error = (ex.InnerException ?? ex).GetType().Name;
            if (item.Attempts + 1 >= MaxAttempts)
            {
                result = "failed";
                // 已知未送达，允许平台人工重排。
                await store.RescheduleAsync(current, DateTime.UtcNow.AddDays(1), error, countAttempt: true, CancellationToken.None);
                await store.FinishAsync(current with { Version = current.Version + 1 }, SchoolEventStatus.Failed, error, CancellationToken.None);
            }
            else
            {
                result = "retried";
                await store.RescheduleAsync(current, DateTime.UtcNow + TimeSpan.FromSeconds(5 * Math.Pow(2, item.Attempts)), error, countAttempt: true, CancellationToken.None);
            }

            logger.LogWarning(ex is SchoolDeliveryFailedException ? null : ex, "Event {EventId} ({Type}) of school {SchoolId} failed with {Error}, attempt {Attempt}",
                item.Id, item.Type, item.SchoolId, error, item.Attempts + 1);
        }

        SchoolMetrics.Events.WithLabels(item.SchoolId, item.Type, result).Inc();
    }
}

/// <summary>每日 8 点为每所启用热榜的学校登记一个当日任务；8 点至 10 点间重启会补登，当日重复登记只保留一个。</summary>
public sealed class SchoolHotListScheduler(ISchoolDirectory directory, IServiceScopeFactory scopes, ReviewMessageQueue wakeups, ILogger<SchoolHotListScheduler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = DateTime.Now;
                if (now.Hour is 8 or 9) await ScheduleAsync(DateOnly.FromDateTime(now), stoppingToken);
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Hot list scheduling failed; retrying");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    public async Task ScheduleAsync(DateOnly date, CancellationToken ct = default)
    {
        foreach (var school in await directory.ListOperationalAsync(ct))
        {
            if (!school.Features.HotList) continue;
            try
            {
                using var scope = scopes.CreateSchoolScope(school.Id);
                await using var context = await scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<Data.MarketContext>>().CreateDbContextAsync(ct);
                var (day, key) = (date.ToString("yyyyMMdd"), $"{SchoolEvents.HotList}:{date:yyyyMMdd}");
                if (context.SchoolEvents.Any(e => e.DedupKey == key)) continue;
                SchoolEvents.Add(context, SchoolEvents.HotList, day, null, key, new { date = day });
                await context.SaveChangesAsync(ct);
                await wakeups.EnqueueAsync(new ReviewMessage(day, ReviewType.Post, school.Id));
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException) { } // 其他实例已登记
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Hot list could not be scheduled for school {SchoolId}", school.Id);
            }
        }
    }
}

/// <summary>逐校清理到期且无引用的私有附件。停校期间不清理。</summary>
public sealed class SchoolAttachmentCleanupService(ISchoolDirectory directory, IServiceScopeFactory scopes, ILogger<SchoolAttachmentCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var deleted = 0;
        foreach (var school in await directory.ListOperationalAsync(ct))
            try
            {
                using var scope = scopes.CreateSchoolScope(school.Id);
                deleted += await scope.ServiceProvider.GetRequiredService<IAttachmentService>().CleanupAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Attachment cleanup failed for school {SchoolId}", school.Id);
            }

        return deleted;
    }
}
