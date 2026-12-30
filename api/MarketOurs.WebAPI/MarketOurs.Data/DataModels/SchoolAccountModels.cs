using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using MarketOurs.Data.Schools;

namespace MarketOurs.Data.DataModels;

[JsonConverter(typeof(JsonStringEnumConverter<AccountAppealKind>))]
public enum AccountAppealKind { Suspension, HistoricalContent }
[JsonConverter(typeof(JsonStringEnumConverter<AccountAppealStatus>))]
public enum AccountAppealStatus { Pending, Approved, Rejected }

[Table("school_join_requests")]
public class SchoolJoinRequestModel : ISchoolOwned
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string AccountId { get; set; } = "";
    [MaxLength(256)] public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool Rejected { get; set; }
}

/// <summary>入校结果：同一请求号重复提交返回同一账号与成员，不重复核销邀请。</summary>
[Table("school_enrollments")]
public class SchoolEnrollmentModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string RequestId { get; set; } = "";
    [Required, MaxLength(64)] public string AccountId { get; set; } = "";
    [Required, MaxLength(64)] public string MemberId { get; set; } = "";
    [Required, MaxLength(64)] public string PayloadHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>平台命令的幂等记录：操作者、命令、目标与幂等键唯一；载荷不同即冲突。</summary>
[Table("platform_operations")]
public class PlatformOperationModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string ActorAccountId { get; set; } = "";
    [Required, MaxLength(64)] public string Command { get; set; } = "";
    [Required(AllowEmptyStrings = true), MaxLength(64)] public string TargetId { get; set; } = "";
    [Required, MaxLength(128)] public string IdempotencyKey { get; set; } = "";
    [Required, MaxLength(64)] public string PayloadHash { get; set; } = "";
    [Required] public string Result { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>学校初始化操作；重试在同一学校的未完成步骤上继续，并保留每次尝试的结果。</summary>
[Table("school_provisioning_operations")]
public class SchoolProvisioningOperationModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    [Required, MaxLength(64)] public string TemplateId { get; set; } = "";
    public int TemplateVersion { get; set; }
    public SchoolProvisioningStatus Status { get; set; } = SchoolProvisioningStatus.Running;
    [MaxLength(64)] public string? Step { get; set; }
    [MaxLength(512)] public string? Error { get; set; }
    [Required, MaxLength(64)] public string ActorAccountId { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>账号向平台提交的申诉：校级处分复核，或转校后请求撤下历史内容。</summary>
[Table("account_appeals")]
public class AccountAppealModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string AccountId { get; set; } = "";
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    [Required, MaxLength(64)] public string MemberId { get; set; } = "";
    public AccountAppealKind Kind { get; set; }
    [MaxLength(32)] public string? TargetType { get; set; }
    [MaxLength(64)] public string? TargetId { get; set; }
    [Required, MaxLength(1024)] public string Statement { get; set; } = "";
    public AccountAppealStatus Status { get; set; } = AccountAppealStatus.Pending;
    [MaxLength(64)] public string? DecidedByAccountId { get; set; }
    [MaxLength(512)] public string? DecisionReason { get; set; }
    public DateTime? DecidedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}
