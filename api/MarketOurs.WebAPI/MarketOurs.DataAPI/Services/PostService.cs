using MarketOurs.DataAPI.Configs;
using System.Collections.Concurrent;
using System.Text.Json;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services;

/// <summary>
/// 帖子服务接口，处理帖子的增删改查、缓存逻辑、点击量统计及点赞等业务
/// </summary>
public interface IPostService
{
    /// <summary>
    /// 分页获取所有帖子
    /// </summary>
    /// <param name="params">分页参数</param>
    /// <returns>分页结果</returns>
    Task<PagedResultDto<PostDto>> GetAllAsync(PaginationParams @params);
    Task<PagedResultDto<PostDto>> GetAllAsync(PaginationParams @params, string requesterUserId);

    /// <summary>
    /// 获取热门帖子列表
    /// </summary>
    /// <param name="count">获取数量</param>
    /// <returns>帖子列表</returns>
    Task<List<PostDto>> GetHotAsync(int count = 10);
    Task<List<PostDto>> GetHotAsync(int count, string requesterUserId);

    /// <summary>
    /// 分页获取指定用户发布的帖子
    /// </summary>
    /// <param name="userId">用户ID</param>
    /// <param name="params">分页参数</param>
    /// <returns>分页结果</returns>
    Task<PagedResultDto<PostDto>> GetByUserIdAsync(string userId, PaginationParams @params);
    Task<PagedResultDto<PostDto>> GetByUserIdAsync(
        string userId, PaginationParams @params, string requesterUserId);

    /// <summary>
    /// 根据ID获取帖子详情
    /// </summary>
    /// <param name="id">帖子ID</param>
    /// <returns>帖子DTO，不存在则返回null</returns>
    Task<PostDto?> GetByIdAsync(string id, string? requesterUserId = null);

    /// <summary>
    /// 根据ID获取帖子详情，包含待审核帖子
    /// </summary>
    /// <param name="id">帖子ID</param>
    /// <returns>帖子DTO，不存在则返回null</returns>
    Task<PostDto?> GetByIdIncludingPendingAsync(string id, string? requesterUserId = null);

    /// <summary>
    /// 创建新帖子
    /// </summary>
    /// <param name="createDto">创建参数</param>
    /// <returns>创建成功的帖子DTO</returns>
    Task<PostDto> CreateAsync(PostCreateDto createDto);

    /// <summary>
    /// 更新帖子内容
    /// </summary>
    /// <param name="id">帖子ID</param>
    /// <param name="updateDto">更新参数</param>
    /// <param name="isAdmin">是否为管理员</param>
    /// <returns>更新后的帖子DTO</returns>
    Task<PostDto> UpdateAsync(string id, PostUpdateDto updateDto, bool isAdmin = false);

    /// <summary>
    /// 删除帖子
    /// </summary>
    /// <param name="id">帖子ID</param>
    Task DeleteAsync(string id);

    /// <summary>
    /// 增加帖子浏览量 (支持 Redis 缓存同步)
    /// </summary>
    /// <param name="id">帖子ID</param>
    Task IncrementWatchAsync(string id);

    /// <summary>
    /// 设置用户对帖子的点赞状态，返回操作后的最新状态
    /// </summary>
    /// <param name="userId">用户ID</param>
    /// <param name="postId">帖子ID</param>
    Task<LikeToggleResult> SetLikesAsync(string userId, string postId);

    /// <summary>
    /// 设置用户对帖子的点踩状态，返回操作后的最新状态
    /// </summary>
    /// <param name="userId">用户ID</param>
    /// <param name="postId">帖子ID</param>
    Task<LikeToggleResult> SetDislikesAsync(string userId, string postId);

    /// <summary>
    /// 获取帖子的评论列表 (构建树形结构)
    /// </summary>
    /// <param name="id">帖子ID</param>
    /// <param name="type">排序类型 (Hot/New)</param>
    /// <returns>评论树列表</returns>
    Task<List<CommentDto>> GetCommentsAsync(string id, string type, string? requesterUserId = null, bool isAdmin = false);

    /// <summary>
    /// 全文搜索帖子 (基于关键词)
    /// </summary>
    /// <param name="params">包含关键词的分页参数</param>
    /// <returns>搜索结果分页对象</returns>
    Task<PagedResultDto<PostDto>> SearchAsync(PaginationParams @params);
    Task<PagedResultDto<PostDto>> SearchAsync(PaginationParams @params, string requesterUserId);

    /// <summary>
    /// 更新帖子审核状态
    /// </summary>
    /// <param name="id">帖子 ID</param>
    /// <param name="isReview">是否审核通过</param>
    /// <returns>操作后的帖子DTO</returns>
    Task<PostDto> UpdateReviewAsync(string id, bool isReview, string reviewerId);

