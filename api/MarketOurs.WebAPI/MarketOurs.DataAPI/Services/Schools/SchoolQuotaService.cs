using System.Collections.Concurrent;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services.Schools;

/// <summary>校级配额的部署默认值；平台可按校调整请求数与每日上传数。</summary>
public sealed class SchoolQuotaConfig
{
    public int RequestsPerMinute { get; init; } = 6000;
    public int UploadsPerDay { get; init; } = 5000;
    public int UploadsPerMemberPerHour { get; init; } = 60;

    public static SchoolQuotaConfig FromEnvironment() => new()
    {
        RequestsPerMinute = Read("SCHOOL_REQUESTS_PER_MINUTE", 6000),
        UploadsPerDay = Read("SCHOOL_UPLOADS_PER_DAY", 5000),
        UploadsPerMemberPerHour = Read("MEMBER_UPLOADS_PER_HOUR", 60)
    };

    private static int Read(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process), out var value) && value > 0 ? value : fallback;
}

/// <summary>
/// 每校独立计数，一校用尽配额不影响其他学校；与按账号、来源的平台限流叠加。
/// Redis 不可用时退到本实例计数，上限仍然有效。
/// </summary>
public sealed class SchoolQuotaService(SchoolQuotaConfig config, ISchoolDirectory directory, ISchoolContextAccessor school,
    IEnumerable<IConnectionMultiplexer> redisConnections, SchoolQuotaFallback fallback, ILogger<SchoolQuotaService> logger)
{
    private const string Script = """
        local current = redis.call('INCRBY', KEYS[1], ARGV[1])
        if current == tonumber(ARGV[1]) then redis.call('EXPIRE', KEYS[1], ARGV[2]) end
        return current
        """;

    /// <summary>计入一次请求。返回 false 表示本校本分钟的配额已用尽。</summary>
    public async Task<bool> TryRequestAsync(SchoolDirectoryEntry entry)
    {
        var now = DateTime.UtcNow;
        return await AddAsync(SchoolKeys.For(entry.Id).Quota("requests", now.ToString("yyyyMMddHHmm")), 1, TimeSpan.FromMinutes(2)) <=
               (entry.RequestLimitPerMinute ?? config.RequestsPerMinute);
    }

    public async Task RequireUploadAsync(string memberId, int count, CancellationToken ct)
    {
        var id = school.Current?.SchoolId ?? throw new SchoolContextMissingException("没有学校上下文");
        var entry = await directory.FindByIdAsync(id, ct) ?? throw new SchoolContextMissingException("学校不存在");
        var (now, keys) = (DateTime.UtcNow, SchoolKeys.For(id));
        if (await AddAsync(keys.Quota("member-uploads:" + memberId, now.ToString("yyyyMMddHH")), count, TimeSpan.FromHours(2)) > config.UploadsPerMemberPerHour)
            throw Exceeded("上传过于频繁，请稍后再试");
        if (await AddAsync(keys.Quota("uploads", now.ToString("yyyyMMdd")), count, TimeSpan.FromHours(25)) > (entry.UploadLimitPerDay ?? config.UploadsPerDay))
            throw Exceeded("本校今日上传配额已用尽");
    }

    private static BusinessException Exceeded(string message) => new(ErrorCode.TooManyRequests, message, 429, null);

    private async Task<long> AddAsync(string key, int count, TimeSpan lifetime)
    {
        if (redisConnections.FirstOrDefault() is { } redis)
            try
            {
                return (long)await redis.GetDatabase().ScriptEvaluateAsync(Script, [key], [count, (int)lifetime.TotalSeconds]);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                logger.LogWarning("School quota falls back to local counting ({ErrorType})", ex.GetType().Name);
            }

        return fallback.Add(key, count, lifetime);
    }
}

/// <summary>Redis 不可用时的本实例计数。</summary>
public sealed class SchoolQuotaFallback
{
    private readonly ConcurrentDictionary<string, (long Count, DateTime Until)> _counts = new();

    public long Add(string key, int count, TimeSpan lifetime)
    {
        var now = DateTime.UtcNow;
        if (_counts.Count > 10_000)
            foreach (var item in _counts.Where(c => c.Value.Until < now)) _counts.TryRemove(item.Key, out _);
        return _counts.AddOrUpdate(key, _ => (count, now + lifetime), (_, old) => (old.Count + count, old.Until)).Count;
    }
}
