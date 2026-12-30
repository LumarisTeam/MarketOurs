using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketOurs.DataAPI.Exceptions;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services.Accounts;

public static class AuthFlowScenes
{
    public const string Register = "register";
    public const string Login = "login";
    public const string AdminInvitation = "admin-invitation";
    public const string PasswordReset = "reset";
    public const string Unbind = "unbind";
    public const string ChangeContact = "change-contact";
    public const string BindResult = "bind-result";

    /// <summary>已通过身份验证、等待确认入校的凭证。</summary>
    public const string Ticket = "ticket";
    public const string OAuthResult = "oauth-result";
}

/// <summary>
/// 短期流程凭证。Scope 是学校 Id 或 platform，与场景、收件人、流程 Id 共同约束验证码；
/// 验证通过前只能用于提交验证码，通过后以新的 Ticket 换取入校，二者都不能访问业务。
/// </summary>
public sealed record AuthFlow
{
    public required string Scope { get; init; }
    public required string Scene { get; init; }
    public string? Recipient { get; init; }
    public string? CodeHash { get; init; }
    public bool UsesLuckyVerify { get; init; }
    public string? Name { get; init; }
    public string? PasswordHash { get; init; }
    public string? Avatar { get; init; }
    public string? InviteDigest { get; init; }

    /// <summary>已验证的身份，仅存在于 Ticket 中。</summary>
    public Data.Schools.IdentityProof? Proof { get; init; }

    /// <summary>第三方返回但未经证实的邮箱，只用于提示冲突，从不用于匹配或合并。</summary>
    public string? UnverifiedEmail { get; init; }

    /// <summary>第三方登录发起方校验值的 SHA-256（base64url）。兑换时须提交原值。</summary>
    public string? CodeChallenge { get; init; }

    /// <summary>签发时的账号代次。改密、认领或停用后，此前以旧凭据取得的凭证作废。</summary>
    public int? AccountVersion { get; init; }

    /// <summary>发起绑定的会话。</summary>
    public string? SessionId { get; init; }
}

public interface IAuthFlowStore
{
    Task<string> CreateAsync(AuthFlow flow, TimeSpan lifetime);
    Task<AuthFlow?> GetAsync(string scope, string flowId);

    /// <summary>核对验证码并原子销毁流程；错误次数达到上限同样销毁。范围、场景、收件人任一不符都视为无效。</summary>
    Task<AuthFlow?> ConsumeCodeAsync(string scope, string scene, string flowId, string? recipient, string code, Func<AuthFlow, Task<bool>> verifyExternally);

    /// <summary>一次性取出，不含验证码的流程（第三方回调结果）使用。</summary>
    Task<AuthFlow?> TakeAsync(string scope, string scene, string flowId);

    /// <summary>入校成功后缩短凭证寿命：仅保留短暂窗口供同一请求重放。</summary>
    Task ShortenAsync(string scope, string flowId, TimeSpan lifetime);

    Task CheckPasswordAttemptAsync(string accountId);
    Task ThrottleAsync(string scope, string scene, string recipient);
}

