using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MarketOurs.Data.DataModels;

public enum BackfillBatchStatus { Running, Blocked, Reconciled, Superseded }

/// <summary>历史回填批次。同一时间只允许一个未完成批次。</summary>
[Table("school_backfill_batches")]
public class SchoolBackfillBatchModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = "";
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    public BackfillBatchStatus Status { get; set; }
    public int RunCount { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ReconciledAt { get; set; }
}

/// <summary>每张表的检查点。LastKey 只用于首轮附件扫描；其余表按“尚未归属”查找，不依赖主键顺序。</summary>
[Table("school_backfill_checkpoints")]
public class SchoolBackfillCheckpointModel
{
    [MaxLength(64)] public string BatchId { get; set; } = "";
    [MaxLength(64)] public string Step { get; set; } = "";
    [MaxLength(64)] public string? LastKey { get; set; }
    public long Processed { get; set; }
    public bool Completed { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>批次开始时的主键/关系键快照，用于重建预期集合；从不用于写回业务表。</summary>
[Table("school_backfill_baseline")]
public class SchoolBackfillBaselineModel
{
    [MaxLength(64)] public string BatchId { get; set; } = "";
    [MaxLength(64)] public string TableName { get; set; } = "";
    [MaxLength(64)] public string Key1 { get; set; } = "";
    [MaxLength(64)] public string Key2 { get; set; } = "";
}

/// <summary>扩展阶段由数据库触发器写入的增删改日志；收紧后触发器移除，记录保留作证据。</summary>
[Table("school_change_log")]
public class SchoolChangeLogModel
{
    [Key] public long Seq { get; set; }
    [Required, MaxLength(64)] public string TableName { get; set; } = "";
    [Required, MaxLength(64)] public string Key1 { get; set; } = "";
    [Required(AllowEmptyStrings = true), MaxLength(64)] public string Key2 { get; set; } = "";
    [Required, MaxLength(1)] public string Op { get; set; } = "";

    /// <summary>批次建立快照时已经提交的变更记入该批次基线。</summary>
    [MaxLength(64)] public string? BaselineBatchId { get; set; }
    [MaxLength(64)] public string? ProcessedBatchId { get; set; }
}

/// <summary>每次对账的完整脱敏报告，只追加。</summary>
[Table("school_reconciliation_reports")]
public class SchoolReconciliationReportModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = "";
    [Required, MaxLength(64)] public string BatchId { get; set; } = "";
    public int RunNumber { get; set; }
    public bool Passed { get; set; }
    [Required] public string Report { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
