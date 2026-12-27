// 冻结副本：24 个有效旧迁移对应的实体模型（提交 3f577205890f061a157a1fe05d954ed02dfb0e2f），
// 代表已部署的旧版本应用。仅供测试按旧结构建库与模拟旧版写入，不随当前模型演进。
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;

namespace MarketOurs.Test.MultiSchool.LegacyV24;

[Table("users")]
public class UserModel : DataModel
{
    /// <summary>
    /// 主键 ID
    /// </summary>
    [Key]
    [Column(name: "id")]
    [MaxLength(64)]
    public string Id { get; set; } = "";

    /// <summary>
    /// 电子邮箱
    /// </summary>
    [MaxLength(128)]
    public string Email { get; set; } = "";

    /// <summary>
    /// 手机号码
    /// </summary>
    [MaxLength(32)]
    public string Phone { get; set; } = "";

    /// <summary>
    /// 哈希后的密码
    /// </summary>
    [Required] [MaxLength(128)] public string Password { get; set; } = "";

    /// <summary>
    /// 用户名
    /// </summary>
    [Required] [MaxLength(128)] public string Name { get; set; } = "";

    /// <summary>
    /// 用户角色 (User, Admin, School)
    /// </summary>
    [Required]
    [MaxLength(128)]
    public string Role { get; set; } = "User";

    /// <summary>
    /// 头像图片地址
    /// </summary>
    [MaxLength(128)] public string Avatar { get; set; } = "";

    /// <summary>
    /// 个人简介
    /// </summary>
    [MaxLength(1024)] public string Info { get; set; } = "";

    /// <summary>
    /// 用户发表过的评论列表
    /// </summary>
    public List<CommentModel> Comments { get; set; } = [];
    
    /// <summary>
    /// 用户发表过的帖子列表
    /// </summary>
    public List<PostModel> Posts { get; set; } = [];
    
    /// <summary>
    /// 用户点赞过的帖子列表
    /// </summary>
    public List<PostModel> LikePosts { get; set; } = [];

    /// <summary>
    /// 用户点赞过的评论列表
    /// </summary>
    public List<CommentModel> LikeComments { get; set; } = [];
    
    /// <summary>
    /// 用户点踩过的帖子列表
    /// </summary>
    public List<PostModel> DislikesPosts { get; set; } = [];

    /// <summary>
    /// 用户点踩过的评论列表
    /// </summary>
    public List<CommentModel> DislikesComments { get; set; } = [];

    /// <summary>
    /// 关注关系：我关注的用户列表
    /// </summary>
    public List<UserModel> Following { get; set; } = [];

    /// <summary>
    /// 关注关系：关注我的用户列表
    /// </summary>
    public List<UserModel> Followers { get; set; } = [];

    /// <summary>
    /// 屏蔽关系：我屏蔽的用户列表
    /// </summary>
    public List<UserModel> BlockedUsers { get; set; } = [];

    /// <summary>
    /// 屏蔽关系：屏蔽我的用户列表
    /// </summary>
    public List<UserModel> BlockedBy { get; set; } = [];
    
    /// <summary>
    /// 教师评价
    /// </summary>
    public List<TeacherCommentModel> TeacherComments { get; set; } = [];

    /// <summary>
    /// 账户创建时间
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// 最后一次登录时间
    /// </summary>
    public DateTime LastLoginAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// 账号是否激活/可用
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// 邮箱是否已通过验证
    /// </summary>
    public bool IsEmailVerified { get; set; }
    
    /// <summary>
    /// 手机号是否已通过验证
    /// </summary>
    public bool IsPhoneVerified { get; set; }

    /// <summary>
    /// 推送设置 (JSON 序列化存储)
    /// </summary>
    [MaxLength(2048)]
    public string? PushSettings { get; set; }

    /// <summary>
    /// 当前推送 Token 所属 Provider (如 jpush / firebase)
    /// </summary>
    [MaxLength(32)]
    public string? PushProvider { get; set; }

    /// <summary>
    /// 移动端推送 Token (如 JPush registrationId)
    /// </summary>
    [MaxLength(2048)]
    public string? PushToken { get; set; }

    /// <summary>
    /// 第三方平台绑定信息
    /// </summary>
    [MaxLength(64)] public string? GithubId { get; set; }
    [MaxLength(64)] public string? GoogleId { get; set; }
    [MaxLength(64)] public string? WeixinId { get; set; }
    [MaxLength(64)] public string? OursId { get; set; }

