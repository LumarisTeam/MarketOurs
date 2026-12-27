using MarketOurs.Data.DataModels;

namespace MarketOurs.Data.Schools;

public enum SchoolContextKind
{
    /// <summary>校内业务：只读写一所学校的校内数据，不能修改平台账号。</summary>
    School,

    /// <summary>旧版白名单入口：固定 xauat，并在同一事务内维护旧账号与同 Id 成员。</summary>
    LegacyXauat,

    /// <summary>平台目录只读：不能读取校内数据，也不能写入任何数据。</summary>
    PlatformRead,

    /// <summary>平台流程写入：学校目录、账号、平台角色等；仍不能读写校内数据。</summary>
    PlatformWrite,

    /// <summary>
    /// 入校、开校、转校等受控流程：在一个事务内写一所学校的数据、账号与流程记录。
    /// 只在本程序集的专用存储中创建，流程自行核对学校状态。
    /// </summary>
    Lifecycle
}

/// <summary>
/// 发起写入的会话身份及签发时的各代次。写入事务内会锁定并核对，已撤权或停校的请求无法提交。
/// </summary>
public sealed record SchoolActor(string AccountId, int AccountVersion, string MemberId, int AccessVersion, int SchoolEpoch);

/// <summary>一次请求或一批后台任务的不可变学校上下文。没有任何隐式默认值。</summary>
public sealed record SchoolContext
{
    private SchoolContext(SchoolContextKind kind, string? schoolId, string? slug, SchoolStatus? status,
        SchoolReadPolicy? readPolicy, SchoolFeatures? features = null)
    {
        Kind = kind;
        SchoolId = schoolId;
        Slug = slug;
        Status = status;
        ReadPolicy = readPolicy;
        Features = features;
    }

    public SchoolContextKind Kind { get; }
    public string? SchoolId { get; }
    public string? Slug { get; }

    /// <summary>仅由目录解析得到的上下文带有状态与可见范围；后台上下文为空，不得据此放行读取。</summary>
    public SchoolStatus? Status { get; }
    public SchoolReadPolicy? ReadPolicy { get; }
    public SchoolFeatures? Features { get; }

    public bool HasSchool => Kind is SchoolContextKind.School or SchoolContextKind.LegacyXauat or SchoolContextKind.Lifecycle;

    /// <summary>旧版白名单与 xauat 后台任务专用。</summary>
    public static SchoolContext LegacyXauat { get; } =
        new(SchoolContextKind.LegacyXauat, XauatSchool.Id, XauatSchool.Slug, null, null);

    internal static SchoolContext PlatformRead { get; } = new(SchoolContextKind.PlatformRead, null, null, null, null);
    internal static SchoolContext PlatformWrite { get; } = new(SchoolContextKind.PlatformWrite, null, null, null, null);

    internal static SchoolContext Lifecycle(string schoolId) =>
        new(SchoolContextKind.Lifecycle, Require(schoolId), null, null, null);

    public static SchoolContext FromDirectory(SchoolDirectoryEntry school)
    {
        ArgumentNullException.ThrowIfNull(school);
        return new SchoolContext(SchoolContextKind.School, Require(school.Id), school.Slug, school.Status, school.ReadPolicy, school.Features);
    }

    /// <summary>
    /// 后台任务按消息中的学校显式绑定。缺少学校时抛出，由消费者隔离该消息，绝不回退到默认校。
    /// xauat 任务仍需维护旧账号字段，因此使用旧版上下文。
    /// </summary>
    public static SchoolContext ForBackground(string? schoolId) =>
        Require(schoolId) == XauatSchool.Id
            ? LegacyXauat
            : new SchoolContext(SchoolContextKind.School, schoolId, null, null, null);

    private static string Require(string? schoolId) => string.IsNullOrWhiteSpace(schoolId)
        ? throw new SchoolContextMissingException("缺少学校上下文")
        : schoolId;
}

/// <summary>学校目录条目，由专用平台只读查询返回。</summary>
public sealed record SchoolDirectoryEntry(
    string Id,
    string Slug,
    string Name,
    SchoolStatus Status,
    SchoolReadPolicy ReadPolicy,
    SchoolJoinPolicy JoinPolicy,
    int PolicyVersion)
{
    public SchoolFeatures Features { get; init; } = new(true, true, true);
    public string Description { get; init; } = "";
    public string Region { get; init; } = "";
    public string? LogoUrl { get; init; }
    public bool DeliveryPaused { get; init; }
    public int? RequestLimitPerMinute { get; init; }
    public int? UploadLimitPerDay { get; init; }
}

/// <summary>学校级功能开关。</summary>
public sealed record SchoolFeatures(bool TeacherReviews, bool PostReviewRequired, bool HotList);

/// <summary>没有绑定学校时访问校内数据。始终失败关闭。</summary>
public sealed class SchoolContextMissingException(string message) : InvalidOperationException(message);

/// <summary>写入违反学校归属或上下文权限。</summary>
public sealed class SchoolIsolationException(string message) : InvalidOperationException(message);

public interface ISchoolContextAccessor
{
    SchoolContext? Current { get; }

    /// <summary>每个作用域只能绑定一次；重复绑定同一上下文无副作用，改绑抛出异常。</summary>
    void Bind(SchoolContext context);

    /// <summary>本请求经过验证的会话身份；后台任务为空。</summary>
    SchoolActor? Actor { get; }

    /// <summary>由会话验证设置一次，之后不可更换。</summary>
    void SetActor(SchoolActor actor);
}

public sealed class SchoolContextAccessor : ISchoolContextAccessor
{
    private SchoolContext? _current;
    private SchoolActor? _actor;

    public SchoolActor? Actor => Volatile.Read(ref _actor);

    public void SetActor(SchoolActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var previous = Interlocked.CompareExchange(ref _actor, actor, null);
        if (previous != null && previous != actor)
            throw new SchoolIsolationException("请求身份已确定，不能在同一作用域内更换");
    }

    public SchoolContext? Current => Volatile.Read(ref _current);

    public void Bind(SchoolContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var previous = Interlocked.CompareExchange(ref _current, context, null);
        if (previous != null && previous != context)
            throw new SchoolIsolationException("学校上下文已绑定，不能在同一作用域内更换");
    }
}
