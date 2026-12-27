using MarketOurs.Data.Schools;

namespace MarketOurs.DataAPI.Services.Schools;

/// <summary>
/// 部署级开校锁。默认关闭：迁移、切换和首校观察期间不能创建第二校。
/// 观察检查通过并经人工批准后，部署方以 SCHOOL_CREATION_APPROVAL 填写批准记录号并重启实例才会打开；它不替代平台权限、幂等与状态机检查。
/// </summary>
public sealed record SchoolCreationGate(string? ApprovalReference)
{
    public const string Variable = "SCHOOL_CREATION_APPROVAL";
    private const int MinimumLength = 8;

    public bool IsOpen => ApprovalReference?.Trim().Length >= MinimumLength;

    public static SchoolCreationGate FromEnvironment() => new(Environment.GetEnvironmentVariable(Variable));

    public void Require()
    {
        if (!IsOpen) throw new SchoolOperationException(SchoolFailure.PreconditionFailed, "开校尚未解锁：须先完成首校观察检查并取得批准记录");
    }
}
