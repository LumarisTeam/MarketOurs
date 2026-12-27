using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Data.Schools;

public interface ISchoolDirectory
{
    Task<SchoolDirectoryEntry?> FindBySlugAsync(string slug, CancellationToken cancellationToken = default);
    Task<SchoolDirectoryEntry?> FindByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>正在运营的学校（含内测），供后台任务逐校执行。</summary>
    Task<IReadOnlyList<SchoolDirectoryEntry>> ListOperationalAsync(CancellationToken cancellationToken = default);

    /// <summary>公共目录：只列出正式运营的学校。筹备、内测、暂停与归档均不出现。</summary>
    Task<IReadOnlyList<SchoolDirectoryEntry>> ListPublicAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// 专用平台目录查询，与校内仓储分离。只返回目录字段，每次读取数据库，停校等状态变化立即生效。
/// </summary>
public sealed class SchoolDirectory(MarketContextPool pool) : ISchoolDirectory
{
    public async Task<SchoolDirectoryEntry?> FindBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug)) return null;
        await using var context = pool.LeasePlatformRead();
        var school = await context.Schools.AsNoTracking().SingleOrDefaultAsync(s => s.Slug == slug, cancellationToken);
        return school == null ? null : ToEntry(school);
    }

    public async Task<SchoolDirectoryEntry?> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeasePlatformRead();
        var school = await context.Schools.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        return school == null ? null : ToEntry(school);
    }

    public async Task<IReadOnlyList<SchoolDirectoryEntry>> ListPublicAsync(CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeasePlatformRead();
        var schools = await context.Schools.AsNoTracking().Where(s => s.Status == SchoolStatus.Active)
            .OrderBy(s => s.Name).ToListAsync(cancellationToken);
        return schools.Select(ToEntry).ToList();
    }

    public async Task<IReadOnlyList<SchoolDirectoryEntry>> ListOperationalAsync(CancellationToken cancellationToken = default)
    {
        await using var context = pool.LeasePlatformRead();
        var schools = await context.Schools.AsNoTracking().Where(s => s.Status == SchoolStatus.Active || s.Status == SchoolStatus.Pilot)
            .OrderBy(s => s.Id).ToListAsync(cancellationToken);
        return schools.Select(ToEntry).ToList();
    }

    internal static SchoolDirectoryEntry ToEntry(SchoolModel s) =>
        new(s.Id, s.Slug, s.Name, s.Status, s.ReadPolicy, s.JoinPolicy, s.PolicyVersion)
        {
            Features = new SchoolFeatures(s.TeacherReviewEnabled, s.PostReviewRequired, s.HotListEnabled),
            Description = s.Description, Region = s.Region, LogoUrl = s.LogoUrl,
            DeliveryPaused = s.DeliveryPaused, RequestLimitPerMinute = s.RequestLimitPerMinute, UploadLimitPerDay = s.UploadLimitPerDay
        };
}
