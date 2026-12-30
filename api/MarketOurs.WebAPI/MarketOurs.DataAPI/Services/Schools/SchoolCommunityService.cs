using System.Text.Json;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.DTOs;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Configs;
using MarketOurs.DataAPI.Exceptions;
using MarketOurs.DataAPI.Repos;
using MarketOurs.DataAPI.Services.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MarketOurs.DataAPI.Services.Schools;

/// <summary>
/// 新版成员主页、关系、标签、敏感词、通知、设备与教师评价。所有 ID 都是本校成员或对象的 ID，
/// 他校对象与不存在的对象结果相同；响应不含平台账号、联系方式或审核人。
/// </summary>
public interface ISchoolCommunityService
{
    Task<SchoolMemberProfileDto> GetProfileAsync(SchoolViewer viewer, string memberId, CancellationToken ct);
    Task<SchoolMemberProfileDto> UpdateProfileAsync(SchoolViewer viewer, SchoolProfileRequest request, CancellationToken ct);
    Task<FollowToggleResult> ToggleFollowAsync(SchoolViewer viewer, string memberId, CancellationToken ct);
    Task SetBlockedAsync(SchoolViewer viewer, string memberId, bool blocked, CancellationToken ct);
    Task<SchoolPage<SchoolAuthorDto>> ListRelationsAsync(SchoolViewer viewer, string memberId, MemberRelation relation, int page, int pageSize, CancellationToken ct);

    Task<IReadOnlyList<SchoolTagDto>> ListTagsAsync(SchoolViewer viewer, bool includeInactive, CancellationToken ct);
    Task<SchoolTagDto> SaveTagAsync(SchoolViewer viewer, string? id, string name, bool isActive, CancellationToken ct);
    Task DeleteTagAsync(SchoolViewer viewer, string id, CancellationToken ct);
    Task<IReadOnlyList<SchoolSensitiveWordDto>> ListWordsAsync(SchoolViewer viewer, CancellationToken ct);
    Task<SchoolSensitiveWordDto> AddWordAsync(SchoolViewer viewer, string word, CancellationToken ct);
    Task RemoveWordAsync(SchoolViewer viewer, string id, CancellationToken ct);

    Task<int> MarkReadAsync(SchoolViewer viewer, IReadOnlyCollection<string>? ids, CancellationToken ct);
    Task<PushSettingsDto> GetPushSettingsAsync(SchoolViewer viewer, CancellationToken ct);
    Task UpdatePushSettingsAsync(SchoolViewer viewer, PushSettingsDto settings, CancellationToken ct);
    Task BindDeviceAsync(SchoolViewer viewer, string sessionId, SchoolDeviceRequest request, CancellationToken ct);

    Task<SchoolPage<SchoolTeacherReviewDto>> SearchReviewsAsync(SchoolViewer viewer, string? keyword, int page, int pageSize, CancellationToken ct);
    Task<SchoolPage<CourseCommentSummary>> ListCoursesAsync(SchoolViewer viewer, string? keyword, int page, int pageSize, CancellationToken ct);
    Task<CourseCommentSummary> GetCourseAsync(SchoolViewer viewer, string courseName, CancellationToken ct);
    Task<SchoolPage<SchoolTeacherReviewDto>> ListCourseReviewsAsync(SchoolViewer viewer, string courseName, int page, int pageSize, CancellationToken ct);
    Task<TeacherCommentSummary> GetTeacherAsync(SchoolViewer viewer, string teacherName, CancellationToken ct);
    Task<IReadOnlyList<SchoolTeacherReviewDto>> ListMemberReviewsAsync(SchoolViewer viewer, string memberId, CancellationToken ct);
    Task<SchoolPage<SchoolTeacherReviewDto>> ListPendingReviewsAsync(SchoolViewer viewer, int page, int pageSize, CancellationToken ct);
    Task<SchoolTeacherReviewDto> SaveReviewAsync(SchoolViewer viewer, string? id, CreateTeacherCommentRequest request, CancellationToken ct);
    Task DeleteReviewAsync(SchoolViewer viewer, string id, CancellationToken ct);
    Task<SchoolTeacherReviewDto> DecideReviewAsync(SchoolViewer viewer, string id, SchoolReviewRequest request, CancellationToken ct);
}

public enum MemberRelation { Followers, Following, Blocked }

