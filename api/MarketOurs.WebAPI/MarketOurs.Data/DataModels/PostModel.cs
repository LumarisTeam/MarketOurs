using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MarketOurs.Data.Schools;

namespace MarketOurs.Data.DataModels;

/// <summary>
/// 帖子实体模型，对应数据库中的 posts 表
/// </summary>
[Table("posts")]
public class PostModel : DataModel, ISchoolOwned
{
    /// <summary>
    /// 主键 ID
    /// </summary>
    [Key] [Required] [MaxLength(64)] public string Id { get; set; } = "";

    /// <summary>
    /// 所属学校 ID，由当前学校上下文写入且不可更改
    /// </summary>
    [Required] [MaxLength(64)] public string SchoolId { get; set; } = "";

    /// <summary>
    /// 标题
    /// </summary>
    [Required] [MaxLength(128)] public string Title { get; set; } = "";

    /// <summary>
    /// 内容
    /// </summary>
    [Required] [MaxLength(1024)] public string Content { get; set; } = "";

    /// <summary>
    /// 图片列表 (JSON 序列化存储)
    /// </summary>
    public List<string> Images { get; set; } = [];

    /// <summary>
    /// 创建时间
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// 更新时间
    /// </summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// 发布者用户 ID
    /// </summary>
    [MaxLength(64)] public string UserId { get; set; } = "";

    /// <summary>
    /// 发布者的校内成员身份（UserId 即成员 ID）
    /// </summary>
    public SchoolMemberModel Member { get; set; } = null!;

    /// <summary>
    /// 作者的校内资料视图（Id 为成员 ID），不映射到数据库，也不含账号凭据
    /// </summary>
    [NotMapped]
    public UserModel User
    {
        get => _author ??= Member?.ToProfileView()!;
        set => _author = value;
    }

    private UserModel? _author;

    /// <summary>
    /// 可选帖子标签 ID
    /// </summary>
    [MaxLength(64)] public string? TagId { get; set; }

    /// <summary>
    /// 可选帖子标签
    /// </summary>
    public PostTagModel? Tag { get; set; }

    /// <summary>
    /// 帖子的评论列表
    /// </summary>
    public List<CommentModel> Comments { get; set; } = [];

    /// <summary>
    /// 点赞的用户列表
    /// </summary>
    public List<SchoolMemberModel> LikeUsers { get; set; } = [];

    /// <summary>
    /// 点踩的用户列表
    /// </summary>
    public List<SchoolMemberModel> DislikeUsers { get; set; } = [];

    /// <summary>
    /// 点赞总数 (持久化缓存)
    /// </summary>
    public int Likes { get; set; }

    /// <summary>
    /// 点踩总数 (持久化缓存)
    /// </summary>
    public int Dislikes { get; set; }

    /// <summary>
    /// 浏览量
    /// </summary>
    public int Watch { get; set; }

    /// <summary>
    /// IP 属地（省份或国家）
    /// </summary>
    [MaxLength(64)]
    public string? IpLocation { get; set; }

    /// <summary>
    /// 是否通过审核
    /// </summary>
    public bool IsReview { get; set; }

    /// <summary>
    /// AI 审核未通过原因
    /// </summary>
    [MaxLength(1024)]
    public string? AiReason { get; set; }

    /// <summary>
    /// AI 审核时间
    /// </summary>
    public DateTime? AiReviewedOn { get; set; }

    /// <summary>
    /// 人工审核时间
    /// </summary>
    public DateTime? ReviewedOn { get; set; }

    /// <summary>
    /// 审核人 ID
    /// </summary>
    [MaxLength(64)]
    public string? ReviewedBy { get; set; }

    /// <summary>不落库：本次保存须在同一事务内写入待审事件。</summary>
    [NotMapped] public bool RequestReview { get; set; }

    /// <summary>不落库：本次保存是审核员的人工决定。</summary>
    [NotMapped] public bool ManualReview { get; set; }

    /// <summary>
    /// 更新实体属性
    /// </summary>
    /// <param name="model">源模型</param>
    public override void Update(DataModel model)
    {
        if (model is not PostModel postModel) return;

        Id = postModel.Id;
        Title = postModel.Title;
        Content = postModel.Content;
        Images = postModel.Images;
        CreatedAt = postModel.CreatedAt;
        UpdatedAt = postModel.UpdatedAt;
        UserId = postModel.UserId;
        TagId = postModel.TagId;
        Tag = postModel.Tag;

        LikeUsers = postModel.LikeUsers;
        DislikeUsers = postModel.DislikeUsers;
        Likes = postModel.Likes == 0 ? postModel.LikeUsers.Count : postModel.Likes;
        Dislikes = postModel.Dislikes == 0 ? postModel.DislikeUsers.Count : postModel.Dislikes;
        Watch = postModel.Watch;
        IpLocation = postModel.IpLocation;
        IsReview = postModel.IsReview;
        AiReason = postModel.AiReason;
        AiReviewedOn = postModel.AiReviewedOn;
        ReviewedOn = postModel.ReviewedOn;
        ReviewedBy = postModel.ReviewedBy;
    }
}
