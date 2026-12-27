namespace MarketOurs.Data.Schools;

/// <summary>受控流程的失败原因；由 Web 层统一映射为业务码与 HTTP 状态。</summary>
public enum SchoolFailure
{
    Validation,
    NotFound,
    SchoolNotFound,
    SchoolUnavailable,
    AccessRevoked,
    Forbidden,
    AccountDisabled,
    MemberSuspended,
    SanctionReview,
    JoinClosed,
    EligibilityRequired,
    InviteInvalid,
    BoundElsewhere,
    AccountExists,
    IdentityConflict,
    IdempotencyConflict,
    VersionConflict,
    InvalidTransition,
    PreconditionFailed,
    LastAdmin,
    SlugTaken,
    ContactTaken,

    /// <summary>联系方式属于尚未验证的历史账号，须先认领或由平台处理。</summary>
    ContactUnclaimed
}

/// <summary>流程规则拒绝了操作。抛出时事务已回滚，不留下部分写入。</summary>
public sealed class SchoolOperationException(SchoolFailure failure, string message) : InvalidOperationException(message)
{
    public SchoolFailure Failure { get; } = failure;
}
