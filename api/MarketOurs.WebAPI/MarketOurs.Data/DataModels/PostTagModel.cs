using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using MarketOurs.Data.Schools;

namespace MarketOurs.Data.DataModels;

/// <summary>
/// 帖子标签实体模型，对应数据库中的 post_tags 表
/// </summary>
[Table("post_tags")]
public class PostTagModel : DataModel, ISchoolOwned
{
    [Key] [Required] [MaxLength(64)] public string Id { get; set; } = "";

    [Required] [MaxLength(64)] public string SchoolId { get; set; } = "";

    [Required] [MaxLength(32)] public string Name { get; set; } = "";

    /// <summary>规范化名称，由写入校验按 <see cref="Normalize"/> 生成，校内唯一（含已停用标签）。</summary>
    [Required] [MaxLength(128)] public string NormalizedName { get; set; } = "";

    /// <summary>来源模板项；同校同一模板项只建立一次。人工创建的标签为空。</summary>
    [MaxLength(64)] public string? TemplateKey { get; set; }

    public static string Normalize(string name) =>
        name.Trim().Normalize(System.Text.NormalizationForm.FormKC).ToLowerInvariant();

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
