using System.ComponentModel.DataAnnotations;
using MarketOurs.Data.DataModels;

namespace MarketOurs.DataAPI.Services.Schools;

/// <summary>对目标学校的访问身份。</summary>
public sealed record SchoolViewer
{
    private SchoolViewer(string? memberId, string? accountId, SchoolMemberRole? role, bool isForeign)
    {
        MemberId = memberId;
        AccountId = accountId;
        Role = role;
        IsForeign = isForeign;
    }

    public string? MemberId { get; }
    public string? AccountId { get; }
    public SchoolMemberRole? Role { get; }
    public bool IsForeign { get; }
    public bool IsMember => MemberId != null;
    public bool CanModerate => Role is SchoolMemberRole.Moderator or SchoolMemberRole.SchoolAdmin;

    public static SchoolViewer Guest { get; } = new(null, null, null, false);
    public static SchoolViewer ForeignMember { get; } = new(null, null, null, true);
    public static SchoolViewer Member(string memberId, string accountId, SchoolMemberRole role) =>
        new(memberId, accountId, role, false);
}

/// <summary>新版发帖/改帖请求。作者与学校由服务端确定，请求中的同名字段不会被读取。</summary>
public sealed class SchoolPostRequest
{
    [Required, MaxLength(128)] public string Title { get; set; } = "";
    [Required, MaxLength(1024)] public string Content { get; set; } = "";
    [MaxLength(64)] public string? TagId { get; set; }

    /// <summary>附件 ID 或其 Url。修改时为空表示保留原图，空列表表示全部移除。</summary>
    public List<string>? Images { get; set; }
}

public sealed class SchoolCommentRequest
{
    [Required, MaxLength(64)] public string PostId { get; set; } = "";
    [MaxLength(64)] public string? ParentCommentId { get; set; }
    [Required, MaxLength(512)] public string Content { get; set; } = "";
    public List<string>? Images { get; set; }
}

public sealed class SchoolCommentUpdateRequest
{
    [Required, MaxLength(512)] public string Content { get; set; } = "";

    /// <summary>为空表示保留原图；空列表表示全部移除。</summary>
    public List<string>? Images { get; set; }
}

public sealed class SchoolPostTagRequest
{
    [MaxLength(64)] public string? TagId { get; set; }
}

public sealed class SchoolReviewRequest
{
    public bool Approved { get; set; }
    [MaxLength(512)] public string? Reason { get; set; }
}

/// <summary>校内作者卡片，只含昵称、头像与成员 ID。</summary>
public sealed record SchoolAuthorDto(string Id, string Name, string Avatar);

/// <summary>新版帖子。不含审核备注、审核人或学校内部 ID；IsReview 仅对作者与审核员有意义。</summary>
public sealed record SchoolPostDto(
    string Id, string Title, string Content, IReadOnlyList<string> Images, SchoolAuthorDto Author,
    string? TagId, string? TagName, int Likes, int Dislikes, int Watch, bool IsReview,
    DateTime CreatedAt, DateTime UpdatedAt)
{
    /// <summary>当前成员自己的互动状态；游客与外校访问者始终为空。</summary>
    public bool? IsLiked { get; init; }
    public bool? IsDisliked { get; init; }

    /// <summary>AI 审核未通过的原因，仅作者本人与审核员可见。</summary>
    public string? RejectionReason { get; init; }
}

public sealed record SchoolCommentDto(
    string Id, string PostId, string? ParentCommentId, string Content, IReadOnlyList<string> Images,
    SchoolAuthorDto Author, int Likes, int Dislikes, bool IsReview, DateTime CreatedAt, DateTime UpdatedAt)
{
    public bool? IsLiked { get; init; }
    public bool? IsDisliked { get; init; }
    public string? RejectionReason { get; init; }
}

public sealed record SchoolPage<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

/// <summary>成员主页。非成员只能得到昵称与头像，其余字段为空。</summary>
public sealed record SchoolMemberProfileDto(string Id, string Name, string Avatar)
{
    public string? Info { get; init; }
    public SchoolMemberRole? Role { get; init; }
    public DateTime? JoinedAt { get; init; }
    public int? PostCount { get; init; }
    public int? FollowerCount { get; init; }
    public int? FollowingCount { get; init; }

    /// <summary>当前成员与该成员的关系；查看自己时为空。</summary>
    public bool? IsFollowing { get; init; }
    public bool? IsFollowedBy { get; init; }
    public bool? IsBlocked { get; init; }
}

public sealed class SchoolProfileRequest
{
    [Required, MaxLength(128)] public string Name { get; set; } = "";
    [Required(AllowEmptyStrings = true), MaxLength(1024)] public string Info { get; set; } = "";

    /// <summary>附件 ID 或其 Url；为空保留，空字符串移除。</summary>
    [MaxLength(128)] public string? Avatar { get; set; }
}

/// <summary>教师评价。审核状态只对本人与审核员有意义，不含审核人。</summary>
public sealed record SchoolTeacherReviewDto(string Id, string TeacherName, string CourseName, SchoolAuthorDto? Author, string? Comment, int Star,
    bool IsReview, DateTime CreatedAt)
{
    public string? RejectionReason { get; init; }
}

public sealed record SchoolTagDto(string Id, string Name, bool IsActive);
public sealed record SchoolSensitiveWordDto(string Id, string Word, bool IsEnabled);

public sealed class SchoolSensitiveWordRequest
{
    [Required, MaxLength(128)] public string Word { get; set; } = "";
}

public sealed class SchoolNotificationReadRequest
{
    [Required, MinLength(1), MaxLength(100)] public List<string> Ids { get; set; } = [];
}

public sealed class SchoolDeviceRequest
{
    [Required, MaxLength(32)] public string Provider { get; set; } = "";
    [Required, MaxLength(512)] public string Token { get; set; } = "";
}
