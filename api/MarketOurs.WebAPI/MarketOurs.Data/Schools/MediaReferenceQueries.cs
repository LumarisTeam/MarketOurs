using Microsoft.EntityFrameworkCore;

namespace MarketOurs.Data.Schools;

/// <summary>
/// 平台级只读核对：对象文件在 T13 分校之前仍为全局共享，删除前必须确认没有任何学校引用。
/// 只返回是否存在引用，不返回归属或内容。这是唯一允许关闭学校过滤器的业务查询。
/// </summary>
public static class MediaReferenceQueries
{
    public static async Task<bool> IsReferencedByAnySchoolAsync(MarketContext context, string objectName,
        CancellationToken cancellationToken = default) =>
        await context.Posts.IgnoreQueryFilters()
            .AnyAsync(p => p.Images.Any(i => i.Contains(objectName)), cancellationToken) ||
        await context.Commits.IgnoreQueryFilters()
            .AnyAsync(c => c.Images.Any(i => i.Contains(objectName)), cancellationToken) ||
        await context.SchoolMembers.IgnoreQueryFilters()
            .AnyAsync(m => m.Avatar.Contains(objectName), cancellationToken) ||
        await context.Users.AnyAsync(u => u.Avatar.Contains(objectName), cancellationToken);
}
