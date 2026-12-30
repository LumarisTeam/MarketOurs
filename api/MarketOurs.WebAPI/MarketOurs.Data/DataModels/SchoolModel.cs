using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using MarketOurs.Data.Schools;

namespace MarketOurs.Data.DataModels;

[JsonConverter(typeof(JsonStringEnumConverter<SchoolStatus>))]
public enum SchoolStatus { Draft, Pilot, Active, Suspended, Archived }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolReadPolicy>))]
public enum SchoolReadPolicy { Public, MembersOnly }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolJoinPolicy>))]
public enum SchoolJoinPolicy { Closed, Open, Invite, VerifiedDomain, CampusSSO, InviteOrReview }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolProvisioningStatus>))]
public enum SchoolProvisioningStatus { Pending, Running, Ready, Failed }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolMemberStatus>))]
public enum SchoolMemberStatus { Active, Suspended, Left }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolMemberRole>))]
public enum SchoolMemberRole { Member, Moderator, SchoolAdmin }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolJoinSource>))]
public enum SchoolJoinSource { Legacy, Open, Invite, AdminInvite, VerifiedDomain, CampusSSO, Transfer, Review }
[JsonConverter(typeof(JsonStringEnumConverter<PlatformRole>))]
public enum PlatformRole { PlatformAdmin, PlatformAuditor }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolInvitePurpose>))]
public enum SchoolInvitePurpose { Member, SchoolAdmin }
[JsonConverter(typeof(JsonStringEnumConverter<TransferRequestStatus>))]
public enum TransferRequestStatus { Pending, Approved, Rejected, Cancelled, Expired }
[JsonConverter(typeof(JsonStringEnumConverter<AuditResult>))]
public enum AuditResult { Succeeded, Rejected, Failed }
[JsonConverter(typeof(JsonStringEnumConverter<SchoolEventStatus>))]
public enum SchoolEventStatus { Pending, Processing, Delivered, Failed, Quarantined }