    /// <summary>
    /// 更新实体属性
    /// </summary>
    public override void Update(DataModel model)
    {
        if (model is not UserModel userModel)
            return;
        Email = userModel.Email;
        Phone = userModel.Phone;
        Password = userModel.Password;
        Name = userModel.Name;
        Role = userModel.Role;
        Avatar = userModel.Avatar;
        Info = userModel.Info;
        IsActive = userModel.IsActive;
        IsEmailVerified = userModel.IsEmailVerified;
        IsPhoneVerified = userModel.IsPhoneVerified;
        PushSettings = userModel.PushSettings;
        PushProvider = userModel.PushProvider;
        PushToken = userModel.PushToken;
        GithubId = userModel.GithubId;
        GoogleId = userModel.GoogleId;
        WeixinId = userModel.WeixinId;
        OursId = userModel.OursId;
    }
}

[Table("posts")]
public class PostModel : DataModel
{
    /// <summary>
    /// 主键 ID
    /// </summary>
    [Key] [Required] [MaxLength(64)] public string Id { get; set; } = "";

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
    /// 发布者用户实体
    /// </summary>
    public UserModel User { get; set; } = null!;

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
    public List<UserModel> LikeUsers { get; set; } = [];

    /// <summary>
    /// 点踩的用户列表
    /// </summary>
    public List<UserModel> DislikeUsers { get; set; } = [];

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

[Table("comments")]
public class CommentModel : DataModel
{
    /// <summary>
    /// 主键 ID
    /// </summary>
    [Key]
    [Required]
    [MaxLength(64)]
    public string Id { get; set; } = "";
    
    /// <summary>
    /// 评论内容
    /// </summary>
    [Required]
    [MaxLength(512)]
    public string Content { get; set; } = "";

    /// <summary>
    /// 图片列表 (JSON 序列化存储)
    /// </summary>
    public List<string> Images { get; set; } = [];

    /// <summary>
    /// 点赞总数
    /// </summary>
    public int Likes { get; set; }

    /// <summary>
    /// 点踩总数
    /// </summary>
    public int Dislikes { get; set; }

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

    /// <summary>
    /// 子评论列表 (用于树形结构)
    /// </summary>
    public List<CommentModel> Comments { get; set; } = [];

    /// <summary>
    /// 评论者用户实体
    /// </summary>
    public UserModel User { get; set; } = null!;
    
    /// <summary>
    /// 点赞的用户列表
    /// </summary>
    public List<UserModel> LikeUsers { get; set; } = [];

    /// <summary>
    /// 点踩的用户列表
    /// </summary>
    public List<UserModel> DislikeUsers { get; set; } = [];

    /// <summary>
    /// 创建时间
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// 更新时间
    /// </summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// 评论者用户 ID
    /// </summary>
    [MaxLength(64)]
    public string UserId { get; set; } = "";
    
    /// <summary>
    /// 所属帖子实体
    /// </summary>
    public PostModel Post { get; set; } = null!;
    
    /// <summary>
    /// 所属帖子 ID
    /// </summary>
    [MaxLength(64)]
    public string PostId { get; set; } = "";
    
    /// <summary>
    /// 父评论 ID (如果是回复)
    /// </summary>
    [MaxLength(64)]
    public string? ParentCommentId { get; set; }
    
    /// <summary>
    /// 父评论实体
    /// </summary>
    public CommentModel? ParentComment { get; set; }
    
    /// <summary>
    /// 更新实体属性
    /// </summary>
    public override void Update(DataModel model)
    {
        if (model is not CommentModel commitModel)
        {
            return;
        }
        
        Id = commitModel.Id;
        Content = commitModel.Content;
        Images = commitModel.Images;
        Likes = commitModel.Likes;
        Dislikes = commitModel.Dislikes;
        IpLocation = commitModel.IpLocation;
        IsReview = commitModel.IsReview;
        AiReason = commitModel.AiReason;
        AiReviewedOn = commitModel.AiReviewedOn;
        ReviewedOn = commitModel.ReviewedOn;
        ReviewedBy = commitModel.ReviewedBy;
    }
}

[Table("post_tags")]
public class PostTagModel : DataModel
{
    [Key] [Required] [MaxLength(64)] public string Id { get; set; } = "";

