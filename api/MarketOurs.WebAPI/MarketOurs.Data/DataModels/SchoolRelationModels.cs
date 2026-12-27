using System.ComponentModel.DataAnnotations;
using MarketOurs.Data.Schools;

namespace MarketOurs.Data.DataModels;

// 六张历史多对多表的显式实体。表名与列名保持不变，SchoolId 使两端都受同校复合外键约束。

/// <summary>PostModelUserModel：成员点赞帖子。</summary>
public class PostLikeModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string PostId { get; set; } = "";
    [MaxLength(64)] public string MemberId { get; set; } = "";
}

/// <summary>PostModelUserModel1：成员点踩帖子。</summary>
public class PostDislikeModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string PostId { get; set; } = "";
    [MaxLength(64)] public string MemberId { get; set; } = "";
}

/// <summary>CommentModelUserModel：成员点赞评论。</summary>
public class CommentLikeModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string CommentId { get; set; } = "";
    [MaxLength(64)] public string MemberId { get; set; } = "";
}

/// <summary>CommentModelUserModel1：成员点踩评论。</summary>
public class CommentDislikeModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string CommentId { get; set; } = "";
    [MaxLength(64)] public string MemberId { get; set; } = "";
}

/// <summary>user_follows：FromMember 关注 ToMember。</summary>
public class MemberFollowModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string FromMemberId { get; set; } = "";
    [MaxLength(64)] public string ToMemberId { get; set; } = "";
}

/// <summary>user_blocks：FromMember 屏蔽 ToMember。</summary>
public class MemberBlockModel : ISchoolOwned
{
    [MaxLength(64)] public string SchoolId { get; set; } = "";
    [MaxLength(64)] public string FromMemberId { get; set; } = "";
    [MaxLength(64)] public string ToMemberId { get; set; } = "";
}
