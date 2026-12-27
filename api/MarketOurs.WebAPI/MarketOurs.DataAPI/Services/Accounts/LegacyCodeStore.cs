using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketOurs.DataAPI.Exceptions;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services.Accounts;

/// <summary>验证码证明的对象。联系方式为规范化值；代次变化（改密、停用）后作废。</summary>
internal sealed record LegacyCode(string AccountId, string Contact, int AccountVersion = 0);

/// <summary>
/// 旧入口的 6 位验证码。每个场景与对象只有最近一次签发的验证码有效，错误五次作废，核对与销毁由脚本原子完成。
/// 旧客户端可能只提交验证码而不说明对象：此时按验证码索引查找，并把所有来源的猜错计入同一计数，
/// 自签发起累计五次后该验证码不能再匿名使用，因此换来源、换会话都得不到更多次数。
/// </summary>
internal sealed class LegacyCodeStore(IConnectionMultiplexer redis)
{
    public const string Reset = "reset";
    public const string Login = "login";
    public const string Register = "register";
    public static string Verify(string channel) => "verify-" + channel;

    private const int MaxAttempts = 5;

    private const string IssueScript = """
        local old = redis.call('HGET', KEYS[1], 'index')
        if old then redis.call('DEL', old) end
        redis.call('DEL', KEYS[1])
        redis.call('HSET', KEYS[1], 'data', ARGV[1], 'code', ARGV[2], 'index', KEYS[2], 'attempts', 0)
        redis.call('PEXPIRE', KEYS[1], ARGV[3])
        redis.call('SET', KEYS[2], (redis.call('GET', KEYS[3]) or '0') .. '|' .. ARGV[4], 'PX', ARGV[3])
        return 1
        """;

    private const string ConsumeScript = """
        if redis.call('EXISTS', KEYS[1]) == 0 then return 0 end
        if redis.call('HGET', KEYS[1], 'code') == ARGV[1] then
            if ARGV[3] == '1' then redis.call('DEL', KEYS[1], redis.call('HGET', KEYS[1], 'index')) end
            return 1
        end
        if redis.call('HINCRBY', KEYS[1], 'attempts', 1) >= tonumber(ARGV[2]) then redis.call('DEL', KEYS[1], redis.call('HGET', KEYS[1], 'index')) end
        return 0
        """;

    private const string LocateScript = """
        local entry = redis.call('GET', KEYS[1])
        local misses = tonumber(redis.call('GET', KEYS[2]) or '0')
        if entry then
            local at, subject = string.match(entry, '^(%d+)|(.*)$')
            local since = misses - tonumber(at)
            if since >= 0 and since < tonumber(ARGV[1]) then return subject end
        end
        redis.call('INCR', KEYS[2])
        return false
        """;

    private const string LimitScript = """
        local count = redis.call('INCR', KEYS[1])
        if count == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]) end
        return count
        """;

    private static string Key(string scene, string subject) => $"mo:v2:legacy-code:{scene}:{Digest(subject)}";
    private static string Index(string scene, string code) => $"mo:v2:legacy-code-index:{scene}:{Digest(code.Trim())}";
    private static string Misses(string scene) => $"mo:v2:legacy-code-misses:{scene}";
    private static string Digest(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string CodeHash(string scene, string subject, LegacyCode data, string code) =>
        Digest($"{scene}\n{subject}\n{data.AccountId}\n{data.Contact}\n{data.AccountVersion}\n{code.Trim()}");

    public static string NewCode() => RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

    /// <summary>签发并作废同一对象此前的验证码。</summary>
    public Task IssueAsync(string scene, string subject, LegacyCode data, string code, TimeSpan lifetime) => GuardAsync(db => db.ScriptEvaluateAsync(IssueScript,
        [Key(scene, subject), Index(scene, code), Misses(scene)],
        [JsonSerializer.Serialize(data), CodeHash(scene, subject, data, code), (long)lifetime.TotalMilliseconds, subject]));

    /// <summary>核对成功时返回证明并销毁；keep 用于须允许同一请求重放的注册流程。</summary>
    public Task<LegacyCode?> ConsumeAsync(string scene, string subject, string code, bool keep = false) => GuardAsync(async db =>
    {
        var key = Key(scene, subject);
        var raw = await db.HashGetAsync(key, "data");
        if (!raw.HasValue) return null;
        var data = JsonSerializer.Deserialize<LegacyCode>(raw.ToString())!;
        return (int)await db.ScriptEvaluateAsync(ConsumeScript, [key], [CodeHash(scene, subject, data, code), MaxAttempts, keep ? 0 : 1]) == 1 ? data : null;
    });

    /// <summary>只有验证码、没有对象的旧链接。</summary>
    public async Task<LegacyCode?> ConsumeAnonymousAsync(string scene, string code)
    {
        var subject = await GuardAsync(db => db.ScriptEvaluateAsync(LocateScript, [Index(scene, code), Misses(scene)], [MaxAttempts]));
        return subject.IsNull ? null : await ConsumeAsync(scene, subject.ToString(), code);
    }

    /// <summary>超过任一窗口的发送次数时返回 429。</summary>
    public async Task ThrottleAsync(string scene, string subject, params (int Limit, TimeSpan Window)[] limits)
    {
        foreach (var (limit, window) in limits)
            if ((long)await GuardAsync(db => db.ScriptEvaluateAsync(LimitScript,
                    [SchoolCacheKeys.FlowThrottle($"legacy:{scene}:{(long)window.TotalSeconds}", Digest(subject))], [(long)window.TotalMilliseconds])) > limit)
                throw new BusinessException(ErrorCode.TooManyRequests, "验证码发送过于频繁，请稍后重试", 429, null);
    }

    private async Task<T> GuardAsync<T>(Func<IDatabase, Task<T>> action)
    {
        try
        {
            return await action(redis.GetDatabase());
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            throw new BusinessException(ErrorCode.CacheUnavailable, "验证服务暂时不可用，请稍后重试", 503, null);
        }
    }
}
