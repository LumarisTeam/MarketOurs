using MarketOurs.Data;
using Microsoft.EntityFrameworkCore;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using StackExchange.Redis;
using Microsoft.Extensions.Logging;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services.Background;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;

namespace MarketOurs.DataAPI.Services;

/// <summary>
/// 点赞管理接口，处理帖子和评论的点赞/点踩逻辑，支持 Redis 缓存与异步持久化
/// </summary>
public interface ILikeManager
{
    Task<Dictionary<string, int>> GetPostCountsBatchAsync(
        IReadOnlyCollection<string> postIds,
        Func<string, string> keyFactory,
        IReadOnlyDictionary<string, int> fallbackCounts);

    Task<Dictionary<string, (bool IsLiked, bool IsDisliked)>> GetPostReactionStateBatchAsync(
        IReadOnlyCollection<string> postIds,
        string userId);

    Task<Dictionary<string, int>> GetCommentCountsBatchAsync(
        IReadOnlyCollection<string> commentIds,
        Func<string, string> keyFactory,
        IReadOnlyDictionary<string, int> fallbackCounts);

    // --- 帖子相关 ---

    /// <summary>
    /// 获取帖子点赞数 (优先从 Redis 获取，否则使用 fallback)
    /// </summary>
    Task<int> GetPostLikesAsync(string postId, int fallbackCount);

    /// <summary>
    /// 获取帖子点踩数
    /// </summary>
    Task<int> GetPostDislikesAsync(string postId, int fallbackCount);

    /// <summary>
    /// 判断用户是否已点赞帖子
    /// </summary>
    Task<bool> IsPostLikedAsync(string postId, string userId);

    /// <summary>
    /// 判断用户是否已点踩帖子
    /// </summary>
    Task<bool> IsPostDislikedAsync(string postId, string userId);

    /// <summary>
    /// 切换帖子点赞状态 (如果已点赞则取消，如果已点踩则先取消点踩再点赞)
    /// </summary>
    Task<LikeToggleResult> SetPostLikeAsync(string postId, string userId);

    /// <summary>
    /// 切换帖子点踩状态
    /// </summary>
    Task<LikeToggleResult> SetPostDislikeAsync(string postId, string userId);

    // --- 评论相关 ---

    /// <summary>
    /// 获取评论点赞数
    /// </summary>
    Task<int> GetCommentLikesAsync(string commentId, int fallbackCount);

    /// <summary>
    /// 获取评论点踩数
    /// </summary>
    Task<int> GetCommentDislikesAsync(string commentId, int fallbackCount);

    /// <summary>
    /// 判断用户是否已点赞评论
    /// </summary>
    Task<bool> IsCommentLikedAsync(string commentId, string userId);

    /// <summary>
    /// 判断用户是否已点踩评论
    /// </summary>
    Task<bool> IsCommentDislikedAsync(string commentId, string userId);

    /// <summary>
    /// 切换评论点赞状态
    /// </summary>
    Task<LikeToggleResult> SetCommentLikeAsync(string commentId, string userId);

    /// <summary>
    /// 切换评论点踩状态
    /// </summary>
    Task<LikeToggleResult> SetCommentDislikeAsync(string commentId, string userId);
}

