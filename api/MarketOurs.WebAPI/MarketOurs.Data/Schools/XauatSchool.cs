using System.Security.Cryptography;
using System.Text;
using MarketOurs.Data.DataModels;

namespace MarketOurs.Data.Schools;

/// <summary>
/// 西安建筑科技大学（历史数据唯一归属）的固定标识。
/// Id 是编译期常量，与 slug 双重校验；它由固定命名空间与 slug 确定性推导，不含时间、随机数或任何身份信息。
/// 该值已写入迁移，永不修改。
/// </summary>
public static class XauatSchool
{
    public const string Id = "sch_407ae6932065ba50da0044dd090d3973";
    public const string Slug = "xauat";
    public const string Name = "西安建筑科技大学";
    public const string DerivationNamespace = "marketours:school:v1:";

    /// <summary>按固定命名空间重新推导 Id，仅用于核对常量未被误改。</summary>
    public static string Derive(string slug) => "sch_" + Convert
        .ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(DerivationNamespace + slug)))[..32];

    /// <summary>slug 与 Id 必须同时匹配；任一不符都视为冲突。</summary>
    public static bool Matches(string? id, string? slug) =>
        string.Equals(id, Id, StringComparison.Ordinal) && string.Equals(slug, Slug, StringComparison.Ordinal);

    internal static SchoolModel Seed() => new()
    {
        Id = Id,
        Slug = Slug,
        Name = Name,
        Status = SchoolStatus.Active,
        ReadPolicy = SchoolReadPolicy.Public,
        JoinPolicy = SchoolJoinPolicy.Open,
        ProvisioningStatus = SchoolProvisioningStatus.Ready,
        PolicyVersion = 1,
        Version = 1,
        CreatedAt = new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc),
        UpdatedAt = new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc)
    };
}