public sealed class AuthFlowStore(IEnumerable<IConnectionMultiplexer> redisConnections) : IAuthFlowStore
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan SendInterval = TimeSpan.FromSeconds(60);

    // 1 = 通过并已销毁，0 = 不匹配，-1 = 不存在。
    private const string ConsumeScript = """
        if redis.call('EXISTS', KEYS[1]) == 0 then return -1 end
        if redis.call('HGET', KEYS[1], 'code') == ARGV[1] then
            redis.call('DEL', KEYS[1])
            return 1
        end
        if redis.call('HINCRBY', KEYS[1], 'attempts', 1) >= tonumber(ARGV[2]) then redis.call('DEL', KEYS[1]) end
        return 0
        """;

    public async Task<string> CreateAsync(AuthFlow flow, TimeSpan lifetime)
    {
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var key = SchoolCacheKeys.Flow(flow.Scope, id);
        await GuardAsync(async db =>
        {
            var batch = db.CreateTransaction();
            _ = batch.HashSetAsync(key, [new HashEntry("data", JsonSerializer.Serialize(flow)), new HashEntry("code", flow.CodeHash ?? ""), new HashEntry("attempts", 0)]);
            _ = batch.KeyExpireAsync(key, lifetime);
            if (!await batch.ExecuteAsync()) throw Unavailable();
            return true;
        });
        return id;
    }

    public Task<AuthFlow?> GetAsync(string scope, string flowId) => GuardAsync(async db =>
    {
        var raw = await db.HashGetAsync(SchoolCacheKeys.Flow(scope, flowId), "data");
        return raw.HasValue ? JsonSerializer.Deserialize<AuthFlow>(raw.ToString()) : null;
    });

    public async Task<AuthFlow?> ConsumeCodeAsync(string scope, string scene, string flowId, string? recipient, string code,
        Func<AuthFlow, Task<bool>> verifyExternally)
    {
        var flow = await GetAsync(scope, flowId);
        if (flow == null || flow.Scope != scope || flow.Scene != scene || flow.Recipient == null ||
            (recipient != null && Data.Schools.SchoolDigests.NormalizeContact(recipient) != flow.Recipient))
            return null;
        var key = SchoolCacheKeys.Flow(scope, flowId);
        if (flow.UsesLuckyVerify)
            // 外部验证服务自身保证一次性；本地流程再原子销毁一次，两者都成功才算通过。
            return await verifyExternally(flow) && await GuardAsync(db => db.KeyDeleteAsync(key)) ? flow : null;
        return flow.CodeHash != null && await GuardAsync(async db =>
            (int)await db.ScriptEvaluateAsync(ConsumeScript, [key], [HashCode(scope, scene, flow.Recipient, code), MaxAttempts])) == 1
            ? flow
            : null;
    }

    public async Task<AuthFlow?> TakeAsync(string scope, string scene, string flowId)
    {
        var flow = await GetAsync(scope, flowId);
        return flow?.Scene == scene && await GuardAsync(db => db.KeyDeleteAsync(SchoolCacheKeys.Flow(scope, flowId))) ? flow : null;
    }

    public Task ShortenAsync(string scope, string flowId, TimeSpan lifetime) =>
        GuardAsync(db => db.KeyExpireAsync(SchoolCacheKeys.Flow(scope, flowId), lifetime, ExpireWhen.LessThanCurrentExpiry));

    // 在密码验证之前原子计数，防止并发请求绕过限制。
    public async Task CheckPasswordAttemptAsync(string accountId)
    {
        const string script = """
            local count = redis.call('INCR', KEYS[1])
            if count == 1 then redis.call('EXPIRE', KEYS[1], 300) end
            return count
            """;
        var key = SchoolCacheKeys.FlowThrottle("change-password", accountId);
        if ((long)await GuardAsync(db => db.ScriptEvaluateAsync(script, [key])) > 5)
            throw new BusinessException(ErrorCode.TooManyRequests, "修改密码尝试过于频繁，请稍后重试", 429, null);
    }

    public async Task ThrottleAsync(string scope, string scene, string recipient)
    {
        var key = SchoolCacheKeys.FlowThrottle($"{scope}:{scene}", Data.Schools.SchoolDigests.Recipient(recipient));
        if (!await GuardAsync(db => db.StringSetAsync(key, "1", SendInterval, When.NotExists)))
            throw new BusinessException(ErrorCode.TooManyRequests, "验证码发送过于频繁，请稍后重试", 429, null);
    }

    public static string HashCode(string scope, string scene, string recipient, string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{scope}\n{scene}\n{recipient}\n{code.Trim()}")));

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

    private static BusinessException Unavailable() => new(ErrorCode.CacheUnavailable, "验证服务暂时不可用，请稍后重试", 503, null);
}