public class LikeManager(
    IEnumerable<IConnectionMultiplexer> redisEnumerable,
    LikeMessageQueue queue,
    IPostRepo postRepo,
    ICommentRepo commentRepo,
    ILockService lockService,
    ILogger<LikeManager> logger,
    ISchoolContextAccessor? school = null,
    ISchoolOutbox? outbox = null,
    IDbContextFactory<MarketContext>? factory = null) : ILikeManager
{
    private SchoolKeys Keys => SchoolKeys.For(school);

    // 供异步消息标记归属；没有学校上下文时为空，消费者会隔离该消息。
    private string SchoolId => school?.Current?.SchoolId ?? "";
    private readonly IConnectionMultiplexer? _redis = redisEnumerable.FirstOrDefault();
    private static readonly TimeSpan CacheTtl = TimeSpan.FromDays(7);

    public async Task<Dictionary<string, int>> GetPostCountsBatchAsync(
        IReadOnlyCollection<string> postIds,
        Func<string, string> keyFactory,
        IReadOnlyDictionary<string, int> fallbackCounts) =>
        await GetCountsBatchAsync(postIds, keyFactory, fallbackCounts);

    public async Task<Dictionary<string, (bool IsLiked, bool IsDisliked)>> GetPostReactionStateBatchAsync(
        IReadOnlyCollection<string> postIds,
        string userId)
    {
        var result = new Dictionary<string, (bool IsLiked, bool IsDisliked)>();
        if (postIds.Count == 0)
        {
            return result;
        }

        if (_redis == null)
        {
            foreach (var postId in postIds)
            {
                result[postId] = (
                    await IsPostLikedAsync(postId, userId),
                    await IsPostDislikedAsync(postId, userId));
            }

            return result;
        }

        try
        {
            var db = _redis.GetDatabase();
            var tasks = postIds.ToDictionary(
                postId => postId,
                postId => new
                {
                    Liked = db.SetContainsAsync(Keys.PostLikes(postId), userId),
                    Disliked = db.SetContainsAsync(Keys.PostDislikes(postId), userId)
                });

            await Task.WhenAll(tasks.Values.SelectMany(x => new Task[] { x.Liked, x.Disliked }));

            foreach (var (postId, state) in tasks)
            {
                result[postId] = (state.Liked.Result, state.Disliked.Result);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read post reaction states from Redis batch");
            foreach (var postId in postIds)
            {
                result[postId] = (
                    await IsPostLikedAsync(postId, userId),
                    await IsPostDislikedAsync(postId, userId));
            }
        }

        return result;
    }

    public async Task<Dictionary<string, int>> GetCommentCountsBatchAsync(
        IReadOnlyCollection<string> commentIds,
        Func<string, string> keyFactory,
        IReadOnlyDictionary<string, int> fallbackCounts) =>
        await GetCountsBatchAsync(commentIds, keyFactory, fallbackCounts);

    /// <summary>
    /// Lua 脚本：原子化点赞/点踩切换
    /// KEYS[1] = primaryKey, KEYS[2] = oppositeKey, KEYS[3/4] = 对应空状态标记
    /// ARGV[1] = userId, ARGV[2] = expirySeconds
    /// 返回: [isMember (1=已添加, 0=已移除), primaryCount, oppositeCount, oppositeRemoved (1=已从对方列表移除)]
    /// </summary>
    // 空 Redis Set 不存在；用独立的、仅在已知为空时存在的标记来区分冷缓存。
    private static string EmptyKey(string key) => key + ":known-empty";

    private const string ToggleScript = """
        -- like-toggle
        local function update_after_change(key, empty_key, count)
            if count == 0 then
                redis.call('SET', empty_key, '1', 'EX', ARGV[2])
            else
                redis.call('DEL', empty_key)
                redis.call('EXPIRE', key, ARGV[2])
            end
        end
        local is_member = redis.call('SISMEMBER', KEYS[1], ARGV[1])
        if is_member == 1 then
            redis.call('SREM', KEYS[1], ARGV[1])
            local count = redis.call('SCARD', KEYS[1])
            update_after_change(KEYS[1], KEYS[3], count)
            return {0, count, redis.call('SCARD', KEYS[2]), 0}
        else
            local opposite_removed = redis.call('SREM', KEYS[2], ARGV[1])
            redis.call('SADD', KEYS[1], ARGV[1])
            local count = redis.call('SCARD', KEYS[1])
            local opposite_count = redis.call('SCARD', KEYS[2])
            update_after_change(KEYS[1], KEYS[3], count)
            if opposite_removed == 1 then
                update_after_change(KEYS[2], KEYS[4], opposite_count)
            end
            return {1, count, opposite_count, opposite_removed}
        end
        """;

    private const string CacheTouchScript = """
        -- like-touch
        if redis.call('EXISTS', KEYS[1]) == 1 then
            redis.call('EXPIRE', KEYS[1], ARGV[1])
            return 1
        end
        if redis.call('EXISTS', KEYS[2]) == 1 then
            redis.call('EXPIRE', KEYS[2], ARGV[1])
            return 1
        end
        return 0
        """;

    private const string CacheInitializeScript = """
        -- like-initialize
        -- 在 DB 查询期间可能已有另一个调用发布/修改缓存，不得回填过时结果。
        if redis.call('EXISTS', KEYS[1]) == 1 or redis.call('EXISTS', KEYS[2]) == 1 then
            return 0
        end
        if #ARGV == 1 then
            redis.call('SET', KEYS[2], '1', 'EX', ARGV[1])
        else
            -- 分批 unpack，避免大量成员超出 Lua 参数栈，一次脚本内仍为原子操作。
            for i = 2, #ARGV, 500 do
                redis.call('SADD', KEYS[1], unpack(ARGV, i, math.min(i + 499, #ARGV)))
            end
            redis.call('EXPIRE', KEYS[1], ARGV[1])
        end
        return 1
        """;

    private const string CacheCountScript = """
        -- like-count
        if redis.call('EXISTS', KEYS[1]) == 1 then
            return redis.call('SCARD', KEYS[1])
        end
        if redis.call('EXISTS', KEYS[2]) == 1 then return 0 end
        return -1
        """;

    private const string CacheMemberScript = """
        -- like-member
        if redis.call('EXISTS', KEYS[1]) == 1 then
            redis.call('EXPIRE', KEYS[1], ARGV[2])
            return redis.call('SISMEMBER', KEYS[1], ARGV[1])
        end
        if redis.call('EXISTS', KEYS[2]) == 1 then
            redis.call('EXPIRE', KEYS[2], ARGV[2])
            return 0
        end
        return -1
        """;

    private static async Task<int> ReadCachedCountAsync(IDatabase db, string key) =>
        (int)await db.ScriptEvaluateAsync(CacheCountScript, [key, EmptyKey(key)], []);

    private static async Task<int> ReadCachedMemberAsync(IDatabase db, string key, string userId) =>
        (int)await db.ScriptEvaluateAsync(CacheMemberScript, [key, EmptyKey(key)],
            [userId, (int)CacheTtl.TotalSeconds]);

    /// <inheritdoc/>
    public async Task<int> GetPostLikesAsync(string postId, int fallbackCount) =>
        await GetCountAsync(Keys.PostLikes(postId), fallbackCount);

    /// <inheritdoc/>
    public async Task<int> GetPostDislikesAsync(string postId, int fallbackCount) =>
        await GetCountAsync(Keys.PostDislikes(postId), fallbackCount);

    /// <inheritdoc/>
    public async Task<int> GetCommentLikesAsync(string commentId, int fallbackCount) =>
        await GetCountAsync(Keys.CommentLikes(commentId), fallbackCount);

    /// <inheritdoc/>
    public async Task<int> GetCommentDislikesAsync(string commentId, int fallbackCount) =>
        await GetCountAsync(Keys.CommentDislikes(commentId), fallbackCount);

    /// <inheritdoc/>
    public async Task<bool> IsPostLikedAsync(string postId, string userId) =>
        await IsMemberAsync(Keys.PostLikes(postId), userId, () => postRepo.GetLikeUsersAsync(postId));

    /// <inheritdoc/>
    public async Task<bool> IsPostDislikedAsync(string postId, string userId) =>
        await IsMemberAsync(Keys.PostDislikes(postId), userId, () => postRepo.GetDislikeUsersAsync(postId));

    /// <inheritdoc/>
    public async Task<bool> IsCommentLikedAsync(string commentId, string userId) =>
        await IsMemberAsync(Keys.CommentLikes(commentId), userId, () => commentRepo.GetLikeUsersAsync(commentId));

    /// <inheritdoc/>
    public async Task<bool> IsCommentDislikedAsync(string commentId, string userId) =>
        await IsMemberAsync(Keys.CommentDislikes(commentId), userId, () => commentRepo.GetDislikeUsersAsync(commentId));

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetPostLikeAsync(string postId, string userId) =>
        await ToggleActionAsync(TargetType.Post, ActionType.Like, postId, userId,
            () => postRepo.GetLikeUsersAsync(postId),
            () => postRepo.GetDislikeUsersAsync(postId));

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetPostDislikeAsync(string postId, string userId) =>
        await ToggleActionAsync(TargetType.Post, ActionType.Dislike, postId, userId,
            () => postRepo.GetDislikeUsersAsync(postId),
            () => postRepo.GetLikeUsersAsync(postId));

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetCommentLikeAsync(string commentId, string userId) =>
        await ToggleActionAsync(TargetType.Comment, ActionType.Like, commentId, userId,
            () => commentRepo.GetLikeUsersAsync(commentId),
            () => commentRepo.GetDislikeUsersAsync(commentId));

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetCommentDislikeAsync(string commentId, string userId) =>
        await ToggleActionAsync(TargetType.Comment, ActionType.Dislike, commentId, userId,
            () => commentRepo.GetDislikeUsersAsync(commentId),
            () => commentRepo.GetLikeUsersAsync(commentId));

    private async Task<int> GetCountAsync(string key, int fallbackCount)
    {
        if (_redis == null) return fallbackCount;
        try
        {
            var db = _redis.GetDatabase();
            var count = await ReadCachedCountAsync(db, key);
            if (count >= 0) return count;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read count from Redis for key {Key}", key);
        }
        return fallbackCount;
    }

    private async Task<Dictionary<string, int>> GetCountsBatchAsync(
        IReadOnlyCollection<string> ids,
        Func<string, string> keyFactory,
        IReadOnlyDictionary<string, int> fallbackCounts)
    {
        var result = ids.ToDictionary(id => id, id => fallbackCounts.TryGetValue(id, out var fallback) ? fallback : 0);
        if (ids.Count == 0 || _redis == null)
        {
            return result;
        }

        try
        {
            var db = _redis.GetDatabase();
            var tasks = ids.ToDictionary(
                id => id,
                id => ReadCachedCountAsync(db, keyFactory(id)));

            await Task.WhenAll(tasks.Values);

            foreach (var (id, task) in tasks)
            {
                var length = task.Result;
                if (length >= 0)
                {
                    result[id] = length;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read Redis batch counts");
        }

        return result;
    }

    private async Task<bool> IsMemberAsync(string key, string userId, Func<Task<List<UserModel>?>> dbFetcher)
    {
        if (_redis != null)
        {
            try
            {
                var db = _redis.GetDatabase();
                var member = await ReadCachedMemberAsync(db, key, userId);
                if (member >= 0) return member == 1;

                await EnsureCacheAsync(db, key, dbFetcher);
                member = await ReadCachedMemberAsync(db, key, userId);
                if (member >= 0) return member == 1;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to read membership from Redis for key {Key}", key);
            }
        }

        var users = await dbFetcher();
        return users?.Any(u => u.Id == userId) == true;
    }

    private async Task<LikeToggleResult> ToggleActionAsync(
        TargetType target,
        ActionType action,
        string targetId,
        string userId,
        Func<Task<List<UserModel>?>> primaryDbFetcher,
        Func<Task<List<UserModel>?>> oppositeDbFetcher)
    {
        var lockKey = Keys.LikeLock(targetId, userId);
        var lockValue = Guid.NewGuid().ToString();

        if (!await lockService.AcquireAsync(lockKey, lockValue, TimeSpan.FromSeconds(5)))
        {
            logger.LogWarning("Failed to acquire lock for user {UserId} on {Target} {TargetId}", userId, target, targetId);
            throw new ResourceAccessException(ErrorCode.LikeTooFrequent, "操作过于频繁，请稍后再试",
                resourceName: null, resourceId: null, httpStatusCode: 429);
        }

        try
        {
            var isLike = action == ActionType.Like;

            var primaryKey = target == TargetType.Post
                ? (isLike ? Keys.PostLikes(targetId) : Keys.PostDislikes(targetId))
                : (isLike ? Keys.CommentLikes(targetId) : Keys.CommentDislikes(targetId));

            var oppositeKey = target == TargetType.Post
                ? (isLike ? Keys.PostDislikes(targetId) : Keys.PostLikes(targetId))
                : (isLike ? Keys.CommentDislikes(targetId) : Keys.CommentLikes(targetId));

            var cancelAction = isLike ? ActionType.Unlike : ActionType.Undislike;
            var oppositeCancelAction = isLike ? ActionType.Undislike : ActionType.Unlike;

            if (_redis == null)
            {
                if (factory != null) return await ToggleInDatabaseAsync(factory, target, action, targetId, userId);

                // 直接构造、仅注入仓储和队列时也按实际关系生成取消和互斥操作。
                var primary = await primaryDbFetcher() ?? [];
                var opposite = await oppositeDbFetcher() ?? [];
                var added = !primary.Any(u => u.Id == userId);
                var removed = opposite.Any(u => u.Id == userId);
                if (removed) await PersistAsync(new LikeMessage(target, oppositeCancelAction, targetId, userId, SchoolId));
                await PersistAsync(new LikeMessage(target, added ? action : cancelAction, targetId, userId, SchoolId));
                var up = primary.Count + (added ? 1 : -1);
                var down = opposite.Count - (removed ? 1 : 0);
                return new LikeToggleResult(isLike && added, !isLike && added, isLike ? up : down, isLike ? down : up);
            }

            var db = _redis.GetDatabase();

            // Step 1: 确保缓存已从 DB 回填
            await EnsureCacheAsync(db, primaryKey, primaryDbFetcher);
            await EnsureCacheAsync(db, oppositeKey, oppositeDbFetcher);

            // Step 2: 原子化执行切换 (Lua 脚本确保 SetContains + SetAdd/SetRemove 的原子性)
            var expirySeconds = (int)CacheTtl.TotalSeconds;
            var result = await db.ScriptEvaluateAsync(
                ToggleScript,
                new RedisKey[] { primaryKey, oppositeKey, EmptyKey(primaryKey), EmptyKey(oppositeKey) },
                new RedisValue[] { userId, expirySeconds }
            );

            var values = (RedisResult[])result!;
            var isMember = (int)values[0] == 1;
            var primaryCount = (int)values[1];
            var oppositeCount = (int)values[2];
            var oppositeRemoved = (int)values[3] == 1;

            // Step 3: 根据原子操作结果保存正确的变更；保存被拒绝（停校、撤权、数据库故障）时撤回刚才的集合变更。
            try
            {
                if (isMember)
                {
                    // 切换为 ON：添加到 primary，如果之前存在 opposite 则需要先取消
                    if (oppositeRemoved)
                        await PersistAsync(new LikeMessage(target, oppositeCancelAction, targetId, userId, SchoolId));
                    await PersistAsync(new LikeMessage(target, action, targetId, userId, SchoolId));
                }
                else
                {
                    // 切换为 OFF：从 primary 移除
                    await PersistAsync(new LikeMessage(target, cancelAction, targetId, userId, SchoolId));
                }
            }
            catch (Exception ex) when (outbox != null)
            {
                await UndoAsync(db, primaryKey, oppositeKey, userId, isMember, oppositeRemoved);
                throw ex as CustomException ?? (ex is SchoolOperationException refused
                    ? SchoolFailureMapper.ToException(refused)
                    : new BusinessException(ErrorCode.DatabaseOperationFailed, "点赞保存失败，请稍后重试", 503, null, ex));
            }

            var likeCount = isLike ? primaryCount : oppositeCount;
            var dislikeCount = isLike ? oppositeCount : primaryCount;

            return new LikeToggleResult(
                IsLiked: isLike ? isMember : false,
                IsDisliked: isLike ? false : isMember,
                LikeCount: likeCount,
                DislikeCount: dislikeCount
            );
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            // Lua 超时时操作可能已经完成，不重放一次切换。
            throw new BusinessException(ErrorCode.CacheUnavailable, "互动服务暂时不可用", 503, null, ex);
        }
        finally
        {
            await lockService.ReleaseAsync(lockKey, lockValue);
        }
    }

    private static async Task<LikeToggleResult> ToggleInDatabaseAsync(IDbContextFactory<MarketContext> factory,
        TargetType target, ActionType action, string id, string memberId)
    {
        await using var context = await factory.CreateDbContextAsync();
        await using var write = await context.BeginGuardedWriteAsync();
        var post = target == TargetType.Post;
        var posts = context.Posts.Where(p => p.Id == id);
        var comments = context.Commits.Where(c => c.Id == id);
        // SQLite 写事务已串行。PostgreSQL 在读取关系前锁住本校目标行。
        if (context.Database.IsNpgsql())
        {
            if (post) await posts.ExecuteUpdateAsync(s => s.SetProperty(p => p.Likes, p => p.Likes));
            else await comments.ExecuteUpdateAsync(s => s.SetProperty(c => c.Likes, c => c.Likes));
        }
        var (like, dislike) = await ReactionWriter.ApplyAsync(context, post, id, memberId, action, true, default);
        await context.SaveChangesAsync();
        var counts = post
            ? await posts.Select(p => new { p.Likes, p.Dislikes }).SingleAsync()
            : await comments.Select(c => new { c.Likes, c.Dislikes }).SingleAsync();
        await write!.CommitAsync();
        return new LikeToggleResult(like, dislike, counts.Likes, counts.Dislikes);
    }

    /// <summary>有持久事件时与请求身份同事务保存，进程重启不丢失；否则沿用进程内队列。</summary>
    private async Task PersistAsync(LikeMessage message)
    {
        if (outbox != null) await outbox.RecordReactionAsync(message);
        else await queue.EnqueueAsync(message);
    }

    private async Task UndoAsync(IDatabase db, string primaryKey, string oppositeKey, string userId, bool added, bool oppositeRemoved)
    {
        try
        {
            // 仍持有该成员对该目标的锁，其他成员的变更不受影响。
            await ApplyMembershipAsync(db, primaryKey, userId, !added);
            if (oppositeRemoved) await ApplyMembershipAsync(db, oppositeKey, userId, true);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            logger.LogError(ex, "Failed to undo a refused reaction for key {Key}", primaryKey);
        }
    }

    private const string ApplyMembershipScript = """
        -- like-apply：仅在集合已加载时写入最终状态，冷缓存留给数据库回填
        if redis.call('EXISTS', KEYS[1]) == 0 and redis.call('EXISTS', KEYS[2]) == 0 then return 0 end
        if ARGV[2] == '1' then redis.call('SADD', KEYS[1], ARGV[1]) else redis.call('SREM', KEYS[1], ARGV[1]) end
        if redis.call('SCARD', KEYS[1]) == 0 then
            redis.call('SET', KEYS[2], '1', 'EX', ARGV[3])
        else
            redis.call('DEL', KEYS[2])
            redis.call('EXPIRE', KEYS[1], ARGV[3])
        end
        return 1
        """;

    /// <summary>把成员的最终状态写入已加载的集合。事件消费后调用，使 Redis 中断或重建后与数据库重新一致。</summary>
    internal static Task ApplyMembershipAsync(IDatabase db, string key, string userId, bool member) =>
        db.ScriptEvaluateAsync(ApplyMembershipScript, [key, EmptyKey(key)], [userId, member ? "1" : "0", (int)CacheTtl.TotalSeconds]);

    /// <summary>
    /// 确保 Redis 中存在指定 key 的缓存数据，如不存在则从 DB 回填。
    /// 同时刷新已有 key 的过期时间，防止 key 永久存在。
    /// 冷缓存只能由权威的 DB 结果初始化：空列表是可信空集合；null 或异常表示状态未知，
    /// 此时抛出 503 终止调用方，不得在未知集合上继续切换。Redis 自身的异常原样抛出，由调用方降级。
    /// </summary>
    private async Task EnsureCacheAsync(IDatabase db, string key, Func<Task<List<UserModel>?>> dbFetcher)
    {
        var ttl = (int)CacheTtl.TotalSeconds;
        RedisKey[] keys = [key, EmptyKey(key)];
        if ((int)await db.ScriptEvaluateAsync(CacheTouchScript, keys, [ttl]) == 1)
            return;

        List<UserModel>? users;
        try
        {
            users = await dbFetcher();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Database cold read failed for key {Key}", key);
            throw ColdReadUnavailable(ex);
        }

        if (users is null)
        {
            logger.LogWarning("Database cold read returned no authoritative result for key {Key}", key);
            throw ColdReadUnavailable();
        }

        RedisValue[] args = [ttl, .. users.Select(u => (RedisValue)u.Id)];
        await db.ScriptEvaluateAsync(CacheInitializeScript, keys, args);
    }

    private static BusinessException ColdReadUnavailable(Exception? inner = null) =>
        new(ErrorCode.DatabaseOperationFailed, "点赞状态暂时不可用，请稍后重试", 503, null, inner);
}
