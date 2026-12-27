using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MarketOurs.Data.Schools;
using System.Text.Json.Serialization;

namespace MarketOurs.Data.DataModels;

/// <summary>
/// 教师评价模型 —— 校园集市教师评价系统
/// </summary>
[Table("teacher_comments")]
public class TeacherCommentModel : DataModel, ISchoolOwned
{
    /// <summary>主键</summary>
    [JsonIgnore]
    [Key]
    [MaxLength(64)]
    public string Key { get; set; } = Guid.NewGuid().ToString();

    /// <summary>所属学校 ID，由当前学校上下文写入且不可更改</summary>
    [JsonIgnore]
    [Required] [MaxLength(64)] public string SchoolId { get; set; } = "";

    /// <summary>教师姓名</summary>
    [MaxLength(128)]
    public string TeacherName { get; set; } = "";

    /// <summary>课程名称</summary>
    [MaxLength(256)]
    public string CourseName { get; set; } = "";

    /// <summary>
    /// 评论者用户 ID
    /// </summary>
    [MaxLength(64)]
    public string UserId { get; set; } = "";

    /// <summary>
    /// 评论者的校内成员身份（UserId 即成员 ID）
    /// </summary>
    [JsonIgnore]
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

    /// <summary>评价内容</summary>
    [MaxLength(2000)]
    public string? Comment { get; set; }

    /// <summary>评分（1-5 星，默认 5）</summary>
    public int Star { get; set; } = 5;

    /// <summary>是否通过审核</summary>
    public bool IsReview { get; set; }

    /// <summary>AI 审核原因/说明</summary>
    [MaxLength(1024)]
    public string? AiReason { get; set; }

    /// <summary>AI 审核时间</summary>
    public DateTime? AiReviewedOn { get; set; }

    /// <summary>人工审核时间</summary>
    public DateTime? ReviewedOn { get; set; }

    /// <summary>审核人ID</summary>
    [MaxLength(64)]
    public string? ReviewedBy { get; set; }

    /// <summary>创建时间</summary>
    public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

    /// <inheritdoc />
    /// <summary>不落库：本次保存须在同一事务内写入待审事件。</summary>
    [NotMapped] public bool RequestReview { get; set; }

    /// <summary>不落库：人工审核理由，用于审计与通知。</summary>
    [NotMapped] public string? ReviewNote { get; set; }

    public override void Update(DataModel model)
    {
        if (model is not TeacherCommentModel other) return;
        TeacherName = other.TeacherName;
        CourseName = other.CourseName;
        Comment = other.Comment;
        Star = other.Star;
        IsReview = other.IsReview;
        AiReason = other.AiReason;
        AiReviewedOn = other.AiReviewedOn;
        ReviewedOn = other.ReviewedOn;
        ReviewedBy = other.ReviewedBy;
    }
}
