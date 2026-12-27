using MarketOurs.Data.Schools;
using Microsoft.Extensions.DependencyInjection;

namespace MarketOurs.DataAPI.Services;

public static class SchoolScopes
{
    /// <summary>
    /// 为一条消息或一批任务建立独立作用域并显式绑定学校。缺少学校时抛出，调用方须隔离该任务。
    /// 上下文工厂在未绑定时拒绝创建会话，因此遗漏绑定只会失败，不会落到其他学校。
    /// </summary>
    public static IServiceScope CreateSchoolScope(this IServiceProvider provider, string? schoolId) =>
        Bind(provider.CreateScope(), schoolId);

    /// <inheritdoc cref="CreateSchoolScope(IServiceProvider,string?)"/>
    public static IServiceScope CreateSchoolScope(this IServiceScopeFactory factory, string? schoolId) =>
        Bind(factory.CreateScope(), schoolId);

    private static IServiceScope Bind(IServiceScope scope, string? schoolId)
    {
        try
        {
            var context = SchoolContext.ForBackground(schoolId);
            scope.ServiceProvider.GetService<ISchoolContextAccessor>()?.Bind(context);
            return scope;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }
}
