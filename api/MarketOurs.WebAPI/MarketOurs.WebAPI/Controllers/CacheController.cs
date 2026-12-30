using MarketOurs.DataAPI.Exceptions;
using MarketOurs.WebAPI.Schools;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace MarketOurs.WebAPI.Controllers;

[ApiController]
[PlatformRoute]
[Route("v2/platform/cache")]
[Authorize(Policy = SchoolPolicies.PlatformAdmin)]
public class CacheController(
    IEnumerable<IConnectionMultiplexer> connections,
    ILogger<CacheController> logger) : ControllerBase
{
    // 仅删除可重建的读取缓存。点赞、浏览量可能尚未落库，锁、配额、上传凭证和验证码也不能删除。
    private static bool IsReadCache(string key)
    {
        const string prefix = "mo:v2:s:";
        if (!key.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var separator = key.IndexOf(':', prefix.Length);
        if (separator <= prefix.Length) return false;
        var suffix = key[(separator + 1)..];
        return suffix.StartsWith("post_dist_", StringComparison.Ordinal) ||
               suffix.StartsWith("hot_posts_dist_", StringComparison.Ordinal) ||
               suffix.StartsWith("comment_dist_", StringComparison.Ordinal) ||
               suffix.StartsWith("post_comments_", StringComparison.Ordinal) ||
               suffix.StartsWith("user:", StringComparison.Ordinal) ||
               suffix is "post_tags_active" or "post_tags_all" or "ai_sensitive_word_filter";
    }

    [HttpGet("clean")]
    public Task<ActionResult<ApiResponse<string>>> CleanData(CancellationToken ct) => CleanAsync(false, ct);

    /// <summary>显式撤销所有设备的会话，包括操作员自己的平台会话。</summary>
    [HttpPost("clean-sessions")]
    public Task<ActionResult<ApiResponse<string>>> CleanSessions([FromQuery] bool confirmed, CancellationToken ct) =>
        confirmed ? CleanAsync(true, ct) : Task.FromResult<ActionResult<ApiResponse<string>>>(
            BadRequest(ApiResponse<string>.Fail(400, ErrorCode.ParameterValidationFailed, "请确认撤销所有会话")));

    private async Task<ActionResult<ApiResponse<string>>> CleanAsync(bool sessions, CancellationToken ct)
    {
        var redis = connections.FirstOrDefault();
        if (redis == null)
            return StatusCode(503, ApiResponse<string>.Fail(503, ErrorCode.CacheUnavailable, "缓存服务未配置"));
        try
        {
            var db = redis.GetDatabase();
            var pattern = sessions ? "mo:v2:session:*" : "mo:v2:s:*";
            long deleted = 0;
            var batch = new List<Task<bool>>(128);
            foreach (var server in redis.GetEndPoints().Select(endpoint => redis.GetServer(endpoint)))
            {
                if (server.IsReplica) continue;
                await foreach (var key in server.KeysAsync(db.Database, pattern, pageSize: 256).WithCancellation(ct))
                {
                    if (!sessions && !IsReadCache(key.ToString())) continue;
                    batch.Add(db.KeyDeleteAsync(key));
                    if (batch.Count < 128) continue;
                    deleted += (await Task.WhenAll(batch)).Count(ok => ok);
                    batch.Clear();
                }
            }
            deleted += (await Task.WhenAll(batch)).Count(ok => ok);
            logger.LogInformation("平台清理 {Pattern}，删除 {Count} 项", pattern, deleted);
            return Ok(ApiResponse<string>.Success($"共清理 {deleted} 项", "清理成功"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "平台缓存清理失败");
            return StatusCode(500, ApiResponse<string>.Fail(500, ErrorCode.CacheOperationFailed, "缓存清理失败",
                requestId: HttpContext.TraceIdentifier));
        }
    }
}
