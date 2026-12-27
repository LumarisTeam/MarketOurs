using System.Text.Json;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Services.Background;
using Microsoft.EntityFrameworkCore;

namespace MarketOurs.DataAPI.Services;

/// <summary>成员对目标的最终态度。只保存终态，重复或乱序处理结果相同。</summary>
public sealed record ReactionPayload(TargetType Target, ActionType? State);

/// <summary>待生成站内信的内容；接收者须为本校成员。</summary>
public sealed record NotifyPayload(string MemberId, NotificationType Type, string Title, string Content, string? TargetId, NotificationParams? Params);

/// <summary>校内持久事件的类型、去重键与构造。调用方把事件加入业务写入所在的上下文，随同一事务提交。</summary>
public static class SchoolEvents
{
    public const string PostReview = "post.review_requested";
    public const string CommentReview = "comment.review_requested";
    public const string TeacherCommentReview = "teacher_comment.review_requested";
    public const string CommentPublished = "comment.published";
    public const string Reaction = "reaction.changed";
    public const string Notify = "notification.requested";
    public const string Push = "delivery.push";
    public const string Email = "delivery.email";
    public const string HotList = "hot_list.daily";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void AddReview(MarketContext context, string type, string targetId, string? memberId)
    {
        var id = Guid.NewGuid().ToString("N");
        context.SchoolEvents.Add(new SchoolEventModel { Id = id, Type = type, TargetId = targetId, MemberId = memberId, DedupKey = $"{type}:{targetId}:{id}" });
    }

    public static void Add(MarketContext context, string type, string targetId, string? memberId, string dedupKey, object? payload) =>
        context.SchoolEvents.Add(new SchoolEventModel
        {
            Type = type, TargetId = targetId, MemberId = memberId, DedupKey = dedupKey,
            Payload = payload == null ? null : JsonSerializer.Serialize(payload, Json)
        });

    /// <summary>
    /// 人工审核改变结果时通知作者一次，与状态变更同事务。重复提交相同结果不通知；通知只含内容标题与理由，不含审核员身份。
    /// 调用方须在同一事务内先锁定目标行再读取原状态。
    /// </summary>
    public static bool AddManualReview(MarketContext context, string authorId, string targetId, string entityType, string label, string name,
        bool wasApproved, DateTime? lastReviewed, bool approved, string? reason)
    {
        if (approved == wasApproved && (approved || lastReviewed != null)) return false;
        name = name.Length > 60 ? name[..60] : name;
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason?.Length > 300) reason = reason[..300];
        var text = approved ? $"您的{label}: {name} 已通过" : $"您的{label}: {name} {(wasApproved ? "已被撤回" : "未通过审核")}{(reason == null ? "" : "，理由：" + reason)}";
        Add(context, Notify, targetId, authorId, $"{Notify}:manual-review:{Guid.NewGuid():N}", new NotifyPayload(authorId, NotificationType.Review, "审核信息", text, targetId,
            new ReviewParams(entityType, name, approved, approved ? null : reason)));
        return true;
    }

    public static string? ReviewReason(bool approved, string? reason) =>
        approved || string.IsNullOrWhiteSpace(reason) ? null : reason.Trim() is { Length: > 300 } text ? text[..300] : reason.Trim();

    /// <summary>评论首次公开时通知被回复者。同一评论只产生一次，编辑后重新过审不再通知。</summary>
    public static async Task AddCommentPublishedAsync(MarketContext context, CommentModel comment, CancellationToken ct = default)
    {
        var recipient = comment.ParentCommentId == null
            ? await context.Posts.Where(p => p.Id == comment.PostId).Select(p => p.UserId).FirstOrDefaultAsync(ct)
            : await context.Commits.Where(c => c.Id == comment.ParentCommentId).Select(c => c.UserId).FirstOrDefaultAsync(ct);
        var key = $"{CommentPublished}:{comment.Id}";
        if (recipient == null || recipient == comment.UserId || await context.SchoolEvents.AnyAsync(e => e.DedupKey == key, ct)) return;
        Add(context, CommentPublished, comment.Id, recipient, key, null);
    }
}

public interface ISchoolOutbox
{
    /// <summary>保存成员对目标的最新态度。同一成员同一目标只占一行，后来的变更覆盖未处理的旧值。</summary>
    Task RecordReactionAsync(LikeMessage message);
}

public sealed class SchoolOutbox(IDbContextFactory<MarketContext> factory) : ISchoolOutbox
{
    public async Task RecordReactionAsync(LikeMessage message)
    {
        ActionType? state = message.Action is ActionType.Like or ActionType.Dislike ? message.Action : null;
        var payload = JsonSerializer.Serialize(new ReactionPayload(message.Target, state), SchoolEvents.Json);
        var key = $"{SchoolEvents.Reaction}:{message.Target}:{message.TargetId}:{message.UserId}";
        for (var attempt = 0; ; attempt++)
        {
            await using var context = await factory.CreateDbContextAsync();
            try
            {
                var existing = await context.SchoolEvents.SingleOrDefaultAsync(e => e.DedupKey == key);
                if (existing == null)
                    context.SchoolEvents.Add(new SchoolEventModel
                    {
                        Type = SchoolEvents.Reaction, TargetId = message.TargetId, MemberId = message.UserId, DedupKey = key, Payload = payload
                    });
                else
                {
                    (existing.Payload, existing.Status, existing.Attempts, existing.Error) = (payload, SchoolEventStatus.Pending, 0, null);
                    (existing.NextAttemptAt, existing.LeaseUntil, existing.ProcessedAt) = (null, null, null);
                    existing.CreatedAt = DateTime.UtcNow;
                    existing.Version++;
                }

                await context.SaveChangesAsync();
                return;
            }
            // 与消费者或另一请求竞争同一行：重新读取后以最新态度覆盖。
            catch (DbUpdateException) when (attempt < 4) { }
        }
    }
}
