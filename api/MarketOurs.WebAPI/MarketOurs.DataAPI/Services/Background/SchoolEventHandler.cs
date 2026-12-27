using System.Text.Json;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services.Accounts;
using MarketOurs.DataAPI.Services.Schools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MarketOurs.DataAPI.Services.Background;

/// <summary>归属或类型异常，隔离等待人工处理，不重试也不归入其他学校。</summary>
public sealed class SchoolEventQuarantinedException(string reason) : Exception(reason);

/// <summary>租约已被其他实例取得或事件已更新，本次结果作废。</summary>
public sealed class SchoolEventLeaseLostException() : Exception("event lease lost");

/// <summary>私有学校推送使用的通用文案与跳转信息。</summary>
public static class PushText
{
    public const string Title = "MarketOurs";
    public const string Body = "你有一条新消息，打开应用查看";
    public static string DeepLink(string slug, NotificationType type, string? targetId) =>
        targetId != null && type is (NotificationType.HotList or NotificationType.PostReply or NotificationType.CommentReply)
            ? $"/s/{slug}/post/{targetId}" : $"/s/{slug}/notifications";
}

/// <summary>
/// 在已绑定学校的作用域内处理一个事件。业务结果与事件完成状态同事务提交，提交时再次核对学校仍在运营；
/// 每一步都重新核对归属、成员状态、可见性与功能开关，不采信入队时的状态。
/// </summary>
public sealed class SchoolEventHandler(
    IDbContextFactory<MarketContext> factory,
    ISchoolEventStore store,
    ISchoolDirectory directory,
    IReviewService review,
    IPostRepo postRepo,
    IPushService push,
    IEmailService email,
    ISessionService sessions,
    IMemoryCache memoryCache,
    IDistributedCache distributedCache,
    IEnumerable<IConnectionMultiplexer> redisConnections,
    ILogger<SchoolEventHandler> logger)
{
    private const int PageSize = 500;

    public Task HandleAsync(ClaimedEvent item, CancellationToken ct) => item.Type switch
    {
        SchoolEvents.PostReview => ReviewPostAsync(item, ct),
        SchoolEvents.CommentReview => ReviewCommentAsync(item, ct),
        SchoolEvents.TeacherCommentReview => ReviewTeacherCommentAsync(item, ct),
        SchoolEvents.CommentPublished => CommentPublishedAsync(item, ct),
        SchoolEvents.Reaction => ReactionAsync(item, ct),
        SchoolEvents.Notify => NotifyAsync(item, ct),
        SchoolEvents.HotList => HotListAsync(item, ct),
        SchoolEvents.Push => DeliverAsync(item, SendPushAsync, ct),
        SchoolEvents.Email => DeliverAsync(item, SendEmailAsync, ct),
        _ => throw new SchoolEventQuarantinedException("unknown-type")
    };

    private async Task<SchoolDirectoryEntry> SchoolAsync(ClaimedEvent item, CancellationToken ct) =>
        await directory.FindByIdAsync(item.SchoolId, ct) ?? throw new SchoolEventQuarantinedException("unknown-school");

    private static T Read<T>(ClaimedEvent item) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(item.Payload ?? "", SchoolEvents.Json) ?? throw new SchoolEventQuarantinedException("empty-payload");
        }
        catch (JsonException)
        {
            throw new SchoolEventQuarantinedException("invalid-payload");
        }
    }

    /// <summary>把事件标为完成并加入当前上下文；租约凭证不符时整个事务失败。</summary>
    private static async Task CompleteAsync(MarketContext context, ClaimedEvent item, string? note, CancellationToken ct)
    {
        var entity = await context.SchoolEvents.AsTracking().SingleOrDefaultAsync(e => e.Id == item.Id, ct);
        if (entity == null || entity.Version != item.Version || entity.Status != SchoolEventStatus.Processing) throw new SchoolEventLeaseLostException();
        (entity.Status, entity.ProcessedAt, entity.LeaseUntil, entity.Error) = (SchoolEventStatus.Delivered, DateTime.UtcNow, null, note);
        entity.Version++;
    }

    private async Task SkipAsync(ClaimedEvent item, string note, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        await CompleteAsync(context, item, note, ct);
        await context.SaveChangesAsync(ct);
    }

    /// <summary>目标不存在时区分“已删除”和“属于他校”：后者隔离。</summary>
    private async Task MissingAsync(ClaimedEvent item, string targetType, CancellationToken ct)
    {
        if (await store.IsForeignTargetAsync(item.SchoolId, targetType, item.TargetId, ct)) throw new SchoolEventQuarantinedException("foreign-target");
        await SkipAsync(item, "target-missing", ct);
    }

    private static Task<bool> IsActiveMemberAsync(MarketContext context, string memberId, CancellationToken ct) =>
        context.SchoolMembers.AnyAsync(m => m.Id == memberId && m.Status == SchoolMemberStatus.Active && m.Account!.IsActive, ct);

    #region 审核

    private async Task ReviewPostAsync(ClaimedEvent item, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var post = await context.Posts.AsNoTracking().SingleOrDefaultAsync(p => p.Id == item.TargetId, ct);
        if (post == null) { await MissingAsync(item, "Post", ct); return; }
        if (post.IsReview || post.ReviewedOn != null || await IsSupersededAsync(context, item, ct)) { await SkipAsync(item, "superseded", ct); return; }
        if (!await IsActiveMemberAsync(context, post.UserId, ct)) { await SkipAsync(item, "author-inactive", ct); return; }

        var reason = await review.Review($"title: {post.Title}, content: {post.Content}");
        var approved = string.IsNullOrWhiteSpace(reason);
        var now = DateTime.UtcNow;
        await using var write = await context.BeginGuardedWriteAsync(ct);
        // 审核期间内容被修改或已由人工处理时，本次结论作废。
        var applied = await context.Posts.Where(p => p.Id == post.Id && p.UpdatedAt == post.UpdatedAt && !p.IsReview && p.ReviewedOn == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsReview, approved).SetProperty(p => p.AiReason, approved ? null : Short(reason))
                .SetProperty(p => p.AiReviewedOn, now), ct);
        if (applied == 1) AddReviewNotice(context, post.UserId, post.Id, item.Id, "post", "帖子", post.Title, approved, reason);
        await CompleteAsync(context, item, applied == 1 ? null : "superseded", ct);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        var keys = SchoolKeys.For(item.SchoolId);
        await InvalidateAsync([keys.PostMem(post.Id), .. SchoolKeys.HotSizes.Select(keys.HotPostsMem)], [keys.PostDist(post.Id), .. SchoolKeys.HotSizes.Select(keys.HotPostsDist)]);
    }

    private async Task ReviewCommentAsync(ClaimedEvent item, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var comment = await context.Commits.AsNoTracking().SingleOrDefaultAsync(c => c.Id == item.TargetId, ct);
        if (comment == null) { await MissingAsync(item, "Comment", ct); return; }
        if (comment.IsReview || comment.ReviewedOn != null || await IsSupersededAsync(context, item, ct)) { await SkipAsync(item, "superseded", ct); return; }
        if (!await IsActiveMemberAsync(context, comment.UserId, ct)) { await SkipAsync(item, "author-inactive", ct); return; }

        var reason = await review.Review($"content: {comment.Content}");
        var approved = string.IsNullOrWhiteSpace(reason);
        var now = DateTime.UtcNow;
        await using var write = await context.BeginGuardedWriteAsync(ct);
        var applied = await context.Commits.Where(c => c.Id == comment.Id && c.UpdatedAt == comment.UpdatedAt && !c.IsReview && c.ReviewedOn == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsReview, approved).SetProperty(c => c.AiReason, approved ? null : Short(reason))
                .SetProperty(c => c.AiReviewedOn, now), ct);
        if (applied == 1)
        {
            AddReviewNotice(context, comment.UserId, comment.PostId, item.Id, "comment", "评论", comment.Content, approved, reason);
            if (approved) await SchoolEvents.AddCommentPublishedAsync(context, comment, ct);
        }

        await CompleteAsync(context, item, applied == 1 ? null : "superseded", ct);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
        var keys = SchoolKeys.For(item.SchoolId);
        await InvalidateAsync([keys.CommentMem(comment.Id), keys.PostComments(comment.PostId)], [keys.CommentDist(comment.Id)]);
    }

    private async Task ReviewTeacherCommentAsync(ClaimedEvent item, CancellationToken ct)
    {
        if (!(await SchoolAsync(item, ct)).Features.TeacherReviews) { await SkipAsync(item, "feature-disabled", ct); return; }
        await using var context = await factory.CreateDbContextAsync(ct);
        var comment = await context.TeacherComments.AsNoTracking().SingleOrDefaultAsync(c => c.Key == item.TargetId, ct);
        if (comment == null) { await MissingAsync(item, "TeacherComment", ct); return; }
        if (comment.IsReview || comment.ReviewedOn != null || await IsSupersededAsync(context, item, ct)) { await SkipAsync(item, "superseded", ct); return; }
        if (!await IsActiveMemberAsync(context, comment.UserId, ct)) { await SkipAsync(item, "author-inactive", ct); return; }

        var reason = await review.Review($"teacher: {comment.TeacherName}, course: {comment.CourseName}, star: {comment.Star}, comment: {comment.Comment}");
        var approved = string.IsNullOrWhiteSpace(reason);
        var now = DateTime.UtcNow;
        await using var write = await context.BeginGuardedWriteAsync(ct);
        var applied = await context.TeacherComments.Where(c => c.Key == comment.Key && !c.IsReview && c.ReviewedOn == null &&
                c.TeacherName == comment.TeacherName && c.CourseName == comment.CourseName && c.Comment == comment.Comment && c.Star == comment.Star)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsReview, approved).SetProperty(c => c.AiReason, approved ? null : Short(reason))
                .SetProperty(c => c.AiReviewedOn, now), ct);
        if (applied == 1)
            AddReviewNotice(context, comment.UserId, comment.Key, item.Id, "teacherComment", "教师评价", $"{comment.TeacherName} / {comment.CourseName}", approved, reason);
        await CompleteAsync(context, item, applied == 1 ? null : "superseded", ct);
        await context.SaveChangesAsync(ct);
        await write!.CommitAsync(ct);
    }

    /// <summary>同一目标存在更新的待审事件时，由最新的一次负责。</summary>
    private static Task<bool> IsSupersededAsync(MarketContext context, ClaimedEvent item, CancellationToken ct) =>
        context.SchoolEvents.AnyAsync(e => e.Type == item.Type && e.TargetId == item.TargetId && e.CreatedAt > item.CreatedAt, ct);

    private static void AddReviewNotice(MarketContext context, string memberId, string targetId, string eventId, string entityType, string label,
        string name, bool approved, string reason)
    {
        name = name.Length > 60 ? name[..60] : name;
        SchoolEvents.Add(context, SchoolEvents.Notify, targetId, memberId, $"{SchoolEvents.Notify}:review:{eventId}", new NotifyPayload(memberId, NotificationType.Review,
            "审核信息", approved ? $"您的{label}: {name} 已通过" : Short(reason), targetId, new ReviewParams(entityType, name, approved, approved ? null : Short(reason))));
    }

    private static string Short(string value) => value.Length > 500 ? value[..500] : value;

    private async Task InvalidateAsync(string[] local, string[] shared)
    {
        foreach (var key in local) memoryCache.Remove(key);
        try
        {
            await Task.WhenAll(shared.Select(k => distributedCache.RemoveAsync(k)));
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            logger.LogWarning("Shared cache could not be invalidated ({ErrorType}); readers revalidate against the database", ex.GetType().Name);
        }
    }

    #endregion

    #region 互动

    private async Task ReactionAsync(ClaimedEvent item, CancellationToken ct)
    {
        var payload = Read<ReactionPayload>(item);
        var memberId = item.MemberId ?? throw new SchoolEventQuarantinedException("missing-member");
        var isPost = payload.Target == TargetType.Post;
        await using var context = await factory.CreateDbContextAsync(ct);
        if (!(isPost ? await context.Posts.AnyAsync(p => p.Id == item.TargetId, ct) : await context.Commits.AnyAsync(c => c.Id == item.TargetId, ct)))
        {
            await MissingAsync(item, isPost ? "Post" : "Comment", ct);
            return;
        }

        if (!await context.SchoolMembers.AnyAsync(m => m.Id == memberId, ct))
        {
            if (await store.IsForeignTargetAsync(item.SchoolId, "Member", memberId, ct)) throw new SchoolEventQuarantinedException("foreign-member");
            await SkipAsync(item, "member-missing", ct);
            return;
        }

        await using (var write = await context.BeginGuardedWriteAsync(ct))
        {
            // 成员互动在请求时已授权；此后被冻结或离校不再新增互动，撤销仍然执行。
            var state = payload.State != null && !await IsActiveMemberAsync(context, memberId, ct) ? null : payload.State;
            var (id, like, dislike) = (item.TargetId, state == ActionType.Like, state == ActionType.Dislike);
            if (isPost)
            {
                var liked = await context.PostLikes.AnyAsync(l => l.PostId == id && l.MemberId == memberId, ct);
                var disliked = await context.PostDislikes.AnyAsync(l => l.PostId == id && l.MemberId == memberId, ct);
                if (like && !liked) context.PostLikes.Add(new PostLikeModel { PostId = id, MemberId = memberId });
                if (dislike && !disliked) context.PostDislikes.Add(new PostDislikeModel { PostId = id, MemberId = memberId });
                if (!like && liked) await context.PostLikes.Where(l => l.PostId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
                if (!dislike && disliked) await context.PostDislikes.Where(l => l.PostId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
                var (up, down) = (Delta(liked, like), Delta(disliked, dislike));
                if (up != 0 || down != 0)
                    await context.Posts.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Likes, p => p.Likes + up).SetProperty(p => p.Dislikes, p => p.Dislikes + down), ct);
            }
            else
            {
                var liked = await context.CommentLikes.AnyAsync(l => l.CommentId == id && l.MemberId == memberId, ct);
                var disliked = await context.CommentDislikes.AnyAsync(l => l.CommentId == id && l.MemberId == memberId, ct);
                if (like && !liked) context.CommentLikes.Add(new CommentLikeModel { CommentId = id, MemberId = memberId });
                if (dislike && !disliked) context.CommentDislikes.Add(new CommentDislikeModel { CommentId = id, MemberId = memberId });
                if (!like && liked) await context.CommentLikes.Where(l => l.CommentId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
                if (!dislike && disliked) await context.CommentDislikes.Where(l => l.CommentId == id && l.MemberId == memberId).ExecuteDeleteAsync(ct);
                var (up, down) = (Delta(liked, like), Delta(disliked, dislike));
                if (up != 0 || down != 0)
                    await context.Commits.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.Likes, c => c.Likes + up).SetProperty(c => c.Dislikes, c => c.Dislikes + down), ct);
            }

            await CompleteAsync(context, item, null, ct);
            await context.SaveChangesAsync(ct);
            await write!.CommitAsync(ct);

            if (redisConnections.FirstOrDefault() is { } redis)
                try
                {
                    var (db, keys) = (redis.GetDatabase(), SchoolKeys.For(item.SchoolId));
                    await LikeManager.ApplyMembershipAsync(db, isPost ? keys.PostLikes(id) : keys.CommentLikes(id), memberId, like);
                    await LikeManager.ApplyMembershipAsync(db, isPost ? keys.PostDislikes(id) : keys.CommentDislikes(id), memberId, dislike);
                }
                catch (Exception ex) when (ex is RedisException or TimeoutException)
                {
                    logger.LogWarning("Reaction cache could not be reconciled ({ErrorType})", ex.GetType().Name);
                }
        }

        static int Delta(bool before, bool after) => (after ? 1 : 0) - (before ? 1 : 0);
    }

    #endregion

    #region 通知

    private async Task CommentPublishedAsync(ClaimedEvent item, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var comment = await context.Commits.AsNoTracking().Include(c => c.Member).SingleOrDefaultAsync(c => c.Id == item.TargetId, ct);
        if (comment == null) { await MissingAsync(item, "Comment", ct); return; }
        var recipient = item.MemberId ?? throw new SchoolEventQuarantinedException("missing-member");
        // 入队后被撤审、帖子下架或双方已屏蔽：不再通知。
        if (!comment.IsReview || !await context.Posts.AnyAsync(p => p.Id == comment.PostId && p.IsReview, ct) ||
            await context.MemberBlocks.AnyAsync(b => (b.FromMemberId == recipient && b.ToMemberId == comment.UserId) || (b.FromMemberId == comment.UserId && b.ToMemberId == recipient), ct))
        {
            await SkipAsync(item, "not-visible", ct);
            return;
        }

        var snippet = comment.Content.Length > 20 ? comment.Content[..20] : comment.Content;
        var payload = comment.ParentCommentId == null
            ? new NotifyPayload(recipient, NotificationType.PostReply, "你的帖子收到了新评论", $"{comment.Member.Name} 评论了你的帖子: {snippet}...", comment.PostId, new PostReplyParams(comment.Member.Name, snippet))
            : new NotifyPayload(recipient, NotificationType.CommentReply, "你的评论收到了回复", $"{comment.Member.Name} 回复了你: {snippet}...", comment.PostId, new CommentReplyParams(comment.Member.Name, snippet));
        await CreateNotificationsAsync(context, item, [payload], ct);
    }

    private async Task NotifyAsync(ClaimedEvent item, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        await CreateNotificationsAsync(context, item, [Read<NotifyPayload>(item)], ct);
    }

    private async Task CreateNotificationsAsync(MarketContext context, ClaimedEvent item, IReadOnlyList<NotifyPayload> payloads, CancellationToken ct)
    {
        foreach (var payload in payloads)
            if (!await context.SchoolMembers.AnyAsync(m => m.Id == payload.MemberId, ct) && await store.IsForeignTargetAsync(item.SchoolId, "Member", payload.MemberId, ct))
                throw new SchoolEventQuarantinedException("foreign-member");
        await AddNotificationsAsync(context, payloads.ToDictionary(p => p.MemberId, p => (Id: item.Id, Payload: p)), ct);
        await CompleteAsync(context, item, null, ct);
        await context.SaveChangesAsync(ct);
    }

    /// <summary>为仍有效且未关闭该类提醒的成员建立站内信，并为其有效设备与邮箱各排一次投递。站内信 ID 确定，重复处理不会重复建立。</summary>
    private static async Task AddNotificationsAsync(MarketContext context, IReadOnlyDictionary<string, (string Id, NotifyPayload Payload)> items, CancellationToken ct)
    {
        var ids = items.Keys.ToList();
        var members = await context.SchoolMembers.AsNoTracking()
            .Where(m => ids.Contains(m.Id) && m.Status == SchoolMemberStatus.Active && m.Account!.IsActive)
            .Select(m => new { m.Id, m.PushSettings, HasEmail = m.Account!.IsEmailVerified && m.Account.Email != "" }).ToListAsync(ct);
        var notificationIds = items.Values.Select(i => i.Id).ToList();
        var existing = (await context.Notifications.Where(n => notificationIds.Contains(n.Id)).Select(n => n.Id).ToListAsync(ct)).ToHashSet();
        var devices = (await context.DeviceBindings.AsNoTracking().Where(d => ids.Contains(d.MemberId)).Select(d => new { d.Id, d.MemberId }).ToListAsync(ct)).ToLookup(d => d.MemberId, d => d.Id);
        foreach (var member in members)
        {
            var (id, payload) = items[member.Id];
            var settings = SchoolCommunityService.ParseSettings(member.PushSettings);
            if (existing.Contains(id) || !IsEnabled(settings, payload.Type)) continue;
            context.Notifications.Add(new NotificationModel
            {
                Id = id, UserId = member.Id, Title = payload.Title, Content = payload.Content, Type = payload.Type, TargetId = payload.TargetId,
                CreatedAt = DateTime.UtcNow, Params = payload.Params == null ? null : JsonSerializer.Serialize(payload.Params)
            });
            foreach (var device in devices[member.Id]) SchoolEvents.Add(context, SchoolEvents.Push, id, member.Id, $"{SchoolEvents.Push}:{id}:{device}", new DeviceRef(device));
            if (settings.EnableEmailNotifications && member.HasEmail) SchoolEvents.Add(context, SchoolEvents.Email, id, member.Id, $"{SchoolEvents.Email}:{id}", null);
        }
    }

    private static bool IsEnabled(PushSettingsDto settings, NotificationType type) => type switch
    {
        NotificationType.HotList => settings.EnableHotListPush,
        NotificationType.CommentReply or NotificationType.PostReply => settings.EnableCommentReplyPush,
        _ => true
    };

    private sealed record DeviceRef(string Id);

    private sealed record HotListState(string Date, List<HotListPost>? Posts, string? Cursor);

    /// <summary>逐校、逐页生成当日热榜通知。游标与该页的通知同事务保存，中断后从下一页继续。</summary>
    private async Task HotListAsync(ClaimedEvent item, CancellationToken ct)
    {
        var state = Read<HotListState>(item);
        if (!(await SchoolAsync(item, ct)).Features.HotList) { await SkipAsync(item, "feature-disabled", ct); return; }
        if (state.Posts == null)
        {
            var hot = await postRepo.GetHotAsync(3);
            if (hot.Count == 0) { await SkipAsync(item, "no-posts", ct); return; }
            state = state with { Posts = hot.Select((p, i) => new HotListPost(p.Id, $"{i + 1}. {p.Title}")).ToList() };
        }

        const string header = "来看看大家都在聊什么：";
        var content = header + string.Concat(state.Posts.Select(p => "\n" + p.Title));
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            await using var context = await factory.CreateDbContextAsync(ct);
            var cursor = state.Cursor ?? "";
            var page = await context.SchoolMembers.Where(m => m.Status == SchoolMemberStatus.Active && m.Account!.IsActive && string.Compare(m.Id, cursor) > 0)
                .OrderBy(m => m.Id).Select(m => m.Id).Take(PageSize).ToListAsync(ct);
            if (page.Count > 0)
                await AddNotificationsAsync(context, page.ToDictionary(id => id, id => ($"hot-{state.Date}-{Digest(item.SchoolId + ":" + id)}",
                    new NotifyPayload(id, NotificationType.HotList, "🔥 今日校园热榜", content, state.Posts[0].Id, new HotListParams(header, state.Posts)))), ct);
            var entity = await context.SchoolEvents.AsTracking().SingleOrDefaultAsync(e => e.Id == item.Id, ct);
            if (entity == null || entity.Version != item.Version || entity.Status != SchoolEventStatus.Processing) throw new SchoolEventLeaseLostException();
            entity.Version++;
            if (page.Count < PageSize) (entity.Status, entity.ProcessedAt, entity.LeaseUntil) = (SchoolEventStatus.Delivered, DateTime.UtcNow, null);
            else
            {
                state = state with { Cursor = page[^1] };
                entity.Payload = JsonSerializer.Serialize(state, SchoolEvents.Json);
                entity.LeaseUntil = DateTime.UtcNow.AddMinutes(2);
            }

            await context.SaveChangesAsync(ct);
            if (page.Count < PageSize) return;
            item = item with { Version = entity.Version };
        }
    }

    private static string Digest(string value) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)))[..32];

    #endregion

    #region 外发

    private sealed record Delivery(NotificationModel Notification, SchoolDirectoryEntry School, SchoolMemberModel Member);

    /// <summary>
    /// 外发分两步：先在受学校守卫的事务内重新授权并记录交接时间，再调用外部服务。
    /// 停校提交后第一步必然失败；交接后结果不明的事件不会重发，避免重复投递。
    /// </summary>
    private async Task DeliverAsync(ClaimedEvent item, Func<ClaimedEvent, Delivery, CancellationToken, Task<Func<Task>?>> prepare, CancellationToken ct)
    {
        if (item.HandedOff)
        {
            await store.FinishAsync(item, SchoolEventStatus.Failed, "handoff-outcome-unknown", ct);
            return;
        }

        Func<Task>? send;
        await using (var context = await factory.CreateDbContextAsync(ct))
        {
            var notification = await context.Notifications.AsNoTracking().SingleOrDefaultAsync(n => n.Id == item.TargetId && n.UserId == item.MemberId, ct);
            if (notification == null) { await SkipAsync(item, "target-missing", ct); return; }
            var member = await context.SchoolMembers.AsNoTracking().Include(m => m.Account)
                .SingleOrDefaultAsync(m => m.Id == item.MemberId && m.Status == SchoolMemberStatus.Active && m.Account!.IsActive, ct);
            if (member == null) { await SkipAsync(item, "member-inactive", ct); return; }
            var school = await SchoolAsync(item, ct);
            if (!IsEnabled(SchoolCommunityService.ParseSettings(member.PushSettings), notification.Type) ||
                (notification.Type == NotificationType.HotList && !school.Features.HotList)) { await SkipAsync(item, "unsubscribed", ct); return; }
            if (notification.Type is (NotificationType.HotList or NotificationType.PostReply or NotificationType.CommentReply) &&
                !await context.Posts.AnyAsync(p => p.Id == notification.TargetId && p.IsReview, ct)) { await SkipAsync(item, "not-visible", ct); return; }
            send = await prepare(item, new Delivery(notification, school, member), ct);
            if (send == null) { await SkipAsync(item, "recipient-unavailable", ct); return; }

            var entity = await context.SchoolEvents.AsTracking().SingleOrDefaultAsync(e => e.Id == item.Id, ct);
            if (entity == null || entity.Version != item.Version || entity.Status != SchoolEventStatus.Processing) throw new SchoolEventLeaseLostException();
            entity.HandedOffAt = DateTime.UtcNow;
            entity.Version++;
            await context.SaveChangesAsync(ct);
            item = item with { Version = entity.Version };
        }

        try
        {
            await send();
        }
        catch (PushSendException ex) when (ex.IsTokenInvalid)
        {
            await using var context = await factory.CreateDbContextAsync(CancellationToken.None);
            await context.DeviceBindings.Where(d => d.Id == Read<DeviceRef>(item).Id).ExecuteDeleteAsync(CancellationToken.None);
            await store.FinishAsync(item, SchoolEventStatus.Delivered, "token-invalid", CancellationToken.None);
            return;
        }
        catch (PushSendException ex) when (!ex.OutcomeUnknown)
        {
            throw new SchoolDeliveryFailedException(item, ex);
        }
        catch (EmailRejectedException ex)
        {
            throw new SchoolDeliveryFailedException(item, ex);
        }
        catch (Exception ex)
        {
            // 对方可能已经接收：保留交接时间并终结，自动重试与平台重排都不会再次发送。
            logger.LogWarning("Delivery outcome is unknown for event {EventId} ({Type}): {ErrorType}", item.Id, item.Type, ex.GetType().Name);
            await store.FinishAsync(item, SchoolEventStatus.Failed, "handoff-outcome-unknown", CancellationToken.None);
            return;
        }

        await store.FinishAsync(item, SchoolEventStatus.Delivered, null, CancellationToken.None);
    }

    private async Task<Func<Task>?> SendPushAsync(ClaimedEvent item, Delivery d, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var deviceId = Read<DeviceRef>(item).Id;
        var device = await context.DeviceBindings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == deviceId && x.MemberId == item.MemberId, ct);
        if (device == null) return null;
        // 设备只代表绑定时的那次会话：登出、改密、换校、撤权或恢复运营后都须重新绑定。会话无法确认时稍后重试。
        if (!await sessions.IsActiveAsync(device.SessionId, device.AccountId, ct))
        {
            // 停校同样会使会话失效：先核对学校仍在运营，停校后不改动任何校内数据。
            await using var write = await context.BeginGuardedWriteAsync(ct);
            await context.DeviceBindings.Where(x => x.Id == deviceId).ExecuteDeleteAsync(ct);
            await write!.CommitAsync(ct);
            return null;
        }

        var (n, school) = (d.Notification, d.School);
        // 仅公开学校的公开内容可带正文；审核结果、处理结果和私有学校的一切内容都只提示打开应用。
        var open = school.ReadPolicy == SchoolReadPolicy.Public && n.Type is (NotificationType.HotList or NotificationType.PostReply or NotificationType.CommentReply);
        var data = new Dictionary<string, string>
        {
            ["type"] = n.Type.ToString(), ["targetId"] = n.TargetId ?? "", ["schoolSlug"] = school.Slug, ["notificationId"] = n.Id,
            ["deepLink"] = PushText.DeepLink(school.Slug, n.Type, n.TargetId), ["params"] = open ? n.Params ?? "{}" : "{}"
        };
        return () => push.SendPushNotificationAsync(new PushSendRequest
        {
            Provider = device.Provider, PushToken = device.Token, Title = open ? n.Title : PushText.Title, Body = open ? n.Content : PushText.Body, Data = data
        });
    }

    private Task<Func<Task>?> SendEmailAsync(ClaimedEvent item, Delivery d, CancellationToken ct)
    {
        var account = d.Member.Account!;
        if (!account.IsEmailVerified || string.IsNullOrEmpty(account.Email) || !SchoolCommunityService.ParseSettings(d.Member.PushSettings).EnableEmailNotifications)
            return Task.FromResult<Func<Task>?>(null);
        var open = d.School.ReadPolicy == SchoolReadPolicy.Public;
        return Task.FromResult<Func<Task>?>(async () =>
        {
            var outcome = await email.DeliverAsync(account.Email, open ? d.Notification.Title : $"{d.School.Name} - 新消息", open ? d.Notification.Content : PushText.Body);
            if (outcome == EmailOutcome.Rejected) throw new EmailRejectedException();
            if (outcome == EmailOutcome.Unknown) throw new InvalidOperationException("email outcome is unknown");
        });
    }

    #endregion
}

/// <summary>邮件服务器明确拒绝，或在提交前就已失败。</summary>
public sealed class EmailRejectedException() : Exception("email was not accepted");

/// <summary>外部服务明确报告失败，可安全重试。Item 带有交接后的租约凭证。</summary>
public sealed class SchoolDeliveryFailedException(ClaimedEvent item, Exception inner) : Exception(inner.Message, inner)
{
    public ClaimedEvent Item { get; } = item;
}
