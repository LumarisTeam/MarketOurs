using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Configs;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.Data.DTOs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace MarketOurs.DataAPI.Services;

/// <summary>
/// 评论服务接口，处理评论的创建、查询、更新、删除及点赞等业务，支持树形结构显示
/// </summary>
public interface ICommentService
{
    /// <summary>
    /// 获取所有评论 (分页)
    /// </summary>
    Task<PagedResultDto<CommentDto>> GetAllAsync(PaginationParams @params, bool includeUnreviewed = false);

    /// <summary>
    /// 搜索评论 (基于关键词)
    /// </summary>
    Task<PagedResultDto<CommentDto>> SearchAsync(PaginationParams @params, bool includeUnreviewed = false);

    /// <summary>
    /// 根据 ID 获取评论详情
    /// </summary>
    Task<CommentDto?> GetByIdAsync(string id);

    /// <summary>
    /// 创建新评论 (支持回复)
    /// </summary>
    Task<CommentDto> CreateAsync(CommentCreateDto createDto);

    /// <summary>
    /// 更新评论内容
    /// </summary>
    Task<CommentDto> UpdateAsync(string id, CommentUpdateDto updateDto);

    /// <summary>
    /// 更新评论内容，并支持管理员跳过重新审核
    /// </summary>
    Task<CommentDto> UpdateAsync(string id, CommentUpdateDto updateDto, bool isAdmin);

    /// <summary>
    /// 删除评论
    /// </summary>
    Task DeleteAsync(string id);

    /// <summary>
    /// 更新评论审核状态
    /// </summary>
    Task<CommentDto> UpdateReviewAsync(string id, bool isReview, string reviewerId);

    /// <summary>
    /// 设置用户对评论的点赞状态，返回操作后的最新状态
    /// </summary>
    Task<LikeToggleResult> SetLikesAsync(string userId, string commentId);

    /// <summary>
    /// 设置用户对评论的点踩状态，返回操作后的最新状态
    /// </summary>
    Task<LikeToggleResult> SetDislikesAsync(string userId, string commentId);
}