    /// <summary>
    /// 管理员单独更新帖子标签，不触发内容重新审核
    /// </summary>
    Task<PostDto> UpdateTagAsync(string id, string? tagId);
}

public class PostService(
    IPostRepo postRepo,
    ICommentRepo commentRepo,
    IUserRepo userRepo,
    ILikeManager likeManager,
    IDistributedCache distributedCache,
    IMemoryCache memoryCache,
    IEnumerable<IConnectionMultiplexer> redisEnumerable,
    ILogger<PostService> logger,
    UploadKeyService uploadKeyService,
    IStorageService storageService,
    HotListConfig hotListConfig,
    IIpLocationService ipLocationService,
    IHttpContextAccessor httpContextAccessor,
    IPostTagService? postTagService = null,
    ReviewMessageQueue? reviewQueue = null,
    ISchoolContextAccessor? school = null,
    ISchoolFeatureReader? features = null) : IPostService
{
    // 供异步消息标记归属；没有学校上下文时为空，消费者会隔离该消息。
    private string SchoolId => school?.Current?.SchoolId ?? "";
    private readonly IConnectionMultiplexer? _redis = redisEnumerable.FirstOrDefault();
    private readonly TimeSpan hotListMaxPostAge = hotListConfig.MaxPostAge;
    // 每校一把锁：一校重建热榜变慢时不阻塞其他学校。
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CacheLocks = new();

    // 缓存过期时间配置
    private static readonly TimeSpan LocalHotCacheTtl = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LocalPostCacheTtl = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan DistHotCacheTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DistPostCacheTtl = TimeSpan.FromMinutes(10);
    private const int WatchSyncThreshold = 10;
    private SchoolKeys Keys => SchoolKeys.For(school);

    /// <inheritdoc/>
    public async Task<PagedResultDto<PostDto>> GetAllAsync(PaginationParams @params)
    {
        var tagId = NormalizeTagId(@params.TagId);
        var totalCountTask = postRepo.CountAsync(tagId);
        var postsTask = postRepo.GetAllDtosAsync(@params.PageIndex, @params.PageSize, tagId);
        await Task.WhenAll(totalCountTask, postsTask);
        var totalCount = totalCountTask.Result;
        var posts = postsTask.Result;
        var dtos = posts.ToList();
        await FillPostsDynamicDataAsync(dtos);

        return PagedResultDto<PostDto>.Success(dtos, totalCount, @params.PageIndex, @params.PageSize);
    }

    public async Task<PagedResultDto<PostDto>> GetAllAsync(PaginationParams @params, string requesterUserId)
    {
        var tagId = NormalizeTagId(@params.TagId);
        var totalCountTask = postRepo.CountVisibleToAsync(requesterUserId, tagId);
        var postsTask = postRepo.GetAllDtosVisibleToAsync(
            requesterUserId, @params.PageIndex, @params.PageSize, tagId);
        await Task.WhenAll(totalCountTask, postsTask);
        var dtos = postsTask.Result.ToList();
        await FillPostsDynamicDataAsync(dtos, requesterUserId);

        return PagedResultDto<PostDto>.Success(
            dtos, totalCountTask.Result, @params.PageIndex, @params.PageSize);
    }

    /// <inheritdoc/>
    public async Task<List<PostDto>> GetHotAsync(int count = 10)
    {
        if (school == null) return await FillHotListAsync(await LoadHotAsync(count, reload: false));

        // 有学校上下文时按档位缓存，并在返回前向数据库复核：撤审、删除或改动过的帖子不会从任何实例的旧缓存读出。
        count = Math.Clamp(count, 1, SchoolKeys.HotSizes[^1]);
        var size = SchoolKeys.HotSizes.First(s => s >= count);
        var posts = await LoadHotAsync(size, reload: false);
        if (!await IsCurrentAsync(posts))
        {
            posts = await LoadHotAsync(size, reload: true);
            var approved = await postRepo.GetReviewedRevisionsAsync(posts.Select(p => p.Id).ToArray());
            posts = posts.Where(p => approved.ContainsKey(p.Id)).ToList();
        }

        return (await FillHotListAsync(posts)).Take(count).ToList();
    }

    private async Task<bool> IsCurrentAsync(IReadOnlyCollection<PostDto> posts)
    {
        if (posts.Count == 0) return true;
        var revisions = await postRepo.GetReviewedRevisionsAsync(posts.Select(p => p.Id).ToArray());
        return posts.All(p => revisions.TryGetValue(p.Id, out var updated) && updated == p.UpdatedAt);
    }

    private async Task<List<PostDto>> LoadHotAsync(int count, bool reload)
    {
        var memCacheKey = Keys.HotPostsMem(count);
        if (!reload && memoryCache.TryGetValue<List<PostDto>>(memCacheKey, out var memCachedList) && memCachedList != null)
        {
            return memCachedList;
        }

        var cacheLock = CacheLocks.GetOrAdd(memCacheKey, _ => new SemaphoreSlim(1, 1));
        await cacheLock.WaitAsync();
        try
        {
            if (!reload && memoryCache.TryGetValue<List<PostDto>>(memCacheKey, out var retryMemCachedList) &&
                retryMemCachedList != null)
            {
                return retryMemCachedList;
            }

            var distCacheKey = Keys.HotPostsDist(count);
            List<PostDto>? dtos = null;

            try
            {
                var cachedData = reload ? null : await distributedCache.GetStringAsync(distCacheKey);
                if (!string.IsNullOrEmpty(cachedData))
                {
                    dtos = JsonSerializer.Deserialize<List<PostDto>>(cachedData);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to read hot posts from Redis");
            }

            if (dtos == null)
            {
                dtos = await postRepo.GetHotDtosAsync(count);
                try
                {
                    await distributedCache.SetStringAsync(distCacheKey, JsonSerializer.Serialize(dtos),
                        new DistributedCacheEntryOptions
                        {
                            AbsoluteExpirationRelativeToNow = DistHotCacheTtl
                        });
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to write hot posts to Redis");
                }
            }

            memoryCache.Set(memCacheKey, dtos, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = LocalHotCacheTtl,
                Size = 1
            });

            return dtos;
        }
        finally
        {
            cacheLock.Release();
        }
    }

    public async Task<List<PostDto>> GetHotAsync(int count, string requesterUserId)
    {
        var blockedUserIdsTask = userRepo.GetBlockedUserIdsAsync(requesterUserId);
        var postsTask = GetHotAsync(count);
        await Task.WhenAll(blockedUserIdsTask, postsTask);
        var blockedUserIds = blockedUserIdsTask.Result.ToHashSet(StringComparer.OrdinalIgnoreCase);

        return postsTask.Result
            .Where(post => !blockedUserIds.Contains(post.UserId))
            .ToList();
    }

    /// <summary>
    /// 并行填充列表的动态数据。为避免污染缓存中的共享 DTO 对象，
    /// 先克隆每个 DTO 再填充（与 GetByIdAsync 中 ClonePostDto 的做法一致）。
    /// </summary>
    private async Task<List<PostDto>> FillListAsync(List<PostDto> source, string? requesterUserId = null)
    {
        var clones = source.Select(ClonePostDto).ToList();
        await FillPostsDynamicDataAsync(clones, requesterUserId);
        return clones;
    }

    private async Task<List<PostDto>> FillHotListAsync(List<PostDto> source)
    {
        var now = DateTime.UtcNow;
        var earliestCreatedAt = now - hotListMaxPostAge;
        // Redis/内存缓存可能仍包含规则生效前写入的旧帖子，返回前再次过滤。
        var posts = await FillListAsync(source
            .Where(post => post.CreatedAt >= earliestCreatedAt)
            .ToList());
        foreach (var post in posts)
        {
            var ageInDays = Math.Max(0, (now - post.CreatedAt).TotalDays);
            var score = ((post.Watch + post.Likes * 3 - post.Dislikes * 2)
                / Math.Pow(ageInDays + 2, 1.3)) * 10;
            post.Heat = (int)score;
        }

        return posts
            .OrderByDescending(post => post.Heat)
            .ThenByDescending(post => post.CreatedAt)
            .ThenBy(post => post.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<PagedResultDto<PostDto>> GetByUserIdAsync(string userId, PaginationParams @params)
    {
        var totalCountTask = postRepo.CountByUserIdAsync(userId);
        var postsTask = postRepo.GetByUserDtosAsync(userId, @params.PageIndex, @params.PageSize);
        await Task.WhenAll(totalCountTask, postsTask);
        var totalCount = totalCountTask.Result;
        var posts = postsTask.Result;
        var dtos = posts.ToList();

        await FillPostsDynamicDataAsync(dtos);

        return PagedResultDto<PostDto>.Success(dtos, totalCount, @params.PageIndex, @params.PageSize);
    }

    public async Task<PagedResultDto<PostDto>> GetByUserIdAsync(
        string userId, PaginationParams @params, string requesterUserId)
    {
        var blockedUserIds = await userRepo.GetBlockedUserIdsAsync(requesterUserId);
        if (blockedUserIds.Contains(userId, StringComparer.OrdinalIgnoreCase))
        {
            return PagedResultDto<PostDto>.Success([], 0, @params.PageIndex, @params.PageSize);
        }

        return await GetByUserIdAsync(userId, @params);
    }

    private readonly ConcurrentDictionary<string, Task<PostDto?>> _getByIdTasks = new();

    /// <inheritdoc/>
    public async Task<PostDto?> GetByIdAsync(string id, string? requesterUserId = null)
    {
        var memCacheKey = Keys.PostMem(id);
        if (school != null)
        {
            // 先复核再使用缓存；已撤审或删除的帖子不返回，改动过的重新加载。
            var revisions = await postRepo.GetReviewedRevisionsAsync([id]);
            if (!revisions.TryGetValue(id, out var updated)) return null;
            if (memoryCache.TryGetValue<PostDto>(memCacheKey, out var local) && local != null && local.UpdatedAt == updated)
                return await FillDynamicData(ClonePostDto(local), requesterUserId);
            var shared = await ReadSharedPostAsync(id);
            if (shared == null || shared.UpdatedAt != updated)
            {
                memoryCache.Remove(memCacheKey);
                await RemoveSharedPostAsync(id);
            }
        }
        else if (memoryCache.TryGetValue<PostDto>(memCacheKey, out var memCachedDto) && memCachedDto != null)
        {
            return await FillDynamicData(ClonePostDto(memCachedDto), requesterUserId);
        }

        // Request coalescing to prevent penetration storm
        var task = _getByIdTasks.GetOrAdd(id, async _ =>
        {
            try
            {
                var distCacheKey = Keys.PostDist(id);
                PostDto? dto = null;

                try
                {
                    var cachedData = await distributedCache.GetStringAsync(distCacheKey);
                    if (!string.IsNullOrEmpty(cachedData))
                    {
                        dto = JsonSerializer.Deserialize<PostDto>(cachedData);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to read post cache from Redis");
                }

                if (dto == null)
                {
                    var post = await postRepo.GetReviewedByIdAsync(id);
                    if (post == null) return null;
                    dto = MapToDto(post);

                    try
                    {
                        await distributedCache.SetStringAsync(distCacheKey, JsonSerializer.Serialize(dto),
                            new DistributedCacheEntryOptions
                            {
                                AbsoluteExpirationRelativeToNow = DistPostCacheTtl
                            });
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Failed to write post cache to Redis");
                    }
                }

                memoryCache.Set(memCacheKey, dto, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = LocalPostCacheTtl,
                    Size = 1
                });

                return dto;
            }
            finally
            {
                _getByIdTasks.TryRemove(id, out var _);
            }
        });

        var resultDto = await task;
        if (resultDto == null) return null;

        // Create a new instance if needed, but FillDynamicData modifies it in-place which might be a race condition if multiple awaiters run it concurrently.
        // Wait, FillDynamicData modifies dto.Likes, etc. The original code also modified it in-place.
        return await FillDynamicData(ClonePostDto(resultDto), requesterUserId);
    }

    private async Task<PostDto?> ReadSharedPostAsync(string id)
    {
        try
        {
            var cached = await distributedCache.GetStringAsync(Keys.PostDist(id));
            return string.IsNullOrEmpty(cached) ? null : JsonSerializer.Deserialize<PostDto>(cached);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read post cache from Redis");
            return null;
        }
    }

    private async Task RemoveSharedPostAsync(string id)
    {
        try
        {
            await distributedCache.RemoveAsync(Keys.PostDist(id));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to drop a stale post cache entry");
        }
    }

    public async Task<PostDto?> GetByIdIncludingPendingAsync(string id, string? requesterUserId = null)
    {
        var post = await postRepo.GetByIdAsync(id);
        return post == null ? null : await FillDynamicData(MapToDto(post), requesterUserId);
    }

    private async Task<PostDto> FillDynamicData(PostDto dto, string? requesterUserId = null)
    {
        // 并发发起所有独立的 Redis 读取，借助 StackExchange.Redis 的自动 pipelining
        // 将原本逐个 await 的串行往返合并为少量并发波次，显著降低延迟
        var likesTask = likeManager.GetPostLikesAsync(dto.Id, dto.Likes);
        var dislikesTask = likeManager.GetPostDislikesAsync(dto.Id, dto.Dislikes);
        var watchTask = GetPostWatchAsync(dto.Id, dto.Watch);

        Task<bool>? likedTask = null;
        Task<bool>? dislikedTask = null;
        if (!string.IsNullOrWhiteSpace(requesterUserId))
        {
            likedTask = likeManager.IsPostLikedAsync(dto.Id, requesterUserId);
            dislikedTask = likeManager.IsPostDislikedAsync(dto.Id, requesterUserId);
        }

        dto.Likes = await likesTask;
        dto.Dislikes = await dislikesTask;
        dto.Watch = await watchTask;
        dto.IsLiked = likedTask != null && await likedTask;
        dto.IsDisliked = dislikedTask != null && await dislikedTask;
        return dto;
    }

    private async Task FillPostsDynamicDataAsync(List<PostDto> dtos, string? requesterUserId = null)
    {
        if (dtos.Count == 0)
        {
            return;
        }

        var postIds = dtos.Select(dto => dto.Id).ToArray();
        var likeFallbacks = dtos.ToDictionary(dto => dto.Id, dto => dto.Likes);
        var dislikeFallbacks = dtos.ToDictionary(dto => dto.Id, dto => dto.Dislikes);
        var watchFallbacks = dtos.ToDictionary(dto => dto.Id, dto => dto.Watch);

        var likeCountsTask = likeManager.GetPostCountsBatchAsync(postIds, Keys.PostLikes, likeFallbacks);
        var dislikeCountsTask = likeManager.GetPostCountsBatchAsync(postIds, Keys.PostDislikes, dislikeFallbacks);
        var watchCountsTask = GetPostWatchBatchAsync(postIds, watchFallbacks);
        Task<Dictionary<string, (bool IsLiked, bool IsDisliked)>>? reactionStatesTask = null;

        if (!string.IsNullOrWhiteSpace(requesterUserId))
        {
            reactionStatesTask = likeManager.GetPostReactionStateBatchAsync(postIds, requesterUserId);
        }

        await Task.WhenAll(new Task[]
        {
            likeCountsTask,
            dislikeCountsTask,
            watchCountsTask
        }.Concat(reactionStatesTask != null ? [reactionStatesTask] : []));

        var likeCounts = likeCountsTask.Result ?? new Dictionary<string, int>();
        var dislikeCounts = dislikeCountsTask.Result ?? new Dictionary<string, int>();
        var watchCounts = watchCountsTask.Result ?? new Dictionary<string, int>();
        var reactionStates = reactionStatesTask?.Result;

        foreach (var dto in dtos)
        {
            dto.Likes = likeCounts.GetValueOrDefault(dto.Id, dto.Likes);
            dto.Dislikes = dislikeCounts.GetValueOrDefault(dto.Id, dto.Dislikes);
            dto.Watch = watchCounts.GetValueOrDefault(dto.Id, dto.Watch);

            if (reactionStates != null && reactionStates.TryGetValue(dto.Id, out var state))
            {
                dto.IsLiked = state.IsLiked;
                dto.IsDisliked = state.IsDisliked;
            }
        }
    }

    private static PostDto ClonePostDto(PostDto dto)
    {
        return new PostDto
        {
            Id = dto.Id,
            Title = dto.Title,
            Content = dto.Content,
            Images = dto.Images.ToList(),
            CreatedAt = dto.CreatedAt,
            UpdatedAt = dto.UpdatedAt,
            UserId = dto.UserId,
            Author = dto.Author,
            TagId = dto.TagId,
            Tag = dto.Tag,
            Likes = dto.Likes,
            Dislikes = dto.Dislikes,
            IsLiked = dto.IsLiked,
            IsDisliked = dto.IsDisliked,
            Watch = dto.Watch,
            Heat = dto.Heat,
            IpLocation = dto.IpLocation,
            IsReview = dto.IsReview,
            AiReason = dto.AiReason,
            AiReviewedOn = dto.AiReviewedOn,
            ReviewedOn = dto.ReviewedOn,
            ReviewedBy = dto.ReviewedBy
        };
    }

    /// <inheritdoc/>
    public async Task IncrementWatchAsync(string id)
    {
        if (_redis == null)
        {
            await postRepo.IncrementWatchAsync(id);
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var watchKey = Keys.PostWatch(id);
            var currentWatch = await db.StringIncrementAsync(watchKey);

            if (currentWatch > 0 && currentWatch % WatchSyncThreshold == 0)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await postRepo.AddWatchCountAsync(id, WatchSyncThreshold);
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Failed to async sync watch count: {PostId}", id);
                    }
                });
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to increment watch in Redis: {PostId}", id);
            await postRepo.IncrementWatchAsync(id);
        }
    }

    public async Task<PostDto> CreateAsync(PostCreateDto createDto)
    {
        var user = await userRepo.GetByIdAsync(createDto.UserId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");

        var images = NormalizeImages(createDto.Images);
        var tag = postTagService == null
            ? null
            : await postTagService.GetValidTagForPostAsync(createDto.TagId);

        // 获取客户端 IP 属地（必须在创建实体时立即获取，不能在异步审核后获取）
        var ipLocation = "未知";
        try
        {
            if (httpContextAccessor.HttpContext != null)
            {
                ipLocation = ipLocationService.GetClientIpAndLocation(httpContextAccessor.HttpContext, out _);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to get IP location for post creation");
        }

        var reviewRequired = features == null || (await features.GetAsync()).PostReviewRequired;
        var post = new PostModel
        {
            Title = createDto.Title,
            Content = createDto.Content,
            Images = images,
            UserId = createDto.UserId,
            TagId = tag?.Id,
            Tag = tag,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Likes = 0,
            Dislikes = 0,
            Watch = 0,
            IpLocation = ipLocation,
            IsReview = !reviewRequired,
            RequestReview = reviewRequired
        };

        // 先认领再写库：清理任务与发布互斥。写库失败时不删除文件，用户可用同一密钥重试，
        // 最终未发布的文件由清理任务在过期后处理。
        var trackedImages = await ClaimImagesAsync(createDto.UploadKey, images);
        await postRepo.CreateAsync(post);
        InvalidateGlobalCaches();

        if (MergeTrackedImages(post, trackedImages))
        {
            post.RequestReview = false; // 待审事件已随首次保存提交
            await postRepo.UpdateAsync(post);
            InvalidateCache(post.Id);
        }

        await CompleteImagesAsync(createDto.UploadKey, post.Images);

        if (reviewQueue != null && reviewRequired)
        {
            await reviewQueue.EnqueueAsync(new ReviewMessage(post.Id, ReviewType.Post, SchoolId));
        }

        return MapToDto(post);
    }

    public async Task<PostDto> UpdateAsync(string id, PostUpdateDto updateDto, bool isAdmin = false)
    {
        var post = await postRepo.GetByIdAsync(id);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");

        post.Title = updateDto.Title;
        post.Content = updateDto.Content;
        var previousImages = post.Images;
        post.Images = NormalizeImages(updateDto.Images);
        var tag = postTagService == null
            ? null
            : await postTagService.GetValidTagForPostAsync(updateDto.TagId, isAdmin);
        post.TagId = tag?.Id;
        post.Tag = tag;
        post.UpdatedAt = DateTime.UtcNow;
        var reviewRequired = !isAdmin && (features == null || (await features.GetAsync()).PostReviewRequired);
        post.IsReview = !reviewRequired;
        post.RequestReview = reviewRequired;

        // 已发布的旧图不需要再次认领。
        var newImages = post.Images.Except(previousImages, StringComparer.Ordinal).ToList();
        var trackedImages = await ClaimImagesAsync(updateDto.UploadKey, newImages);
        await postRepo.UpdateAsync(post);
        InvalidateCache(id);

        if (MergeTrackedImages(post, trackedImages))
        {
            post.RequestReview = false;
            await postRepo.UpdateAsync(post);
            InvalidateCache(id);
        }

        await CompleteImagesAsync(updateDto.UploadKey, newImages.Concat(trackedImages));

        if (reviewQueue != null && reviewRequired)
        {
            await reviewQueue.EnqueueAsync(new ReviewMessage(post.Id, ReviewType.Post, SchoolId));
        }

        return MapToDto(post);
    }

    /// <summary>认领即将发布的图片，返回上传密钥关联的文件列表</summary>
    private async Task<List<string>> ClaimImagesAsync(string? uploadKey, List<string> images)
    {
        if (string.IsNullOrWhiteSpace(uploadKey) && images.Count == 0) return [];

        var trackedImages = await uploadKeyService.GetTrackedFilesAsync(uploadKey);
        await uploadKeyService.ClaimAsync(images.Concat(trackedImages));
        return trackedImages;
    }

    private async Task CompleteImagesAsync(string? uploadKey, IEnumerable<string> images)
    {
        var published = images.ToList();
        if (string.IsNullOrWhiteSpace(uploadKey) && published.Count == 0) return;
        await uploadKeyService.CompleteAsync(uploadKey, published);
    }

    private static List<string> NormalizeImages(IEnumerable<string>? images)
    {
        return images?
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .Distinct(StringComparer.Ordinal)
            .ToList() ?? [];
    }

    private static bool MergeTrackedImages(PostModel post, IEnumerable<string>? trackedImages)
    {
        var merged = post.Images
            .Concat(trackedImages ?? [])
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (merged.SequenceEqual(post.Images)) return false;

        post.Images = merged;
        post.UpdatedAt = DateTime.UtcNow;
        return true;
    }

    public async Task DeleteAsync(string id)
    {
        var post = await postRepo.GetByIdAsync(id);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");
        await postRepo.DeleteAsync(id);
        InvalidateCache(id);
    }

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetLikesAsync(string userId, string postId)
    {
        var post = await postRepo.GetReviewedByIdAsync(postId);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");

        return await likeManager.SetPostLikeAsync(postId, userId);
    }

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetDislikesAsync(string userId, string postId)
    {
        var post = await postRepo.GetReviewedByIdAsync(postId);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");

        return await likeManager.SetPostDislikeAsync(postId, userId);
    }

    /// <inheritdoc/>
    public async Task<List<CommentDto>> GetCommentsAsync(string id, string type, string? requesterUserId = null, bool isAdmin = false)
    {
        var post = isAdmin
            ? await postRepo.GetByIdAsync(id)
            : await postRepo.GetReviewedByIdAsync(id);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");

        // 尝试从本地缓存读取评论列表
        var cacheKey = Keys.PostComments(id);
        if (school == null && !isAdmin && string.IsNullOrWhiteSpace(requesterUserId)
            && memoryCache.TryGetValue<List<CommentDto>>(cacheKey, out var cachedComments) && cachedComments != null)
        {
            return cachedComments;
        }

        var comments = await postRepo.GetCommentsAsync(id, requesterUserId, isAdmin);
        if (comments.Count == 0) return [];

        var allDtos = comments
            .Select(CommentService.MapToDto)
            .ToList();

        // 登录用户:一次性批量查出该用户在本帖下点赞/点踩的评论集合,
        // 替代原先逐条评论各 2 次的 IsCommentLiked/Disliked 查询(N+1 → 2 次查询)。
        HashSet<string>? likedSet = null;
        HashSet<string>? dislikedSet = null;
        if (!string.IsNullOrWhiteSpace(requesterUserId))
        {
            (likedSet, dislikedSet) = await commentRepo.GetUserCommentReactionsAsync(id, requesterUserId);
        }

        // 填充点赞/点踩计数(O(1) Redis SCARD,并行执行);点赞状态用上面的批量集合判断。
        var commentIds = allDtos.Select(dto => dto.Id).ToArray();
        var likeFallbacks = allDtos.ToDictionary(dto => dto.Id, dto => dto.Likes);
        var dislikeFallbacks = allDtos.ToDictionary(dto => dto.Id, dto => dto.Dislikes);
        var commentLikesTask = likeManager.GetCommentCountsBatchAsync(commentIds, Keys.CommentLikes, likeFallbacks);
        var commentDislikesTask = likeManager.GetCommentCountsBatchAsync(commentIds, Keys.CommentDislikes, dislikeFallbacks);
        await Task.WhenAll(commentLikesTask, commentDislikesTask);

        var commentLikes = commentLikesTask.Result;
        var commentDislikes = commentDislikesTask.Result;

        foreach (var dto in allDtos)
        {
            dto.Likes = commentLikes.GetValueOrDefault(dto.Id, dto.Likes);
            dto.Dislikes = commentDislikes.GetValueOrDefault(dto.Id, dto.Dislikes);
            if (likedSet != null)
            {
                dto.IsLiked = likedSet.Contains(dto.Id);
                dto.IsDisliked = dislikedSet!.Contains(dto.Id);
            }
        }

        // 构建树形结构
        var commentDict = allDtos.ToDictionary(c => c.Id);
        var rootComments = new List<CommentDto>();

        foreach (var dto in allDtos)
        {
            if (string.IsNullOrEmpty(dto.ParentCommentId))
            {
                rootComments.Add(dto);
            }
            else if (commentDict.TryGetValue(dto.ParentCommentId, out var parent))
            {
                parent.RepliedComments.Add(dto);
            }
            else
            {
                // 如果找不到父级，视为根评论（健壮性处理）
                rootComments.Add(dto);
            }
        }

        // 定义排序函数
        void SortComments(List<CommentDto> list)
        {
            if (type == "Like")
                list.Sort((a, b) => b.Likes.CompareTo(a.Likes));
            else
                list.Sort((a, b) => b.UpdatedAt.CompareTo(a.UpdatedAt));

            foreach (var comment in list.Where(comment => comment.RepliedComments.Count != 0))
            {
                SortComments(comment.RepliedComments);
            }
        }

        SortComments(rootComments);

        if (school == null && !isAdmin && string.IsNullOrWhiteSpace(requesterUserId))
        {
            memoryCache.Set(cacheKey, rootComments, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2),
                Size = 1
            });
        }

        return rootComments;
    }

    public async Task<PagedResultDto<PostDto>> SearchAsync(PaginationParams @params)
    {
        var keyword = @params.Keyword?.Trim();
        var tagId = NormalizeTagId(@params.TagId);
        if (string.IsNullOrWhiteSpace(keyword))
            return PagedResultDto<PostDto>.Success([], 0, @params.PageIndex, @params.PageSize);

        var totalCountTask = postRepo.SearchCountAsync(keyword, tagId);
        var resultsTask = postRepo.SearchDtosAsync(keyword, @params.PageIndex, @params.PageSize, tagId);
        await Task.WhenAll(totalCountTask, resultsTask);
        var totalCount = totalCountTask.Result;
        var results = resultsTask.Result;
        var dtos = results.ToList();

        await FillPostsDynamicDataAsync(dtos);

        return PagedResultDto<PostDto>.Success(dtos, totalCount, @params.PageIndex, @params.PageSize);
    }

    public async Task<PagedResultDto<PostDto>> SearchAsync(PaginationParams @params, string requesterUserId)
    {
        var keyword = @params.Keyword?.Trim();
        if (string.IsNullOrWhiteSpace(keyword))
            return PagedResultDto<PostDto>.Success([], 0, @params.PageIndex, @params.PageSize);

        var tagId = NormalizeTagId(@params.TagId);
        var totalCountTask = postRepo.SearchCountVisibleToAsync(keyword, requesterUserId, tagId);
        var resultsTask = postRepo.SearchDtosVisibleToAsync(
            keyword, requesterUserId, @params.PageIndex, @params.PageSize, tagId);
        await Task.WhenAll(totalCountTask, resultsTask);
        var dtos = resultsTask.Result.ToList();
        await FillPostsDynamicDataAsync(dtos, requesterUserId);

        return PagedResultDto<PostDto>.Success(
            dtos, totalCountTask.Result, @params.PageIndex, @params.PageSize);
    }

    private static string? NormalizeTagId(string? tagId)
    {
        var normalized = tagId?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    public async Task<PostDto> UpdateReviewAsync(string id, bool isReview, string reviewerId)
    {
        var post = await postRepo.GetByIdAsync(id);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");

        post.ManualReview = true;
        post.IsReview = isReview;
        post.UpdatedAt = DateTime.UtcNow;
        post.ReviewedOn = DateTime.UtcNow;
        post.ReviewedBy = reviewerId;

        await postRepo.UpdateAsync(post);
        InvalidateCache(id);
        return MapToDto(post);
    }

    public async Task<PostDto> UpdateTagAsync(string id, string? tagId)
    {
        var post = await postRepo.GetByIdAsync(id);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");

        var tag = postTagService == null
            ? null
            : await postTagService.GetValidTagForPostAsync(tagId, allowInactive: true);

        await postRepo.SetTagAsync(id, tag?.Id);
        post.TagId = tag?.Id;
        post.Tag = tag;
        post.UpdatedAt = DateTime.UtcNow;
        InvalidateCache(id);
        return MapToDto(post);
    }

    private async Task<int> GetPostWatchAsync(string postId, int fallbackCount)

    {
        if (_redis == null) return fallbackCount;
        try
        {
            var db = _redis.GetDatabase();
            var watchKey = Keys.PostWatch(postId);
            var val = await db.StringGetAsync(watchKey);
            if (val.HasValue && int.TryParse(val.ToString(), out var count))
            {
                return Math.Max(count, fallbackCount);
            }

            if (fallbackCount > 0)
            {
                await db.StringSetAsync(watchKey, fallbackCount.ToString());
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to get watch count from Redis: {PostId}", postId);
        }

        return fallbackCount;
    }

    private async Task<Dictionary<string, int>> GetPostWatchBatchAsync(
        IReadOnlyCollection<string> postIds,
        IReadOnlyDictionary<string, int> fallbackCounts)
    {
        var result = postIds.ToDictionary(id => id, id => fallbackCounts.GetValueOrDefault(id, 0));
        if (postIds.Count == 0 || _redis == null)
        {
            return result;
        }

        try
        {
            var db = _redis.GetDatabase();
            var tasks = postIds.ToDictionary(id => id, id => db.StringGetAsync(Keys.PostWatch(id)));
            await Task.WhenAll(tasks.Values);

            foreach (var (postId, task) in tasks)
            {
                var fallback = fallbackCounts.GetValueOrDefault(postId, 0);
                if (task.Result.HasValue && int.TryParse(task.Result.ToString(), out var count))
                {
                    result[postId] = Math.Max(count, fallback);
                }
                else
                {
                    result[postId] = fallback;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to get post watch counts from Redis batch");
        }

        return result;
    }

    private void InvalidateCache(string postId)
    {
        memoryCache.Remove(Keys.PostMem(postId));
        _ = distributedCache.RemoveAsync(Keys.PostDist(postId));
        InvalidateGlobalCaches();
    }

    private void InvalidateGlobalCaches()
    {
        // 清除所有热门列表缓存，因为贴子变更会影响排名
        foreach (var i in SchoolKeys.HotSizes)
        {
            memoryCache.Remove(Keys.HotPostsMem(i));
            _ = distributedCache.RemoveAsync(Keys.HotPostsDist(i));
        }
    }

    public static PostDto MapToDto(PostModel post)
    {
        return new PostDto
        {
            Id = post.Id,
            Title = post.Title,
            Content = post.Content,
            Images = post.Images,
            CreatedAt = post.CreatedAt,
            UpdatedAt = post.UpdatedAt,
            UserId = post.UserId,
            TagId = post.TagId,
            Tag = post.Tag == null ? null : PostTagService.MapToDto(post.Tag),
            Author = post.User != null!
                ? new UserSimpleDto
                {
                    Id = post.User.Id,
                    Name = post.User.Name,
                    Avatar = post.User.Avatar
                }
                : null,
            Likes = post.Likes,
            Dislikes = post.Dislikes,
            Watch = post.Watch,
            IpLocation = post.IpLocation,
            IsReview = post.IsReview,
            AiReason = post.AiReason,
            AiReviewedOn = post.AiReviewedOn,
            ReviewedOn = post.ReviewedOn,
            ReviewedBy = post.ReviewedBy
        };
    }
}