public sealed class SchoolCommunityService(
    IDbContextFactory<MarketContext> factory,
    ISchoolContextAccessor school,
    IFollowService follows,
    IPostTagService tags,
    ITeacherCommentService reviews,
    IDeviceBindingStore devices,
    IAttachmentService attachments,
    IMemoryCache memoryCache) : ISchoolCommunityService
{
    private SchoolContext School => school.Current ?? throw new SchoolContextMissingException("没有学校上下文");
    private static ResourceAccessException MemberNotFound() => new(ErrorCode.UserNotFound, "成员不存在");
    private static int Page(int page) => Math.Clamp(page, 1, 100_000);
    private static int Size(int size) => Math.Clamp(size, 1, 100);

    #region 成员与关系

    public async Task<SchoolMemberProfileDto> GetProfileAsync(SchoolViewer viewer, string memberId, CancellationToken ct)
    {
        if (!SchoolAccess.CanRead(School, viewer)) throw MemberNotFound();
        await using var context = await factory.CreateDbContextAsync(ct);
        var member = await context.SchoolMembers.AsNoTracking().Where(m => m.Id == memberId)
            .Select(m => new
            {
                m.Id, m.Name, m.Avatar, m.Info, m.Role, m.JoinedAt, Posts = m.Posts.Count(p => p.IsReview), Followers = m.Followers.Count, Following = m.Following.Count
            }).SingleOrDefaultAsync(ct) ?? throw MemberNotFound();
        var card = new SchoolMemberProfileDto(member.Id, member.Name, member.Avatar);
        if (!viewer.IsMember) return card;
        var full = card with
        {
            Info = member.Info, Role = member.Role, JoinedAt = member.JoinedAt, PostCount = member.Posts, FollowerCount = member.Followers, FollowingCount = member.Following
        };
        if (viewer.MemberId == memberId) return full;
        var me = viewer.MemberId!;
        return full with
        {
            IsFollowing = await context.MemberFollows.AnyAsync(f => f.FromMemberId == me && f.ToMemberId == memberId, ct),
            IsFollowedBy = await context.MemberFollows.AnyAsync(f => f.FromMemberId == memberId && f.ToMemberId == me, ct),
            IsBlocked = await context.MemberBlocks.AnyAsync(b => b.FromMemberId == me && b.ToMemberId == memberId, ct)
        };
    }

    public async Task<SchoolMemberProfileDto> UpdateProfileAsync(SchoolViewer viewer, SchoolProfileRequest request, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using (var context = await factory.CreateDbContextAsync(ct))
        {
            await using var write = await context.BeginGuardedWriteAsync(ct);
            var member = await context.SchoolMembers.AsTracking().SingleAsync(m => m.Id == viewer.MemberId, ct);
            if (request.Name != null)
            {
                if (string.IsNullOrWhiteSpace(request.Name))
                    throw new BusinessException(ErrorCode.ParameterValidationFailed, "昵称不能为空", 400, null);
                member.Name = request.Name.Trim();
            }
            if (request.Info != null) member.Info = request.Info.Trim();
            if (request.Avatar != null && request.Avatar != member.Avatar)
            {
                var requested = request.Avatar.Length == 0 ? [] : new[] { request.Avatar };
                member.Avatar = (await attachments.AttachAsync(context, AttachmentService.AvatarOwner, member.Id, member.Id, requested, 1, ct)).SingleOrDefault() ?? "";
            }

            member.Version++;
            member.UpdatedAt = DateTime.UtcNow;
            await context.SaveChangesAsync(ct);
            await write!.CommitAsync(ct);
        }

        return await GetProfileAsync(viewer, viewer.MemberId!, ct);
    }

    /// <summary>只有仍在本校的成员可以建立新关系；离校成员的历史内容仍可浏览。</summary>
    private async Task RequireCurrentMemberAsync(string memberId, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        if (!await context.SchoolMembers.AnyAsync(m => m.Id == memberId && m.Status != SchoolMemberStatus.Left, ct)) throw MemberNotFound();
    }

    public async Task<FollowToggleResult> ToggleFollowAsync(SchoolViewer viewer, string memberId, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        if (viewer.MemberId == memberId) throw new BusinessException(ErrorCode.CannotFollowSelf, "不能关注自己", 400, null);
        await RequireCurrentMemberAsync(memberId, ct);
        return await follows.ToggleFollowAsync(viewer.MemberId!, memberId);
    }

    public async Task SetBlockedAsync(SchoolViewer viewer, string memberId, bool blocked, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        if (viewer.MemberId == memberId) throw new BusinessException(ErrorCode.CannotBlockSelf, "不能屏蔽自己", 400, null);
        if (blocked)
        {
            await RequireCurrentMemberAsync(memberId, ct);
            await follows.BlockUserAsync(viewer.MemberId!, memberId);
        }
        else await follows.UnblockUserAsync(viewer.MemberId!, memberId);
    }

    public async Task<SchoolPage<SchoolAuthorDto>> ListRelationsAsync(SchoolViewer viewer, string memberId, MemberRelation relation, int page, int pageSize, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        // 屏蔽名单只对本人可见。
        if (relation == MemberRelation.Blocked) memberId = viewer.MemberId!;
        (page, pageSize) = (Page(page), Size(pageSize));
        await using var context = await factory.CreateDbContextAsync(ct);
        if (!await context.SchoolMembers.AnyAsync(m => m.Id == memberId, ct)) throw MemberNotFound();
        var owner = context.SchoolMembers.AsNoTracking().Where(m => m.Id == memberId);
        var query = relation switch
        {
            MemberRelation.Followers => owner.SelectMany(m => m.Followers),
            MemberRelation.Following => owner.SelectMany(m => m.Following),
            _ => owner.SelectMany(m => m.BlockedUsers)
        };
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(m => m.JoinedAt).ThenBy(m => m.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new SchoolAuthorDto(m.Id, m.Name, m.Avatar)).ToListAsync(ct);
        return new SchoolPage<SchoolAuthorDto>(items, total, page, pageSize);
    }

    #endregion

    #region 标签与敏感词

    public async Task<IReadOnlyList<SchoolTagDto>> ListTagsAsync(SchoolViewer viewer, bool includeInactive, CancellationToken ct)
    {
        if (includeInactive) SchoolAccess.RequireModerator(viewer);
        else SchoolAccess.RequireList(School, viewer);
        return (includeInactive ? await tags.GetAllAsync() : await tags.GetActiveAsync()).Select(ToTag).ToList();
    }

    public async Task<SchoolTagDto> SaveTagAsync(SchoolViewer viewer, string? id, string name, bool isActive, CancellationToken ct)
    {
        RequireAdmin(viewer);
        await using (var context = await factory.CreateDbContextAsync(ct))
        {
            if (id != null && !await context.PostTags.AnyAsync(t => t.Id == id, ct)) throw new ResourceAccessException(ErrorCode.OperationFailed, "标签不存在");
        }

        return ToTag(id == null
            ? await tags.CreateAsync(new PostTagCreateDto { Name = name })
            : await tags.UpdateAsync(id, new PostTagUpdateDto { Name = name, IsActive = isActive }));
    }

    public async Task DeleteTagAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        RequireAdmin(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        await context.Posts.Where(p => p.TagId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.TagId, (string?)null), ct);
        if (await context.PostTags.Where(t => t.Id == id).ExecuteDeleteAsync(ct) != 1) throw new ResourceAccessException(ErrorCode.OperationFailed, "标签不存在");
        await write!.CommitAsync(ct);
        tags.InvalidateCache();
    }

    public async Task<IReadOnlyList<SchoolSensitiveWordDto>> ListWordsAsync(SchoolViewer viewer, CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        return (await context.SensitiveWords.AsNoTracking().OrderBy(w => w.Word).ToListAsync(ct)).Select(ToWord).ToList();
    }

    public async Task<SchoolSensitiveWordDto> AddWordAsync(SchoolViewer viewer, string word, CancellationToken ct)
    {
        RequireAdmin(viewer);
        word = word.Trim();
        if (word.Length == 0) throw new BusinessException(ErrorCode.ParameterEmpty, "敏感词不能为空", 400, null);
        await using var context = await factory.CreateDbContextAsync(ct);
        var item = await context.SensitiveWords.AsTracking().SingleOrDefaultAsync(w => w.Word == word, ct);
        if (item == null) context.SensitiveWords.Add(item = new SensitiveWordModel { Word = word, Category = "school" });
        else (item.IsEnabled, item.UpdatedAt) = (true, DateTime.UtcNow);
        await context.SaveChangesAsync(ct);
        memoryCache.Remove(SchoolKeys.For(school).SensitiveWords());
        return ToWord(item);
    }

    public async Task RemoveWordAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        RequireAdmin(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        if (!Guid.TryParse(id, out var key) || await context.SensitiveWords.Where(w => w.Id == key).ExecuteDeleteAsync(ct) != 1)
            throw new ResourceAccessException(ErrorCode.OperationFailed, "敏感词不存在");
        await write!.CommitAsync(ct);
        memoryCache.Remove(SchoolKeys.For(school).SensitiveWords());
    }

    private static void RequireAdmin(SchoolViewer viewer)
    {
        SchoolAccess.RequireMember(viewer);
        if (viewer.Role != SchoolMemberRole.SchoolAdmin) throw new AuthException(ErrorCode.InsufficientPermission, "仅限本校管理员", 403);
    }

    private static SchoolTagDto ToTag(PostTagDto tag) => new(tag.Id, tag.Name, tag.IsActive);
    private static SchoolSensitiveWordDto ToWord(SensitiveWordModel word) => new(word.Id.ToString(), word.Word, word.IsEnabled);

    #endregion

    #region 通知与设备

    public async Task<int> MarkReadAsync(SchoolViewer viewer, IReadOnlyCollection<string>? ids, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var write = await context.BeginGuardedWriteAsync(ct);
        var own = context.Notifications.Where(n => n.UserId == viewer.MemberId);
        if (ids != null)
        {
            // 任何一条不属于本人即整体拒绝，不产生部分变更，也不透露是哪一条。
            var distinct = ids.Distinct().ToList();
            own = own.Where(n => distinct.Contains(n.Id));
            if (await own.CountAsync(ct) != distinct.Count) throw new ResourceAccessException(ErrorCode.NotificationNotFound, "通知不存在");
        }

        var updated = await own.Where(n => !n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true), ct);
        await write!.CommitAsync(ct);
        return updated;
    }

    public async Task<PushSettingsDto> GetPushSettingsAsync(SchoolViewer viewer, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        return ParseSettings(await context.SchoolMembers.Where(m => m.Id == viewer.MemberId).Select(m => m.PushSettings).SingleAsync(ct));
    }

    public async Task UpdatePushSettingsAsync(SchoolViewer viewer, PushSettingsDto settings, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await using var context = await factory.CreateDbContextAsync(ct);
        var member = await context.SchoolMembers.AsTracking().SingleAsync(m => m.Id == viewer.MemberId, ct);
        member.PushSettings = JsonSerializer.Serialize(settings);
        member.Version++;
        member.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);
    }

    internal static PushSettingsDto ParseSettings(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return new PushSettingsDto();
        try
        {
            return JsonSerializer.Deserialize<PushSettingsDto>(value) ?? new PushSettingsDto();
        }
        catch (JsonException)
        {
            return new PushSettingsDto();
        }
    }

    public async Task BindDeviceAsync(SchoolViewer viewer, string sessionId, SchoolDeviceRequest request, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        var provider = request.Provider.Trim().ToLowerInvariant();
        if (provider is not (PushProviderType.JPush or PushProviderType.Firebase)) throw new BusinessException(ErrorCode.ParameterValidationFailed, "不支持的推送渠道", 400, null);
        if (string.IsNullOrWhiteSpace(request.Token)) throw new BusinessException(ErrorCode.ParameterEmpty, "设备令牌不能为空", 400, null);
        await devices.BindAsync(school.Actor ?? throw new AuthException(ErrorCode.Unauthorized, "请先登录本校"), School.SchoolId!, sessionId, provider, request.Token.Trim(), ct);
    }

    #endregion

    #region 教师评价

    private void RequireReviews(SchoolViewer viewer)
    {
        if (!SchoolAccess.CanReadTeacherReviews(School, viewer)) SchoolAccess.RequireMember(viewer);
    }

    public async Task<SchoolPage<SchoolTeacherReviewDto>> SearchReviewsAsync(SchoolViewer viewer, string? keyword, int page, int pageSize, CancellationToken ct)
    {
        RequireReviews(viewer);
        return ToPage(viewer, await reviews.SearchApprovedAsync(keyword, Page(page), Size(pageSize)));
    }

    public async Task<SchoolPage<CourseCommentSummary>> ListCoursesAsync(SchoolViewer viewer, string? keyword, int page, int pageSize, CancellationToken ct)
    {
        RequireReviews(viewer);
        var result = await reviews.QueryCoursesAsync(keyword, Page(page), Size(pageSize));
        return new SchoolPage<CourseCommentSummary>(result.Items.ToList(), result.TotalCount, Page(page), Size(pageSize));
    }

    public Task<CourseCommentSummary> GetCourseAsync(SchoolViewer viewer, string courseName, CancellationToken ct)
    {
        RequireReviews(viewer);
        return reviews.GetCourseSummaryAsync(courseName);
    }

    public async Task<SchoolPage<SchoolTeacherReviewDto>> ListCourseReviewsAsync(SchoolViewer viewer, string courseName, int page, int pageSize, CancellationToken ct)
    {
        RequireReviews(viewer);
        return ToPage(viewer, await reviews.GetCourseCommentsAsync(courseName, Page(page), Size(pageSize)));
    }

    public Task<TeacherCommentSummary> GetTeacherAsync(SchoolViewer viewer, string teacherName, CancellationToken ct)
    {
        RequireReviews(viewer);
        if (string.IsNullOrWhiteSpace(teacherName)) throw new BusinessException(ErrorCode.ParameterEmpty, "教师姓名不能为空", 400, null);
        return reviews.GetSummaryAsync(teacherName.Trim());
    }

    public async Task<IReadOnlyList<SchoolTeacherReviewDto>> ListMemberReviewsAsync(SchoolViewer viewer, string memberId, CancellationToken ct)
    {
        RequireReviews(viewer);
        await using (var context = await factory.CreateDbContextAsync(ct))
            if (!await context.SchoolMembers.AnyAsync(m => m.Id == memberId, ct)) throw MemberNotFound();
        return (await reviews.GetByUserAsync(memberId, viewer.MemberId, viewer.CanModerate)).Select(r => ToReview(viewer, r)).ToList();
    }

    public async Task<SchoolPage<SchoolTeacherReviewDto>> ListPendingReviewsAsync(SchoolViewer viewer, int page, int pageSize, CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        return ToPage(viewer, await reviews.QueryAsync(new TeacherCommentQueryRequest { IsReview = false, Page = Page(page), PageSize = Size(pageSize) }));
    }

    public async Task<SchoolTeacherReviewDto> SaveReviewAsync(SchoolViewer viewer, string? id, CreateTeacherCommentRequest request, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        if (string.IsNullOrWhiteSpace(request.TeacherName) || string.IsNullOrWhiteSpace(request.CourseName))
            throw new BusinessException(ErrorCode.ParameterEmpty, "教师姓名和课程名称不能为空", 400, null);
        if (request.TeacherName.Length > 64 || request.CourseName.Length > 64) throw new BusinessException(ErrorCode.ParameterOutOfRange, "教师或课程名称过长", 400, null);
        if (id == null) return await ReloadAsync((await reviews.CreateAsync(viewer.MemberId!, request)).Key);
        await RequireVisibleReviewAsync(viewer, id, ct);
        // 审核员修改他人评价不经过此接口；作者修改一律重新审核。
        return await ReloadAsync((await reviews.UpdateAsync(id, viewer.MemberId!, false, new UpdateTeacherCommentRequest
        {
            TeacherName = request.TeacherName, CourseName = request.CourseName, Comment = request.Comment, Star = request.Star
        })).Key);

        async Task<SchoolTeacherReviewDto> ReloadAsync(string key) =>
            (await reviews.GetMyCommentsAsync(viewer.MemberId!)).Where(r => r.Key == key).Select(r => ToReview(viewer, r)).Single();
    }

    public async Task DeleteReviewAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        SchoolAccess.RequireMember(viewer);
        await RequireVisibleReviewAsync(viewer, id, ct);
        await reviews.DeleteAsync(id, viewer.MemberId!);
    }

    /// <summary>无权看到的待审评价按不存在处理，不以 403 暴露其存在。</summary>
    private async Task RequireVisibleReviewAsync(SchoolViewer viewer, string id, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        if (!await context.TeacherComments.AnyAsync(c => c.Key == id && (c.IsReview || c.UserId == viewer.MemberId), ct))
            throw new ResourceAccessException(ErrorCode.CommentNotFound, "教师评价不存在");
    }

    public async Task<SchoolTeacherReviewDto> DecideReviewAsync(SchoolViewer viewer, string id, SchoolReviewRequest request, CancellationToken ct)
    {
        SchoolAccess.RequireModerator(viewer);
        return ToReview(viewer, await reviews.ReviewAsync(id, viewer.MemberId!, new ReviewTeacherCommentRequest { IsReview = request.Approved, ReviewNote = request.Reason }));
    }

    private static SchoolPage<SchoolTeacherReviewDto> ToPage(SchoolViewer viewer, PagedResultDto<TeacherCommentItem> page) =>
        new(page.Items.Select(r => ToReview(viewer, r)).ToList(), page.TotalCount, page.PageIndex, page.PageSize);

    private static SchoolTeacherReviewDto ToReview(SchoolViewer viewer, TeacherCommentItem r) =>
        new(r.Key, r.TeacherName, r.CourseName, r.Author == null ? null : new SchoolAuthorDto(r.Author.Id, r.Author.Name, r.Author.Avatar), r.Comment, r.Star, r.IsReview, r.CreatedOn)
        {
            RejectionReason = !r.IsReview && (viewer.CanModerate || (viewer.MemberId != null && viewer.MemberId == r.UserId)) ? r.AiReason : null
        };

    #endregion
}
