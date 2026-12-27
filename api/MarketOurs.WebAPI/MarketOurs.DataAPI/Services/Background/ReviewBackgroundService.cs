using MarketOurs.Data.DataModels;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services;
using MarketOurs.DataAPI.Services.Accounts;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MarketOurs.DataAPI.Services.Background;

public class ReviewBackgroundService(
    ReviewMessageQueue queue,
    IServiceScopeFactory scopeFactory,
    NotificationMessageQueue notificationQueue,
    IMemoryCache memoryCache,
    IDistributedCache distributedCache,
    ILogger<ReviewBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("ReviewBackgroundService is starting.");

        await foreach (var message in queue.DequeueAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateSchoolScope(message.SchoolId);
                var reviewService = scope.ServiceProvider.GetRequiredService<IReviewService>();

                string messageStr;
                string userId;
                string targetId;
                string notificationTargetId;
                string? relatedPostId = null;
                string entityLabel;
                string entityType;
                string name;

                switch (message.Type)
                {
                    case ReviewType.Post:
                    {
                        var postRepo = scope.ServiceProvider.GetRequiredService<IPostRepo>();
                        var post = await postRepo.GetByIdAsync(message.TargetId);
                        if (post == null)
                        {
                            logger.LogWarning("Post {TargetId} not found when processing review queue", message.TargetId);
                            continue;
                        }

                        messageStr = $"title: {post.Title}, content: {post.Content}";
                        userId = post.UserId;
                        targetId = post.Id;
                        notificationTargetId = post.Id;
                        relatedPostId = post.Id;
                        entityLabel = "帖子";
                        entityType = "post";
                        name = post.Title;
                        break;
                    }
                    case ReviewType.Comment:
                    {
                        var commentRepo = scope.ServiceProvider.GetRequiredService<ICommentRepo>();
                        var comment = await commentRepo.GetByIdAsync(message.TargetId);
                        if (comment == null)
                        {
                            logger.LogWarning("Comment {TargetId} not found when processing review queue", message.TargetId);
                            continue;
                        }

                        messageStr = $"content: {comment.Content}";
                        userId = comment.UserId;
                        targetId = comment.Id;
                        notificationTargetId = comment.PostId;
                        relatedPostId = comment.PostId;
                        entityLabel = "评论";
                        entityType = "comment";
                        name = comment.Content;
                        break;
                    }
                    case ReviewType.TeacherComment:
                    {
                        if (scope.ServiceProvider.GetService<ISchoolFeatureReader>() is { } features &&
                            !(await features.GetAsync()).TeacherReviews)
                        {
                            logger.LogInformation("Teacher reviews are disabled for school {SchoolId}; message skipped", message.SchoolId);
                            continue;
                        }

                        var teacherCommentRepo = scope.ServiceProvider.GetRequiredService<ITeacherCommentRepo>();
                        var teacherComment = await teacherCommentRepo.GetByKeyAsync(message.TargetId);
                        if (teacherComment == null)
                        {
                            logger.LogWarning(
                                "Teacher comment {TargetId} not found when processing review queue",
                                message.TargetId);
                            continue;
                        }

                        messageStr =
                            $"teacher: {teacherComment.TeacherName}, course: {teacherComment.CourseName}, star: {teacherComment.Star}, comment: {teacherComment.Comment}";
                        userId = teacherComment.UserId;
                        targetId = teacherComment.Key;
                        notificationTargetId = teacherComment.Key;
                        entityLabel = "教师评价";
                        entityType = "teacherComment";
                        name = $"{teacherComment.TeacherName} / {teacherComment.CourseName}";
                        break;
                    }
                    default:
                        logger.LogWarning("Unsupported review type {ReviewType}", message.Type);
                        continue;
                }

                var reviewResult = await reviewService.Review(messageStr);
                var isApproved = string.IsNullOrWhiteSpace(reviewResult);

                if (message.Type == ReviewType.Post)
                {
                    var postRepo = scope.ServiceProvider.GetRequiredService<IPostRepo>();
                    await postRepo.SetReviewStatusAsync(message.TargetId, isApproved, isApproved ? null : reviewResult);
                    InvalidatePostCaches(SchoolKeys.For(message.SchoolId), targetId);

                    // 审核不通过时不物理删除图片：post.Images 是用户提交的 URL，不能证明归属，
                    // 可能指向他人的附件。未发布的临时上传由 UploadKeyCleanupService 清理。
                }
                else if (message.Type == ReviewType.Comment)
                {
                    var commentRepo = scope.ServiceProvider.GetRequiredService<ICommentRepo>();
                    await commentRepo.SetReviewStatusAsync(message.TargetId, isApproved, isApproved ? null : reviewResult);
                    InvalidateCommentCaches(SchoolKeys.For(message.SchoolId), targetId, relatedPostId!);
                }
                else
                {
                    var teacherCommentRepo = scope.ServiceProvider.GetRequiredService<ITeacherCommentRepo>();
                    await teacherCommentRepo.SetReviewStatusAsync(
                        message.TargetId,
                        isApproved,
                        isApproved ? null : reviewResult);
                }

                notificationQueue.Enqueue(new NotificationMessage()
                {
                    SchoolId = message.SchoolId,
                    UserId = userId,
                    Type = NotificationType.Review,
                    Content = isApproved ? $"您的{entityLabel}: {name} 已通过" : reviewResult,
                    TargetId = notificationTargetId,
                    Title = "审核信息",
                    Params = new ReviewParams(
                        entityType,
                        name,
                        isApproved,
                        isApproved ? null : reviewResult)
                });

                logger.LogInformation(
                    "Finished reviewing {ReviewType} {TargetId}, approved: {IsApproved}",
                    message.Type,
                    message.TargetId,
                    isApproved);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error occurred while reviewing message {@Message}", message);
            }
        }

        logger.LogInformation("ReviewBackgroundService is stopping.");
    }

    private void InvalidatePostCaches(SchoolKeys keys, string postId)
    {
        memoryCache.Remove(keys.PostMem(postId));
        _ = distributedCache.RemoveAsync(keys.PostDist(postId));

        foreach (var i in SchoolKeys.HotSizes)
        {
            memoryCache.Remove(keys.HotPostsMem(i));
            _ = distributedCache.RemoveAsync(keys.HotPostsDist(i));
        }
    }

    private void InvalidateCommentCaches(SchoolKeys keys, string commentId, string postId)
    {
        memoryCache.Remove(keys.CommentMem(commentId));
        _ = distributedCache.RemoveAsync(keys.CommentDist(commentId));
        memoryCache.Remove(keys.PostComments(postId));
    }
}