    [Required] [MaxLength(32)] public string Name { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public override void Update(DataModel model)
    {
        if (model is not PostTagModel tagModel) return;

        Id = tagModel.Id;
        Name = tagModel.Name;
        IsActive = tagModel.IsActive;
        CreatedAt = tagModel.CreatedAt;
        UpdatedAt = tagModel.UpdatedAt;
    }
}

[Table("reports")]
public class ReportModel : DataModel
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString();
    public ReportTargetType TargetType { get; set; }
    [Required, MaxLength(64)] public string TargetId { get; set; } = "";
    [Required, MaxLength(64)] public string ReporterUserId { get; set; } = "";
    [Required, MaxLength(128)] public string ReporterName { get; set; } = "";
    [Required, MaxLength(1024)] public string TargetSummary { get; set; } = "";
    public ReportReason Reason { get; set; }
    [MaxLength(500)] public string? Description { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Pending;
    [MaxLength(64)] public string? ReviewedByUserId { get; set; }
    [MaxLength(500)] public string? ResolutionNote { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public override void Update(DataModel model)
    {
        if (model is not ReportModel report) return;
        Status = report.Status; ReviewedByUserId = report.ReviewedByUserId;
        ResolutionNote = report.ResolutionNote; ReviewedAt = report.ReviewedAt;
    }
}

[Table("sensitive_words")]
public class SensitiveWordModel : DataModel
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(128)]
    public string Word { get; set; } = string.Empty;

    [MaxLength(64)]
    public string Category { get; set; } = "default";

    public bool IsEnabled { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public override void Update(DataModel model)
    {
        if (model is not SensitiveWordModel sensitiveWordModel)
        {
            return;
        }

        Word = sensitiveWordModel.Word;
        Category = sensitiveWordModel.Category;
        IsEnabled = sensitiveWordModel.IsEnabled;
        UpdatedAt = sensitiveWordModel.UpdatedAt;
    }
}

[Table("teacher_comments")]
public class TeacherCommentModel : DataModel
{
    /// <summary>主键</summary>
    [Key]
    [MaxLength(64)]
    public string Key { get; set; } = Guid.NewGuid().ToString();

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
    /// 评论者用户信息
    /// </summary>
    public UserModel User { get; set; } = null!;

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

[Table("notifications")]
public class NotificationModel : DataModel
{
    /// <summary>
    /// 主键 ID
    /// </summary>
    [Key]
    [Required]
    [MaxLength(64)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>
    /// 接收通知的用户 ID
    /// </summary>
    [Required]
    [MaxLength(64)]
    public string UserId { get; set; } = "";
    
    /// <summary>
    /// 接收通知的用户实体
    /// </summary>
    [ForeignKey("UserId")]
    public UserModel User { get; set; } = null!;

    /// <summary>
    /// 通知标题
    /// </summary>
    [Required]
    [MaxLength(128)]
    public string Title { get; set; } = "";

    /// <summary>
    /// 通知正文内容
    /// </summary>
    [Required]
    [MaxLength(1024)]
    public string Content { get; set; } = "";

    /// <summary>
    /// 通知类型
    /// </summary>
    public NotificationType Type { get; set; }

    /// <summary>
    /// 关联的对象 ID (如帖子 ID)
    /// </summary>
    [MaxLength(64)]
    public string? TargetId { get; set; }

    /// <summary>
    /// 结构化参数 (JSON)，用于前端根据 NotificationType 进行多语言渲染
    /// </summary>
    [MaxLength(2048)]
    public string? Params { get; set; }

    /// <summary>
    /// 将数据库中的 JSON 字符串反序列化为强类型参数对象
    /// </summary>
    public NotificationParams? GetParams() =>
        !string.IsNullOrEmpty(Params)
            ? System.Text.Json.JsonSerializer.Deserialize<NotificationParams>(Params)
            : null;

    /// <summary>
    /// 将强类型参数对象序列化为 JSON 字符串写入数据库字段
    /// </summary>
    public void SetParams(NotificationParams? value) =>
        Params = value != null ? System.Text.Json.JsonSerializer.Serialize(value) : null;

    /// <summary>
    /// 是否已读
    /// </summary>
    public bool IsRead { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// 更新实体属性
    /// </summary>
    public override void Update(DataModel model)
    {
        if (model is not NotificationModel notification) return;
        
        IsRead = notification.IsRead;
    }
}
