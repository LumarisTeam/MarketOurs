using System.Collections.Concurrent;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MarketOurs.DataAPI.Services.Schools;

public sealed record SchoolAlert(string Kind, string Detail);
public sealed record SchoolStatusReport(SchoolOperationsView Operations, IReadOnlyList<SchoolAlert> Alerts);

/// <summary>本实例最近五分钟的按校拒绝计数，用于发现配额耗尽与异常拒绝。</summary>
public sealed class SchoolTraffic
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<(string School, string Outcome, long Minute), int> _counts = new();

    public static string OutcomeOf(int status) => status switch
    {
        429 => "limited",
        401 or 403 => "denied",
        404 => "not-found",
        >= 500 => "error",
        >= 400 => "rejected",
        _ => "ok"
    };

    public void Record(string schoolId, string action, int status)
    {
        var outcome = OutcomeOf(status);
        SchoolMetrics.Requests.WithLabels(schoolId, action, outcome).Inc();
        if (outcome is "ok" or "not-found" or "rejected") return;
        var minute = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute;
        _counts.AddOrUpdate((schoolId, outcome, minute), 1, (_, n) => n + 1);
        if (_counts.Count > 5000)
            foreach (var key in _counts.Keys.Where(k => k.Minute < minute - Window.TotalMinutes)) _counts.TryRemove(key, out _);
    }

    public int Recent(string schoolId, string outcome)
    {
        var since = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute - (long)Window.TotalMinutes;
        return _counts.Where(c => c.Key.School == schoolId && c.Key.Outcome == outcome && c.Key.Minute > since).Sum(c => c.Value);
    }
}

/// <summary>按校汇总运行状况与告警。</summary>
public sealed class SchoolMonitor(IPlatformSchoolStore schools, SchoolTraffic traffic)
{
    public static readonly string[] Kinds = ["events-failed", "events-quarantined", "events-backlog", "quota-exhausted", "denied-spike", "error-spike"];
    private static readonly TimeSpan BacklogLimit = TimeSpan.FromMinutes(10);
    private const int DeniedLimit = 200;
    private const int ErrorLimit = 20;

    public async Task<SchoolStatusReport> CheckAsync(string schoolId, CancellationToken ct = default)
    {
        var view = await schools.GetOperationsAsync(schoolId, ct);
        var alerts = new List<SchoolAlert>();
        var age = view.OldestPendingEventAt is { } oldest ? DateTime.UtcNow - oldest : TimeSpan.Zero;
        Add("events-failed", view.Events[nameof(SchoolEventStatus.Failed)], 1);
        Add("events-quarantined", view.Events[nameof(SchoolEventStatus.Quarantined)], 1);
        // 停校或人工暂停期间的积压是预期结果。
        if (!view.DeliveryPaused && view.Status is (SchoolStatus.Active or SchoolStatus.Pilot) && age > BacklogLimit)
            alerts.Add(new SchoolAlert("events-backlog", $"{(int)age.TotalMinutes} min"));
        Add("quota-exhausted", traffic.Recent(schoolId, "limited"), 1);
        Add("denied-spike", traffic.Recent(schoolId, "denied"), DeniedLimit);
        Add("error-spike", traffic.Recent(schoolId, "error"), ErrorLimit);

        SchoolMetrics.PendingEvents.WithLabels(schoolId).Set(view.Events[nameof(SchoolEventStatus.Pending)]);
        SchoolMetrics.OldestPendingSeconds.WithLabels(schoolId).Set(age.TotalSeconds);
        foreach (var kind in Kinds) SchoolMetrics.Alerts.WithLabels(schoolId, kind).Set(alerts.Any(a => a.Kind == kind) ? 1 : 0);
        return new SchoolStatusReport(view, alerts);

        void Add(string kind, int count, int limit)
        {
            if (count >= limit) alerts.Add(new SchoolAlert(kind, count.ToString()));
        }
    }
}

public sealed class SchoolMonitorService(ISchoolDirectory directory, SchoolMonitor monitor, ILogger<SchoolMonitorService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                foreach (var school in await directory.ListOperationalAsync(stoppingToken))
                    foreach (var alert in (await monitor.CheckAsync(school.Id, stoppingToken)).Alerts)
                        logger.LogWarning("School alert {Alert} for {SchoolId}: {Detail}", alert.Kind, school.Id, alert.Detail);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "School monitoring failed; retrying");
            }
    }
}
