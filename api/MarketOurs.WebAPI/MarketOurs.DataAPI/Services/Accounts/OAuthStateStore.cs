using System.Security.Cryptography;
using System.Text.Json;
using MarketOurs.DataAPI.Exceptions;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services.Accounts;

/// <summary>
/// 第三方授权的服务端一次性状态。学校、用途、绑定目标、发起会话、设备与回跳地址都从这里恢复，
/// 回调请求中的同名参数一律忽略，因此不能通过修改回调换校或改绑。
/// </summary>
public sealed record OAuthState(string SchoolId, string Purpose, string Provider, string ReturnUrl, string Device,
    string? AccountId = null, string? SessionId = null, string? CodeChallenge = null)
{
    public const string Login = "login";
    public const string Bind = "bind";

    /// <summary>绑定入口凭证：已登录请求换取，供浏览器跳转使用一次。</summary>
    public const string BindIntent = "bind-intent";
}

public interface IOAuthStateStore
{
    Task<string> CreateAsync(OAuthState state);
    Task<OAuthState?> ConsumeAsync(string? stateId);
}

public sealed class OAuthStateStore(IEnumerable<IConnectionMultiplexer> redisConnections) : IOAuthStateStore
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    public async Task<string> CreateAsync(OAuthState state)
    {
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        await GuardAsync(db => db.StringSetAsync(SchoolCacheKeys.OAuthState(id), JsonSerializer.Serialize(state), Lifetime));
        return id;
    }

    public async Task<OAuthState?> ConsumeAsync(string? stateId)
    {
        if (string.IsNullOrEmpty(stateId)) return null;
        var raw = await GuardAsync(db => db.StringGetDeleteAsync(SchoolCacheKeys.OAuthState(stateId)));
        return raw.HasValue ? JsonSerializer.Deserialize<OAuthState>(raw.ToString()) : null;
    }

    private async Task<T> GuardAsync<T>(Func<IDatabase, Task<T>> action)
    {
        try
        {
            return await action(redisConnections.FirstOrDefault()?.GetDatabase() ?? throw Unavailable());
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            throw Unavailable();
        }
    }

    private static BusinessException Unavailable() => new(ErrorCode.CacheUnavailable, "登录服务暂时不可用，请稍后重试", 503, null);
}
