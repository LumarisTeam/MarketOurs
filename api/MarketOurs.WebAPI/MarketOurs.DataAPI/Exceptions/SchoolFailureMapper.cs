using MarketOurs.Data.Schools;

namespace MarketOurs.DataAPI.Exceptions;

/// <summary>受控流程失败原因到业务码与 HTTP 状态的唯一映射。</summary>
public static class SchoolFailureMapper
{
    public static BusinessException ToException(SchoolOperationException ex)
    {
        var (code, status) = ex.Failure switch
        {
            SchoolFailure.Validation => (ErrorCode.ParameterValidationFailed, 400),
            SchoolFailure.NotFound => (ErrorCode.OperationFailed, 404),
            SchoolFailure.SchoolNotFound => (ErrorCode.SchoolNotFound, 404),
            SchoolFailure.SchoolUnavailable => (ErrorCode.SchoolSuspended, 403),
            SchoolFailure.AccessRevoked => (ErrorCode.Unauthorized, 401),
            SchoolFailure.Forbidden => (ErrorCode.InsufficientPermission, 403),
            SchoolFailure.AccountDisabled => (ErrorCode.AccountDisabled, 403),
            SchoolFailure.MemberSuspended or SchoolFailure.SanctionReview => (ErrorCode.MemberSuspended, 403),
            SchoolFailure.JoinClosed or SchoolFailure.EligibilityRequired => (ErrorCode.SchoolEligibilityRequired, 403),
            SchoolFailure.InviteInvalid => (ErrorCode.InvitationInvalid, 403),
            SchoolFailure.BoundElsewhere => (ErrorCode.BoundToOtherSchool, 409),
            SchoolFailure.AccountExists => (ErrorCode.AccountAlreadyExists, 409),
            SchoolFailure.ContactTaken => (ErrorCode.EmailAlreadyRegistered, 409),
            SchoolFailure.ContactUnclaimed => (ErrorCode.ContactUnclaimed, 409),
            SchoolFailure.IdentityConflict => (ErrorCode.OAuthAccountAlreadyLinked, 409),
            SchoolFailure.IdempotencyConflict or SchoolFailure.VersionConflict => (ErrorCode.VersionConflict, 409),
            SchoolFailure.InvalidTransition => (ErrorCode.InvalidStateTransition, 409),
            SchoolFailure.PreconditionFailed => (ErrorCode.PreconditionNotMet, 409),
            SchoolFailure.LastAdmin => (ErrorCode.LastSchoolAdmin, 409),
            SchoolFailure.SlugTaken => (ErrorCode.ResourceAlreadyExists, 409),
            _ => (ErrorCode.OperationFailed, 400)
        };
        return new BusinessException(code, ex.Message, status, null, ex);
    }
}
