using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MarketOurs.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.Data;

public partial class MarketContext : DbContext
{
    public MarketContext(DbContextOptions<MarketContext> options) : base(options)
    {
    }

    public DbSet<UserModel> Users { get; set; }
    public DbSet<PostModel> Posts { get; set; }
    public DbSet<CommentModel> Commits { get; set; }
    public DbSet<NotificationModel> Notifications { get; set; }
    public DbSet<SensitiveWordModel> SensitiveWords { get; set; }
    public DbSet<PostTagModel> PostTags { get; set; }
    public DbSet<ReportModel> Reports { get; set; }
    public DbSet<TeacherCommentModel> TeacherComments { get; set; }

    public DbSet<SchoolModel> Schools { get; set; }
    public DbSet<SchoolMemberModel> SchoolMembers { get; set; }
    public DbSet<ExternalIdentityModel> ExternalIdentities { get; set; }
    public DbSet<PlatformRoleModel> PlatformRoles { get; set; }
    public DbSet<SchoolInviteModel> SchoolInvites { get; set; }
    public DbSet<SchoolInviteUseModel> SchoolInviteUses { get; set; }
    public DbSet<TransferRequestModel> TransferRequests { get; set; }
    public DbSet<AuditEventModel> AuditEvents { get; set; }
    public DbSet<AttachmentModel> Attachments { get; set; }
    public DbSet<AttachmentReferenceModel> AttachmentReferences { get; set; }
    public DbSet<SchoolEventModel> SchoolEvents { get; set; }
    public DbSet<DeviceBindingModel> DeviceBindings { get; set; }
    public DbSet<SchoolJoinRequestModel> SchoolJoinRequests { get; set; }
    public DbSet<SchoolEnrollmentModel> SchoolEnrollments { get; set; }
    public DbSet<PlatformOperationModel> PlatformOperations { get; set; }
    public DbSet<SchoolProvisioningOperationModel> ProvisioningOperations { get; set; }
    public DbSet<AccountAppealModel> AccountAppeals { get; set; }
    public DbSet<PostLikeModel> PostLikes { get; set; }
    public DbSet<PostDislikeModel> PostDislikes { get; set; }
    public DbSet<CommentLikeModel> CommentLikes { get; set; }
    public DbSet<CommentDislikeModel> CommentDislikes { get; set; }
    public DbSet<MemberFollowModel> MemberFollows { get; set; }
    public DbSet<MemberBlockModel> MemberBlocks { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigurePlatform(modelBuilder);
        ConfigureSchoolData(modelBuilder);
        ConfigureRelations(modelBuilder);
        ConfigureMigrationEvidence(modelBuilder);
        ConfigureSchoolIsolation(modelBuilder);
    }
}

[Serializable]
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MarketContext>
{
    public MarketContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<MarketContext>();
        optionsBuilder.UseNpgsql("Host=localhost;Database=marketours_design;Username=postgres;Password=postgres",
            o => o.UseParadeDb());
        return new MarketContext(optionsBuilder.Options);
    }
}

public static class DataTool
{
    /// <summary>
    /// 使用BCrypt进行密码加密。如果输入为 null，则视为内容为空字符串。
    /// </summary>
    /// <param name="s">密码</param>
    /// <returns>加密后的哈希值</returns>
    public static string StringToHash(this string? s)
    {
        return BCrypt.Net.BCrypt.HashPassword(s ?? string.Empty, workFactor: 12); // 工作因子为 12 ，可自行调整
    }

    /// <summary>
    /// 检测密码是否匹配，兼容老的 MD5 加密 和 新的 BCrypt 加密
    /// </summary>
    /// <param name="password">密码原文</param>
    /// <param name="hashPassword">加密之后的密码，一般从数据库中提取出来</param>
    /// <returns></returns>
    public static bool IsOk(string password, string hashPassword)
    {
        if (hashPassword.Length > 32 || hashPassword.StartsWith("$2")) // 检测是否为 BCrypt 加密
        {
            return BCrypt.Net.BCrypt.Verify(password, hashPassword);
        }

        return ToMd5Hash(password) == hashPassword;
    }

    /// <summary>
    /// 使用 MD5 进行加密，多使用于一般的Id生成
    /// </summary>
    /// <param name="s"></param>
    /// <returns></returns>
    public static string ToMd5Hash(string s)
    {
        var data = Encoding.UTF8.GetBytes(s);
        var hash = MD5.HashData(data);
        var hashStringBuilder = new StringBuilder();
        foreach (var t in hash)
            hashStringBuilder.Append(t.ToString("x2"));
        return hashStringBuilder.ToString();
    }

    public static string GetProperties<T>(T t)
    {
        var builder = new StringBuilder();
        if (t == null) return builder.ToString();

        var properties = t.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public);

        if (properties.Length <= 0) return builder.ToString();

        foreach (var item in properties)
        {
            var name = item.Name;
            var value = item.GetValue(t, null);
            if (item.PropertyType.IsValueType || item.PropertyType.Name.StartsWith("String"))
            {
                builder.Append($"{name}:{value ?? "null"},");
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// 检测是否为加密之后的数据
    /// </summary>
    /// <param name="modelPasswordHash"></param>
    /// <returns></returns>
    public static bool IsValidHash(string modelPasswordHash)
    {
        return modelPasswordHash.Length >= 32;
    }
}

public abstract class DataModel
{
    public override string ToString() => $"{GetType()} : {DataTool.GetProperties(this)}; Guid: {Guid.NewGuid():N}";

    /// <summary>
    /// 获取 Hash 字符串，通过 ToString
    /// </summary>
    /// <returns></returns>
    public string GetHashKey() => DataTool.ToMd5Hash(ToString());

    /// <summary>
    /// 更新数据
    /// </summary>
    public abstract void Update(DataModel model);
}