public class CommentService(
    ICommentRepo commentRepo,
    IUserRepo userRepo,
    IPostRepo postRepo,
    ILikeManager likeManager,
    IMemoryCache memoryCache,
    IDistributedCache distributedCache,
    NotificationMessageQueue notificationQueue,
    ILogger<CommentService> logger,
    IIpLocationService ipLocationService,
    IHttpContextAccessor httpContextAccessor,
    ReviewMessageQueue? reviewQueue = null,
    UploadKeyService? uploadKeyService = null,
    ISchoolContextAccessor? school = null,
    ISchoolFeatureReader? features = null,
    ISchoolOutbox? outbox = null) : ICommentService
{
    // 供异步消息标记归属；没有学校上下文时为空，消费者会隔离该消息。
    private string SchoolId => school?.Current?.SchoolId ?? "";
    private SchoolKeys Keys => SchoolKeys.For(school);
    private const int MaxCommentImages = 3;
    private static readonly TimeSpan LocalCacheTtl = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan DistCacheTtl = TimeSpan.FromMinutes(10);

    /// <inheritdoc/>
    public async Task<PagedResultDto<CommentDto>> GetAllAsync(PaginationParams @params, bool includeUnreviewed = false)
    {
        var totalCount = await commentRepo.CountAsync(includeUnreviewed);
        var comments = await commentRepo.GetAllAsync(@params.PageIndex, @params.PageSize, includeUnreviewed);
        var dtos = comments.Select(MapToDto).ToList();
        foreach (var dto in dtos)
        {
            dto.Likes = await likeManager.GetCommentLikesAsync(dto.Id, dto.Likes);
            dto.Dislikes = await likeManager.GetCommentDislikesAsync(dto.Id, dto.Dislikes);
        }

        return PagedResultDto<CommentDto>.Success(dtos, totalCount, @params.PageIndex, @params.PageSize);
    }

    public async Task<PagedResultDto<CommentDto>> SearchAsync(PaginationParams @params, bool includeUnreviewed = false)
    {
        if (string.IsNullOrWhiteSpace(@params.Keyword))
            return PagedResultDto<CommentDto>.Success([], 0, @params.PageIndex, @params.PageSize);

        var totalCount = await commentRepo.SearchCountAsync(@params.Keyword, includeUnreviewed);
        var comments =
            await commentRepo.SearchAsync(@params.Keyword, @params.PageIndex, @params.PageSize, includeUnreviewed);
        var dtos = comments.Select(MapToDto).ToList();
        foreach (var dto in dtos)
        {
            await FillDynamicData(dto);
        }

        return PagedResultDto<CommentDto>.Success(dtos, totalCount, @params.PageIndex, @params.PageSize);
    }

    public async Task<CommentDto?> GetByIdAsync(string id)
    {
        if (school != null)
        {
            // 评论没有可廉价复核的版本，直接读取数据库，撤审与停校在所有实例立即生效。
            var current = await commentRepo.GetByIdAsync(id);
            return current == null ? null : await FillDynamicData(MapToDto(current));
        }

        var memKey = Keys.CommentMem(id);
        if (memoryCache.TryGetValue<CommentDto>(memKey, out var memDto) && memDto != null)
        {
            return await FillDynamicData(memDto);
        }

        var distKey = Keys.CommentDist(id);
        CommentDto? dto = null;

        try
        {
            var cachedData = await distributedCache.GetStringAsync(distKey);
            if (!string.IsNullOrEmpty(cachedData))
            {
                dto = JsonSerializer.Deserialize<CommentDto>(cachedData);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read comment cache from Redis");
        }

        if (dto == null)
        {
            var comment = await commentRepo.GetByIdAsync(id);
            if (comment == null) return null;
            dto = MapToDto(comment);

            try
            {
                await distributedCache.SetStringAsync(distKey, JsonSerializer.Serialize(dto),
                    new DistributedCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = DistCacheTtl
                    });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to write comment cache to Redis");
            }
        }

        memoryCache.Set(memKey, dto, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = LocalCacheTtl,
            Size = 1
        });

        return await FillDynamicData(dto);
    }

    private async Task<CommentDto> FillDynamicData(CommentDto dto)
    {
        dto.Likes = await likeManager.GetCommentLikesAsync(dto.Id, dto.Likes);
        dto.Dislikes = await likeManager.GetCommentDislikesAsync(dto.Id, dto.Dislikes);
        return dto;
    }

    public async Task<CommentDto> CreateAsync(CommentCreateDto createDto)
    {
        var user = await userRepo.GetByIdAsync(createDto.UserId);
        if (user == null) throw new ResourceAccessException(ErrorCode.UserNotFound, "用户不存在");
        var post = await postRepo.GetReviewedByIdAsync(createDto.PostId);
        if (post == null) throw new ResourceAccessException(ErrorCode.PostNotFound, "帖子不存在");
        if (!string.IsNullOrEmpty(createDto.ParentCommentId))
        {
            var parentComment = await commentRepo.GetReviewedByIdAsync(createDto.ParentCommentId);
            if (parentComment == null)
            {
                throw new ResourceAccessException(ErrorCode.ParentCommentNotFound, "要回复的评论不存在");
            }

            if (parentComment.PostId != createDto.PostId)
            {
                throw new ResourceAccessException(ErrorCode.ParentCommentNotFound, "要回复的评论不属于该帖子");
            }
        }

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
            logger.LogWarning(ex, "Failed to get IP location for comment creation");
        }

        var reviewRequired = features == null || (await features.GetAsync()).PostReviewRequired;
        var comment = new CommentModel
        {
            Content = createDto.Content.Trim(),
            Images = await ClaimImagesAsync(createDto.UploadKey, NormalizeImages(createDto.Images), []),
            UserId = createDto.UserId,
            PostId = createDto.PostId,
            ParentCommentId = createDto.ParentCommentId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            Likes = 0,
            Dislikes = 0,
            IpLocation = ipLocation,
            IsReview = !reviewRequired,
            RequestReview = reviewRequired
        };

        await commentRepo.CreateAsync(comment);
        await CompleteImagesAsync(createDto.UploadKey, comment.Images);
        if (reviewQueue != null && reviewRequired)
        {
            await reviewQueue.EnqueueAsync(new ReviewMessage(comment.Id, ReviewType.Comment, SchoolId));
        }

        // 清除该贴子的评论列表缓存（如果有）
        InvalidateCommentListCache(comment.PostId);

        // 推送通知逻辑。启用持久事件时改为在评论公开的同一事务内产生，未过审的内容不会提前发给他人。
        if (outbox == null) try
        {
            var commenter = user;
            if (string.IsNullOrEmpty(comment.ParentCommentId))
            {
                // 贴子主评论，通知贴子作者
                if (post.UserId != comment.UserId)
                {
                    notificationQueue.Enqueue(new NotificationMessage
                    {
                        SchoolId = SchoolId,
                        UserId = post.UserId,
                        Title = "你的帖子收到了新评论",
                        Content =
                            $"{commenter.Name} 评论了你的帖子: {comment.Content.Substring(0, Math.Min(comment.Content.Length, 20))}...",
                        Type = NotificationType.PostReply,
                        TargetId = comment.PostId,
                        Params = new PostReplyParams(commenter.Name, comment.Content[..Math.Min(comment.Content.Length, 20)])
                    });
                }
            }
            else
            {
                // 回复评论，通知被回复的人
                var parentComment = await commentRepo.GetByIdAsync(comment.ParentCommentId);
                if (parentComment != null && parentComment.UserId != comment.UserId)
                {
                    notificationQueue.Enqueue(new NotificationMessage
                    {
                        SchoolId = SchoolId,
                        UserId = parentComment.UserId,
                        Title = "你的评论收到了回复",
                        Content =
                            $"{commenter.Name} 回复了你: {comment.Content[..Math.Min(comment.Content.Length, 20)]}...",
                        Type = NotificationType.CommentReply,
                        TargetId = comment.PostId,
                        Params = new CommentReplyParams(commenter.Name, comment.Content[..Math.Min(comment.Content.Length, 20)])
                    });
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to enqueue notification for comment creation");
        }

        // 作者卡片使用校内成员 ID，与 comment.UserId 一致。
        comment.User = new UserModel { Id = comment.UserId, Name = user.Name, Avatar = user.Avatar };
        return MapToDto(comment);
    }

    public async Task<CommentDto> UpdateAsync(string id, CommentUpdateDto updateDto)
    {
        return await UpdateAsync(id, updateDto, false);
    }

    public async Task<CommentDto> UpdateAsync(string id, CommentUpdateDto updateDto, bool isAdmin)
    {
        var comment = await commentRepo.GetByIdAsync(id);
        if (comment == null) throw new ResourceAccessException(ErrorCode.CommentNotFound, "评论不存在");

        comment.Content = updateDto.Content.Trim();
        comment.Images = await ClaimImagesAsync(updateDto.UploadKey, NormalizeImages(updateDto.Images), comment.Images);
        comment.UpdatedAt = DateTime.UtcNow;
        var reviewRequired = !isAdmin && (features == null || (await features.GetAsync()).PostReviewRequired);
        comment.IsReview = !reviewRequired;
        comment.RequestReview = reviewRequired;

        await commentRepo.UpdateAsync(comment);
        await CompleteImagesAsync(updateDto.UploadKey, comment.Images);
        if (reviewQueue != null && reviewRequired)
        {
            await reviewQueue.EnqueueAsync(new ReviewMessage(comment.Id, ReviewType.Comment, SchoolId));
        }

        InvalidateCache(id, comment.PostId);
        return MapToDto(comment);
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(string id)
    {
        var comment = await commentRepo.GetByIdAsync(id);
        if (comment == null) throw new ResourceAccessException(ErrorCode.CommentNotFound, "评论不存在");

        await commentRepo.DeleteAsync(id);
        InvalidateCache(id, comment.PostId);
    }

    public async Task<CommentDto> UpdateReviewAsync(string id, bool isReview, string reviewerId)
    {
        var comment = await commentRepo.GetByIdAsync(id);
        if (comment == null) throw new ResourceAccessException(ErrorCode.CommentNotFound, "评论不存在");

        comment.ManualReview = true;
        comment.IsReview = isReview;
        comment.UpdatedAt = DateTime.UtcNow;
        comment.ReviewedOn = DateTime.UtcNow;
        comment.ReviewedBy = reviewerId;

        await commentRepo.UpdateAsync(comment);
        InvalidateCache(id, comment.PostId);
        return MapToDto(comment);
    }

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetLikesAsync(string userId, string commentId)
    {
        var comment = await commentRepo.GetReviewedByIdAsync(commentId);
        if (comment == null) throw new ResourceAccessException(ErrorCode.CommentNotFound, "评论不存在");

        return await likeManager.SetCommentLikeAsync(commentId, userId);
    }

    /// <inheritdoc/>
    public async Task<LikeToggleResult> SetDislikesAsync(string userId, string commentId)
    {
        var comment = await commentRepo.GetReviewedByIdAsync(commentId);
        if (comment == null) throw new ResourceAccessException(ErrorCode.CommentNotFound, "评论不存在");

        return await likeManager.SetCommentDislikeAsync(commentId, userId);
    }

    private void InvalidateCache(string id, string postId)
    {
        memoryCache.Remove(Keys.CommentMem(id));
        _ = distributedCache.RemoveAsync(Keys.CommentDist(id));
        InvalidateCommentListCache(postId);
    }

    private void InvalidateCommentListCache(string postId)
    {
        // 如果有针对贴子的评论列表缓存，在此清除
        memoryCache.Remove(Keys.PostComments(postId));
    }

    public static CommentDto MapToDto(CommentModel comment)
    {
        return new CommentDto
        {
            Id = comment.Id,
            Content = comment.Content,
            Images = comment.Images,
            Likes = comment.Likes,
            Dislikes = comment.Dislikes,
            IpLocation = comment.IpLocation,
            IsReview = comment.IsReview,
            AiReason = comment.AiReason,
            AiReviewedOn = comment.AiReviewedOn,
            ReviewedOn = comment.ReviewedOn,
            ReviewedBy = comment.ReviewedBy,
            CreatedAt = comment.CreatedAt,
            UpdatedAt = comment.UpdatedAt,
            UserId = comment.UserId,
            Author = comment.User != null!
                ? new UserSimpleDto
                {
                    Id = comment.User.Id,
                    Name = comment.User.Name,
                    Avatar = comment.User.Avatar
                }
                : null,
            PostId = comment.PostId,
            ParentCommentId = comment.ParentCommentId
        };
    }

    /// <summary>
    /// 合并上传密钥关联的文件并在写库前认领新增图片，返回最终图片列表。
    /// 不提交密钥的旧客户端按图片 URL 认领，同样不会被清理。
    /// </summary>
    private async Task<List<string>> ClaimImagesAsync(string? uploadKey, List<string> images, List<string> published)
    {
        if (uploadKeyService == null || (string.IsNullOrWhiteSpace(uploadKey) && images.Count == 0)) return images;

        var merged = images
            .Concat((await uploadKeyService.GetTrackedFilesAsync(uploadKey)).Except(images, StringComparer.Ordinal)
                .Take(Math.Max(0, MaxCommentImages - images.Count)))
            .ToList();
        await uploadKeyService.ClaimAsync(merged.Except(published, StringComparer.Ordinal));
        return merged;
    }

    private async Task CompleteImagesAsync(string? uploadKey, List<string> images)
    {
        if (uploadKeyService == null || (string.IsNullOrWhiteSpace(uploadKey) && images.Count == 0)) return;
        await uploadKeyService.CompleteAsync(uploadKey, images);
    }

    private static List<string> NormalizeImages(IEnumerable<string>? images)
    {
        return images?
            .Where(image => !string.IsNullOrWhiteSpace(image))
            .Select(image => image.Trim())
            .ToList() ?? [];
    }
}