/// <summary>学校（租户）目录。内部关联始终使用 Id；Slug 唯一且归档后不复用。</summary>
[Table("schools")]
public class SchoolModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = "";
    [Required, MaxLength(64)] public string Slug { get; set; } = "";
    [Required, MaxLength(128)] public string Name { get; set; } = "";
    public SchoolStatus Status { get; set; } = SchoolStatus.Draft;

    /// <summary>暂停前的状态，恢复时使用。</summary>
    public SchoolStatus? StatusBeforeSuspension { get; set; }
    public SchoolReadPolicy ReadPolicy { get; set; } = SchoolReadPolicy.MembersOnly;
    public SchoolJoinPolicy JoinPolicy { get; set; } = SchoolJoinPolicy.Invite;
    public SchoolProvisioningStatus ProvisioningStatus { get; set; } = SchoolProvisioningStatus.Pending;
    public int PolicyVersion { get; set; } = 1;

    /// <summary>会话代次：暂停、归档时递增，使此前签发的本校会话永久失效，恢复后也不会复活。</summary>
    public int SessionEpoch { get; set; } = 1;
    [Required(AllowEmptyStrings = true), MaxLength(1024)] public string Description { get; set; } = "";
    [Required(AllowEmptyStrings = true), MaxLength(128)] public string Region { get; set; } = "";
    [MaxLength(512)] public string? LogoUrl { get; set; }

    /// <summary>VerifiedDomain 准入允许的邮箱域，小写、逗号分隔、精确匹配。</summary>
    [Required(AllowEmptyStrings = true), MaxLength(2048)] public string VerifiedDomains { get; set; } = "";

    /// <summary>CampusSSO 准入允许的身份源命名空间，逗号分隔。凭据只在服务端配置。</summary>
    [Required(AllowEmptyStrings = true), MaxLength(2048)] public string CampusNamespaces { get; set; } = "";
    public int? MemberLimit { get; set; }
    public bool TeacherReviewEnabled { get; set; } = true;
    public bool PostReviewRequired { get; set; } = true;
    public bool HotListEnabled { get; set; } = true;

    /// <summary>平台独立暂停该校的后台消费与外发；校内业务照常，事件保留待恢复。</summary>
    public bool DeliveryPaused { get; set; }

    /// <summary>校级配额；为空时使用部署默认值。</summary>
    public int? RequestLimitPerMinute { get; set; }
    public int? UploadLimitPerDay { get; set; }
    [MaxLength(64)] public string? TemplateId { get; set; }
    public int? TemplateVersion { get; set; }

    /// <summary>初始化下一步；失败时即重试位置。</summary>
    [MaxLength(64)] public string? ProvisioningStep { get; set; }
    [MaxLength(512)] public string? ProvisioningError { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public bool IsOperational => Status is SchoolStatus.Active or SchoolStatus.Pilot;
    public string[] SplitDomains() => VerifiedDomains.Split(',', StringSplitOptions.RemoveEmptyEntries);
    public string[] SplitCampusNamespaces() => CampusNamespaces.Split(',', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>
/// 校内成员：帖子、评论、关系等业务数据的作者身份。
/// 历史 xauat 成员的 Id 等于旧账号 Id，其余成员独立生成，二者不得假定相等。
/// </summary>
[Table("school_members")]
public class SchoolMemberModel : ISchoolOwned
{
    [Key, MaxLength(64)] public string Id { get; set; } = "";
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    public SchoolModel? School { get; set; }
    [Required, MaxLength(64)] public string AccountId { get; set; } = "";
    public UserModel? Account { get; set; }
    public SchoolMemberStatus Status { get; set; } = SchoolMemberStatus.Active;
    public SchoolMemberRole Role { get; set; } = SchoolMemberRole.Member;
    [Required, MaxLength(128)] public string Name { get; set; } = "";
    [Required(AllowEmptyStrings = true), MaxLength(128)] public string Avatar { get; set; } = "";
    [Required(AllowEmptyStrings = true), MaxLength(1024)] public string Info { get; set; } = "";
    public SchoolJoinSource JoinSource { get; set; } = SchoolJoinSource.Invite;

    /// <summary>校籍认证时间。历史注册不能推断认证，回填时保持为空。</summary>
    public DateTime? VerifiedAt { get; set; }

    /// <summary>校内推送偏好。设备令牌须在会话复核后另行绑定，不随回填复制。</summary>
    [MaxLength(2048)] public string? PushSettings { get; set; }

    /// <summary>授权代次：角色或状态变化时递增，使旧令牌在下一次受限请求失效。资料修改不影响它。</summary>
    public int AccessVersion { get; set; } = 1;

    /// <summary>最近一次校级处分。离校、转校后仍保留，重入时须平台复核。</summary>
    public DateTime? SuspendedAt { get; set; }
    [MaxLength(512)] public string? SuspensionReason { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LeftAt { get; set; }

    public List<PostModel> Posts { get; set; } = [];
    public List<CommentModel> Comments { get; set; } = [];
    public List<PostModel> LikePosts { get; set; } = [];
    public List<PostModel> DislikesPosts { get; set; } = [];
    public List<CommentModel> LikeComments { get; set; } = [];
    public List<CommentModel> DislikesComments { get; set; } = [];
    public List<SchoolMemberModel> Following { get; set; } = [];
    public List<SchoolMemberModel> Followers { get; set; } = [];
    public List<SchoolMemberModel> BlockedUsers { get; set; } = [];
    public List<SchoolMemberModel> BlockedBy { get; set; } = [];

    /// <summary>
    /// 校内公开资料视图，Id 为成员 Id。不含邮箱、手机号、密码、第三方身份或平台角色。
    /// </summary>
    public UserModel ToProfileView() => new()
    {
        Id = Id,
        Name = Name,
        Avatar = Avatar,
        Info = Info,
        Role = Role == SchoolMemberRole.SchoolAdmin ? "Admin" : "User",
        IsActive = Status == SchoolMemberStatus.Active,
        CreatedAt = JoinedAt
    };
}

/// <summary>第三方身份：命名空间（发行方 + 必要的应用范围）与 Subject 联合唯一。</summary>
[Table("external_identities")]
public class ExternalIdentityModel
{
    public const string GitHub = "https://github.com";
    public const string Google = "https://accounts.google.com";
    public const string Weixin = "weixin:marketours-legacy-app";
    public const string Ours = "ours:marketours-legacy-app";

    /// <summary>旧账号字段对应的命名空间。</summary>
    public static readonly (string Namespace, Func<UserModel, string?> Read)[] LegacyColumns =
    [
        (GitHub, u => u.GithubId), (Google, u => u.GoogleId), (Weixin, u => u.WeixinId), (Ours, u => u.OursId)
    ];

    /// <summary>登录提供方名称到身份源命名空间；未知提供方返回空。</summary>
    public static string? NamespaceOf(string? provider) => provider?.ToLowerInvariant() switch
    {
        "github" => GitHub,
        "google" => Google,
        "weixin" => Weixin,
        "ours" => Ours,
        _ => null
    };

    /// <summary>同步旧账号字段，供兼容期资料页显示绑定状态。</summary>
    public static void WriteLegacyColumn(UserModel user, string ns, string? subject)
    {
        switch (ns)
        {
            case GitHub: user.GithubId = subject; break;
            case Google: user.GoogleId = subject; break;
            case Weixin: user.WeixinId = subject; break;
            case Ours: user.OursId = subject; break;
        }
    }

    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string AccountId { get; set; } = "";
    [Required, MaxLength(128)] public string Namespace { get; set; } = "";
    [Required, MaxLength(256)] public string Subject { get; set; } = "";
    [Required, MaxLength(32)] public string Source { get; set; } = "Binding";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>平台权限授予记录，与校内角色完全独立。旧 Admin 不会自动获得任何平台权限。</summary>
[Table("platform_roles")]
public class PlatformRoleModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string AccountId { get; set; } = "";
    public PlatformRole Role { get; set; }
    [Required, MaxLength(128)] public string GrantedBy { get; set; } = "";
    [Required, MaxLength(512)] public string Reason { get; set; } = "";
    public DateTime GrantedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
    [MaxLength(128)] public string? RevokedBy { get; set; }
}

/// <summary>入校邀请。只保存摘要，不保存邀请明文或收件人原文。</summary>
[Table("school_invites")]
public class SchoolInviteModel : ISchoolOwned
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    public SchoolInvitePurpose Purpose { get; set; }
    [Required, MaxLength(128)] public string CodeDigest { get; set; } = "";
    [MaxLength(128)] public string? RecipientDigest { get; set; }
    public int MaxUses { get; set; } = 1;
    public int UsedCount { get; set; }
    [Required, MaxLength(64)] public string IssuedByAccountId { get; set; } = "";
    [MaxLength(64)] public string? IssuedByMemberId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

/// <summary>邀请使用记录；同一账号对同一邀请只能核销一次。</summary>
[Table("school_invite_uses")]
public class SchoolInviteUseModel : ISchoolOwned
{
    [MaxLength(64)] public string InviteId { get; set; } = "";
    [MaxLength(64)] public string AccountId { get; set; } = "";
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    [Required, MaxLength(128)] public string RequestId { get; set; } = "";
    public DateTime UsedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>转校申请。跨越两校，仅由平台流程读写；待处理申请不产生第二个有效成员。</summary>
[Table("transfer_requests")]
public class TransferRequestModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string AccountId { get; set; } = "";
    [Required, MaxLength(64)] public string SourceSchoolId { get; set; } = "";
    [Required, MaxLength(64)] public string SourceMemberId { get; set; } = "";
    public int SourceMemberVersion { get; set; }
    [Required, MaxLength(64)] public string TargetSchoolId { get; set; } = "";
    [MaxLength(64)] public string? InviteId { get; set; }

    /// <summary>批准后在目标校建立或恢复的成员。</summary>
    [MaxLength(64)] public string? TargetMemberId { get; set; }
    public TransferRequestStatus Status { get; set; } = TransferRequestStatus.Pending;
    [Required(AllowEmptyStrings = true), MaxLength(512)] public string Reason { get; set; } = "";
    [MaxLength(64)] public string? DecidedByAccountId { get; set; }
    [MaxLength(512)] public string? DecisionReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

/// <summary>只追加的审计记录。SchoolId 为空仅表示纯平台操作，不表示“全部学校”。</summary>
[Table("audit_events")]
public class AuditEventModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string OperationId { get; set; } = "";
    [MaxLength(64)] public string? SchoolId { get; set; }
    [MaxLength(64)] public string? ActorAccountId { get; set; }
    [MaxLength(64)] public string? ActorMemberId { get; set; }
    [Required, MaxLength(128)] public string Action { get; set; } = "";
    [Required, MaxLength(64)] public string TargetType { get; set; } = "";
    [Required, MaxLength(64)] public string TargetId { get; set; } = "";
    [MaxLength(256)] public string? BeforeState { get; set; }
    [MaxLength(256)] public string? AfterState { get; set; }
    public AuditResult Result { get; set; }
    [MaxLength(512)] public string? Reason { get; set; }
    [MaxLength(128)] public string? RequestId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>校内附件。同一校内按对象键唯一；历史公开资源标记 IsLegacyPublic，不视为新校私有对象。</summary>
[Table("attachments")]
public class AttachmentModel : ISchoolOwned
{
    [Key, MaxLength(64)] public string Id { get; set; } = "";
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string? MemberId { get; set; }
    [Required, MaxLength(64)] public string ObjectKeyHash { get; set; } = "";
    [Required] public string ObjectKey { get; set; } = "";
    [Required, MaxLength(32)] public string Status { get; set; } = AttachmentStatus.Published;

    /// <summary>服务端识别的真实类型；历史清单中的附件为空。</summary>
    [MaxLength(64)] public string? ContentType { get; set; }
    public long Size { get; set; }

    /// <summary>未认领或已无引用时的清理时间；已发布为空。</summary>
    public DateTime? ExpiresAt { get; set; }
    public bool IsLegacyPublic { get; set; }
    public bool IsExternal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>附件状态。Temporary 可被认领或到期清理，两者以同一行的条件更新互斥；Deleting 不可再认领。</summary>
public static class AttachmentStatus
{
    public const string Temporary = "Temporary";
    public const string Published = "Published";
    public const string Deleting = "Deleting";
}

/// <summary>附件的每个使用位置；共用文件会有多行。</summary>
[Table("attachment_references")]
public class AttachmentReferenceModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string AttachmentId { get; set; } = "";
    [MaxLength(32)] public string OwnerType { get; set; } = "";
    [MaxLength(64)] public string OwnerId { get; set; } = "";
    public int Position { get; set; }
}

/// <summary>待投递的校内事件，与业务写入同事务保存；同校按 DedupKey 去重。</summary>
[Table("school_events")]
public class SchoolEventModel : ISchoolOwned
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    [Required, MaxLength(128)] public string Type { get; set; } = "";
    [Required, MaxLength(64)] public string TargetId { get; set; } = "";
    [MaxLength(64)] public string? MemberId { get; set; }
    [Required, MaxLength(256)] public string DedupKey { get; set; } = "";
    public SchoolEventStatus Status { get; set; } = SchoolEventStatus.Pending;
    public int Attempts { get; set; }
    public string? Payload { get; set; }

    /// <summary>每次领取、重置或完成都会递增；失去租约的执行者无法提交结果。</summary>
    [ConcurrencyCheck] public int Version { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? LeaseUntil { get; set; }

    /// <summary>交给外部邮件或推送服务的时间。交接后无法撤回，结果不明时不会重发。</summary>
    public DateTime? HandedOffAt { get; set; }
    [MaxLength(512)] public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; set; }
}

/// <summary>
/// 推送设备。绑定当时的学校、成员与会话及其代次；同一设备令牌全平台只属于最后绑定的成员，换号、换校即解除旧绑定。
/// </summary>
[Table("device_bindings")]
public class DeviceBindingModel : ISchoolOwned
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, MaxLength(64)] public string SchoolId { get; set; } = "";
    [Required, MaxLength(64)] public string MemberId { get; set; } = "";
    [Required, MaxLength(64)] public string AccountId { get; set; } = "";
    [Required, MaxLength(64)] public string SessionId { get; set; } = "";
    public int AccountVersion { get; set; }
    public int AccessVersion { get; set; }
    public int SchoolEpoch { get; set; }
    [Required, MaxLength(32)] public string Provider { get; set; } = "";
    [Required, MaxLength(512)] public string Token { get; set; } = "";
    [Required, MaxLength(64)] public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
