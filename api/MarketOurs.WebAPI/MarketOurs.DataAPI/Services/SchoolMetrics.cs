using Prometheus;

namespace MarketOurs.DataAPI.Services;

/// <summary>按学校区分的运行指标。标签只含内部学校 ID、事件类型与结果，不含任何成员或内容信息。</summary>
public static class SchoolMetrics
{
    public static readonly Counter Requests = Metrics.CreateCounter("marketours_school_requests_total",
        "Requests per school, controller action and outcome.", ["school", "action", "outcome"]);

    public static readonly Counter Events = Metrics.CreateCounter("marketours_school_events_total",
        "Processed school events per school, type and result.", ["school", "type", "result"]);

    public static readonly Gauge PendingEvents = Metrics.CreateGauge("marketours_school_events_pending",
        "Pending school events per school.", ["school"]);

    public static readonly Gauge OldestPendingSeconds = Metrics.CreateGauge("marketours_school_events_oldest_pending_seconds",
        "Age of the oldest pending event per school.", ["school"]);

    public static readonly Gauge Alerts = Metrics.CreateGauge("marketours_school_alerts",
        "Active alerts per school and kind.", ["school", "alert"]);
}
