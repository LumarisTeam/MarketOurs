using System.Diagnostics;
using System.Text.Json;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services;

/// <summary>
/// 管理临时上传文件的生命周期。
/// <list type="bullet">
/// <item>上传密钥（带 TTL）只记录“这个密钥上传过哪些 URL”，供创建/更新时合并。</item>
/// <item>过期索引 <see cref="SchoolKeys.UploadPending"/>（无 TTL）按 URL 记录未发布文件的清理时间，
/// 因此密钥自身过期后文件仍能被找到并清理。</item>
/// </list>
/// 发布方先 <see cref="ClaimAsync"/>、写库、再 <see cref="CompleteAsync"/>；清理方用
/// <see cref="TakeExpiredAsync"/> 取走到期项。两者都是单个 Lua 脚本，同一 URL 只会有一方成功。
/// 按 URL 认领，因此不提交 UploadKey 的旧客户端同样受保护。
/// 这里只证明“文件由本服务的上传接口产生且未发布”，不是附件归属表（T13）。
/// </summary>
public class UploadKeyService(
    IDistributedCache distributedCache,
    IEnumerable<IConnectionMultiplexer> redisEnumerable,
    ILogger<UploadKeyService> logger,
    ISchoolContextAccessor? school = null)
{
    private SchoolKeys Keys => SchoolKeys.For(school);
    private readonly IConnectionMultiplexer? _redis = redisEnumerable.FirstOrDefault();
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(30);

    /// <summary>认领后等待数据库提交的宽限期；进程在此期间崩溃时由清理任务核对引用后处理。</summary>
    private static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(30);

    /// <summary>清理方占用时长；清理中断或存储删除失败时到期重试。</summary>
    private static readonly TimeSpan CleanupLease = TimeSpan.FromMinutes(10);

    /// <summary>已清理标记的保留时长，也是存储删除失败的最长重试时间。</summary>
    private static readonly TimeSpan CleanedRetention = TimeSpan.FromHours(24);

    // KEYS: pending, cleaned; ARGV: leaseUntil, url...
    // 任一 URL 正在或已经被清理则整体拒绝且不做任何修改。
    private const string ClaimScript = """
        for i = 2, #ARGV do
            if redis.call('ZSCORE', KEYS[2], ARGV[i]) then return 0 end
        end
        for i = 2, #ARGV do
            redis.call('ZADD', KEYS[1], 'XX', ARGV[1], ARGV[i])
        end
        return 1
        """;

    // KEYS: pending, cleaned; ARGV: now, leaseUntil, abandonBefore, limit
    private const string TakeExpiredScript = """
        local taken = {}
        for _, url in ipairs(redis.call('ZRANGEBYSCORE', KEYS[1], '-inf', ARGV[1], 'LIMIT', 0, ARGV[4])) do
            local since = redis.call('ZSCORE', KEYS[2], url)
            if since and tonumber(since) < tonumber(ARGV[3]) then
                redis.call('ZREM', KEYS[1], url)
            else
                redis.call('ZADD', KEYS[2], 'NX', ARGV[1], url)
                redis.call('ZADD', KEYS[1], ARGV[2], url)
                taken[#taken + 1] = url
            end
        end
        redis.call('ZREMRANGEBYSCORE', KEYS[2], '-inf', '(' .. ARGV[3])
        return taken
        """;

    private sealed record UploadKeyEntry(List<string> Urls, DateTime CreatedAt);

    /// <summary>
    /// 生成一个新的上传密钥
    /// </summary>
    /// <param name="ttl">密钥有效期，默认 30 分钟</param>
    /// <returns>包含 key 和 expiresIn（秒）的元组</returns>
    public async Task<(string Key, int ExpiresIn)> GenerateKeyAsync(TimeSpan? ttl = null)
    {
        var sw = Stopwatch.StartNew();

        var effectiveTtl = ttl ?? DefaultTtl;
        var key = Guid.NewGuid().ToString("N");

        var entry = new UploadKeyEntry([], DateTime.UtcNow);
        var json = JsonSerializer.Serialize(entry);

        await distributedCache.SetStringAsync(Keys.UploadKey(key), json, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = effectiveTtl
        });

        logger.LogInformation("[Perf] GenerateUploadKey 总耗时: {TotalMs}ms", sw.ElapsedMilliseconds);
        return (key, (int)effectiveTtl.TotalSeconds);
    }

    /// <summary>
    /// 将文件 URL 关联到指定的上传密钥
    /// </summary>
    public async Task TrackFileAsync(string key, string url)
    {
        await TrackFilesAsync(key, [url]);
    }

    /// <summary>
    /// 将多个文件 URL 关联到指定的上传密钥，并登记到过期索引。
    /// </summary>
    public async Task TrackFilesAsync(string key, IEnumerable<string> urls)
    {
        var sw = Stopwatch.StartNew();

        var urlList = Normalize(urls);
        if (urlList.Count == 0) return;

        // 先登记过期索引：即使后续步骤失败，文件也能被清理。
        if (_redis != null)
        {
            var expiresAt = DateTimeOffset.UtcNow.Add(DefaultTtl).ToUnixTimeMilliseconds();
            await _redis.GetDatabase().SortedSetAddAsync(Keys.UploadPending(),
                urlList.Select(url => new SortedSetEntry(url, expiresAt)).ToArray());
        }

        var cacheKey = Keys.UploadKey(key);
        var json = await distributedCache.GetStringAsync(cacheKey);

        UploadKeyEntry entry;
        if (string.IsNullOrWhiteSpace(json))
        {
            logger.LogWarning("Upload key not found or expired when tracking {Count} files", urlList.Count);
            entry = new UploadKeyEntry([], DateTime.UtcNow);
        }
        else
        {
            entry = JsonSerializer.Deserialize<UploadKeyEntry>(json) ?? new UploadKeyEntry([], DateTime.UtcNow);
        }

        entry.Urls.AddRange(urlList);

        await distributedCache.SetStringAsync(cacheKey, JsonSerializer.Serialize(entry), new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = DefaultTtl
        });

        logger.LogInformation("[Perf] TrackFilesAsync 总={TotalMs}ms count={Count}",
            sw.ElapsedMilliseconds, urlList.Count);
    }

    /// <summary>
    /// 读取上传密钥关联的文件列表。密钥不存在、已过期或缓存不可用时返回空列表。
    /// </summary>
    public async Task<List<string>> GetTrackedFilesAsync(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return [];

        try
        {
            var json = await distributedCache.GetStringAsync(Keys.UploadKey(key));
            if (!string.IsNullOrWhiteSpace(json))
                return JsonSerializer.Deserialize<UploadKeyEntry>(json)?.Urls ?? [];

            logger.LogWarning("Upload key not found or already expired");
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            logger.LogWarning(ex, "Failed to read upload key");
        }

        return [];
    }

    /// <summary>
    /// 在写库之前认领即将发布的图片，使清理任务在宽限期内不会触碰它们。
    /// </summary>
    /// <exception cref="BusinessException">图片已过期并被清理，继续发布只会得到失效图片。</exception>
    public async Task ClaimAsync(IEnumerable<string> urls)
    {
        var urlList = Normalize(urls);
        if (_redis == null || urlList.Count == 0) return;

        RedisResult? result;
        try
        {
            var leaseUntil = DateTimeOffset.UtcNow.Add(ClaimLease).ToUnixTimeMilliseconds();
            result = await _redis.GetDatabase().ScriptEvaluateAsync(ClaimScript,
                [Keys.UploadPending(), Keys.UploadCleaned()],
                [leaseUntil, .. urlList.Select(url => (RedisValue)url)]);
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            // 清理同样依赖 Redis，且删除前会核对数据库引用，因此 Redis 故障不阻断发布。
            logger.LogWarning(ex, "Failed to claim {Count} uploaded files", urlList.Count);
            return;
        }

        if (result is { IsNull: false } && (int)result == 0)
            throw new BusinessException(ErrorCode.ResourceExpired, "图片已过期，请重新上传");
    }

    /// <summary>
    /// 写库成功后确认发布：移出过期索引并删除上传密钥。失败只记录日志，由清理任务核对引用兜底。
    /// </summary>
    public async Task CompleteAsync(string? key, IEnumerable<string> urls)
    {
        try
        {
            await RemoveFromPendingAsync(Normalize(urls));
            if (!string.IsNullOrWhiteSpace(key)) await distributedCache.RemoveAsync(Keys.UploadKey(key));
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            logger.LogWarning(ex, "Failed to confirm published uploads");
        }
    }

    /// <summary>
    /// 原子取走一批已到期且未被认领的文件。取走后任何认领都会被拒绝，直到
    /// <see cref="KeepAsync"/> 或 <see cref="RetryLaterAsync"/>。
    /// </summary>
    public async Task<List<string>> TakeExpiredAsync(int limit = 100)
    {
        if (_redis == null) return [];

        var now = DateTimeOffset.UtcNow;
        var result = await _redis.GetDatabase().ScriptEvaluateAsync(TakeExpiredScript,
            [Keys.UploadPending(), Keys.UploadCleaned()],
            [
                now.ToUnixTimeMilliseconds(), now.Add(CleanupLease).ToUnixTimeMilliseconds(),
                now.Subtract(CleanedRetention).ToUnixTimeMilliseconds(), limit
            ]);
        return ((string[]?)result)?.ToList() ?? [];
    }

    /// <summary>文件已物理删除：移出索引，保留“已清理”标记以拒绝迟到的发布。</summary>
    public Task MarkDeletedAsync(string url) => RemoveFromPendingAsync([url]);

    /// <summary>文件仍被数据库引用：永久移出清理范围。</summary>
    public async Task KeepAsync(string url)
    {
        if (_redis == null) return;
        await _redis.GetDatabase().SortedSetRemoveAsync(Keys.UploadCleaned(), url);
        await RemoveFromPendingAsync([url]);
    }

    /// <summary>尚未触碰文件就失败（例如无法核对引用）：解除占用，稍后重试。</summary>
    public async Task RetryLaterAsync(string url)
    {
        if (_redis == null) return;
        await _redis.GetDatabase().SortedSetRemoveAsync(Keys.UploadCleaned(), url);
    }

    private async Task RemoveFromPendingAsync(List<string> urls)
    {
        if (_redis == null || urls.Count == 0) return;
        await _redis.GetDatabase().SortedSetRemoveAsync(Keys.UploadPending(),
            urls.Select(url => (RedisValue)url).ToArray());
    }

    private static List<string> Normalize(IEnumerable<string> urls) =>
        urls.Where(url => !string.IsNullOrWhiteSpace(url)).Distinct(StringComparer.Ordinal).ToList();

    private static bool IsCacheFailure(Exception ex) => ex is RedisException or TimeoutException;
}
