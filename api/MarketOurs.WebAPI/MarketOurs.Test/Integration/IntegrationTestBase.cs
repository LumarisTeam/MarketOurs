using MarketOurs.Data;
using MarketOurs.Data.Schools;
using MarketOurs.Test.MultiSchool;
using Microsoft.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;
using StackExchange.Redis;

namespace MarketOurs.Test.Integration;

public abstract class IntegrationTestBase
{
    /// <summary>
    /// 控制当前集成测试类是否强制启用严格门禁（不可因 Docker 缺失跳过）。
    /// 默认跟随全局 MARKETOURS_REQUIRE_INTEGRATION；关键 M0 环境验证类可覆写为 true。
    /// </summary>
    protected virtual bool RequireIntegrationGate => TestAssemblySetup.IsStrictGateEnabled;

    [SetUp]
    public void CheckDocker()
    {
        IntegrationGateEvaluator.Enforce(
            TestAssemblySetup.EnvironmentState,
            RequireIntegrationGate);
    }

    protected MarketContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MarketContext>()
            .UseNpgsql(TestAssemblySetup.DbConnectionString, o => o.UseParadeDb())
            .Options;
        return new MarketContext(options).Bind(SchoolContext.LegacyXauat);
    }

    protected IConnectionMultiplexer CreateRedisConnection()
    {
        return ConnectionMultiplexer.Connect(TestAssemblySetup.RedisConnectionString!);
    }

    /// <summary>
    /// 创建纯内存模拟的外部依赖集合（邮箱、推送、OAuth/审核回调），确保测试不产生任何真实外发请求。
    /// </summary>
    protected SimulatedExternalServices CreateSimulatedExternalServices() => new();
}
