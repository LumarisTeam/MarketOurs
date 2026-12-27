using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace MarketOurs.Data.Schools;

/// <summary>
/// 唯一持有原始上下文池的类型。每次借出都必须给出上下文，归还时由 <see cref="MarketContext"/> 清除绑定；
/// 不提供未绑定的借出方式，业务代码无法绕过学校守卫取得原始工厂。
/// </summary>
public sealed class MarketContextPool(DbContextOptions<MarketContext> options, int poolSize = 64)
{
    private readonly PooledDbContextFactory<MarketContext> _pool = new(options, poolSize);

    public MarketContext Lease(SchoolContext? context, SchoolActor? actor = null)
    {
        if (context is not { HasSchool: true })
            throw new SchoolContextMissingException("没有学校上下文，拒绝创建校内数据库会话");
        if (context.Kind == SchoolContextKind.Lifecycle)
            throw new SchoolIsolationException("流程会话只能由专用存储创建");
        return _pool.CreateDbContext().Bind(context, actor);
    }

    /// <summary>平台目录只读会话，仅供本程序集内的专用查询使用。</summary>
    internal MarketContext LeasePlatformRead() => _pool.CreateDbContext().Bind(SchoolContext.PlatformRead);

    internal MarketContext LeasePlatformWrite() => _pool.CreateDbContext().Bind(SchoolContext.PlatformWrite);
    internal MarketContext LeaseLifecycle(string schoolId) => _pool.CreateDbContext().Bind(SchoolContext.Lifecycle(schoolId));

    /// <summary>迁移、就绪检查会话：不绑定学校，校内查询与写入均会失败。</summary>
    internal MarketContext LeaseUnbound() => _pool.CreateDbContext();
}

/// <summary>按作用域内的学校上下文借出数据库会话；没有绑定学校时拒绝。</summary>
public sealed class SchoolDbContextFactory(MarketContextPool pool, ISchoolContextAccessor accessor)
    : IDbContextFactory<MarketContext>
{
    public MarketContext CreateDbContext() => pool.Lease(accessor.Current, accessor.Actor);
}
