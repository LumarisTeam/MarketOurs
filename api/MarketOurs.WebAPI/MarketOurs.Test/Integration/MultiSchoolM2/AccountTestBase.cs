using MarketOurs.Test.Integration.MultiSchoolM1;
using MarketOurs.Test.MultiSchool;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

[NonParallelizable]
public abstract class AccountTestBase(Provider provider) : IntegrationTestBase
{
    protected const string A = "xauat";
    protected const string B = "pilot-b";
    protected const string A1 = DualSchoolFixtureFactory.A1LegacyId;
    protected const string A2 = "legacy-xauat-u-a2";
    protected const string AMod = "legacy-xauat-u-mod";
    protected const string AAdmin = "legacy-xauat-u-admin";
    protected const string B1 = DualSchoolFixtureFactory.B1AccountId;
    protected const string B1Member = DualSchoolFixtureFactory.B1MemberId;
    protected const string BAdmin = "acct-pilot-b-admin";
    protected const string BId = DualSchoolFixtureFactory.SchoolBId;
    protected const string Unbound = "acct-unbound-user";

    /// <summary>第三方登录发起方的校验值：发起时提交摘要，兑换时提交原值。</summary>
    protected static readonly string Verifier = new('v', 43);
    protected static readonly string Challenge = MarketOurs.DataAPI.Services.Accounts.OAuthChallenge.Of(Verifier);

    protected Provider Provider { get; } = provider;
    protected AccountTestHost Host = null!;
    protected override bool RequireIntegrationGate => true;

    [SetUp]
    public async Task StartHost() => Host = await AccountTestHost.StartAsync(Provider, PublicB, Configure, await CreateDatabaseAsync(), VerifyContacts);

    /// <summary>是否把全部邮箱设为已验证。历史账号用例须关闭，保留旧库中的真实验证状态。</summary>
    protected virtual bool VerifyContacts => true;

    /// <summary>返回空时使用全新安装并装入双校夹具。</summary>
    protected virtual Task<SchoolDatabase?> CreateDatabaseAsync() => Task.FromResult<SchoolDatabase?>(null);

    protected virtual bool PublicB => false;
    protected virtual void Configure(Microsoft.Extensions.DependencyInjection.IServiceCollection services) { }

    [TearDown]
    public async Task StopHost()
    {
        if (Host != null) await Host.DisposeAsync();
    }

    protected Task<long> CountAsync(string sql) => Host.Database.CountAsync("SELECT COUNT(*) FROM " + sql);

    /// <summary>账号、身份、成员与邀请核销的整体快照，用于证明拒绝没有残留。</summary>
    protected async Task<List<string>> IdentitySnapshotAsync()
    {
        var rows = new List<string>();
        foreach (var query in new[]
                 {
                     "SELECT 'user', \"id\", \"Email\", \"Phone\", \"SessionVersion\" FROM \"users\"",
                     "SELECT 'member', \"Id\", \"SchoolId\", \"AccountId\", \"Status\", \"Role\" FROM \"school_members\"",
                     "SELECT 'identity', \"AccountId\", \"Namespace\", \"Subject\" FROM \"external_identities\"",
                     "SELECT 'invite', \"Id\", \"UsedCount\" FROM \"school_invites\"",
                     "SELECT 'use', \"InviteId\", \"AccountId\" FROM \"school_invite_uses\"",
                     "SELECT 'enrollment', \"SchoolId\", \"AccountId\" FROM \"school_enrollments\""
                 })
            rows.AddRange(await Host.Database.QueryAsync(query));
        rows.Sort(StringComparer.Ordinal);
        return rows;
    }

    /// <summary>所有参与者到齐后同时发出请求。</summary>
    protected static async Task<T[]> RaceAsync<T>(params Func<Task<T>>[] actions)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new CountdownEvent(actions.Length);
        var tasks = actions.Select(action => Task.Run(async () =>
        {
            ready.Signal();
            await start.Task;
            return await action();
        })).ToArray();
        ready.Wait();
        start.SetResult();
        return await Task.WhenAll(tasks);
    }
}
