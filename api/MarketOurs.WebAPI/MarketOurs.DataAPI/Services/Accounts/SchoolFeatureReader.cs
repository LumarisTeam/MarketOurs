using MarketOurs.Data.Schools;

namespace MarketOurs.DataAPI.Services.Accounts;

/// <summary>读取当前学校的功能开关。每次查询目录，不缓存，关闭后立即在界面接口、搜索与后台任务生效。</summary>
public interface ISchoolFeatureReader
{
    Task<SchoolFeatures> GetAsync(CancellationToken ct = default);
}

public sealed class SchoolFeatureReader(ISchoolDirectory directory, ISchoolContextAccessor school) : ISchoolFeatureReader
{
    public async Task<SchoolFeatures> GetAsync(CancellationToken ct = default)
    {
        if (school.Current is not { SchoolId: { } id } current) throw new SchoolContextMissingException("没有学校上下文");
        return current.Features ?? (await directory.FindByIdAsync(id, ct))?.Features
               ?? throw new SchoolContextMissingException("学校不存在");
    }
}
