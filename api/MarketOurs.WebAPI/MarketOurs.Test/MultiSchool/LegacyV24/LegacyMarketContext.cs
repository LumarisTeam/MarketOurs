// 冻结副本：旧版 MarketContext（提交 3f577205890f061a157a1fe05d954ed02dfb0e2f）及其 24 个有效迁移。
using System.Reflection;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParadeDB.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.Test.MultiSchool.LegacyV24;

public class LegacyMarketContext(DbContextOptions<LegacyMarketContext> options) : DbContext(options)
{
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.ReplaceService<IMigrationsAssembly, LegacyMigrationsAssembly>();

    public DbSet<UserModel> Users { get; set; }
    public DbSet<PostModel> Posts { get; set; }
    public DbSet<CommentModel> Commits { get; set; }
    public DbSet<NotificationModel> Notifications { get; set; }
    public DbSet<SensitiveWordModel> SensitiveWords { get; set; }
    public DbSet<PostTagModel> PostTags { get; set; }
    public DbSet<ReportModel> Reports { get; set; }
    public DbSet<TeacherCommentModel> TeacherComments { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserModel>()
            .HasMany(u => u.Posts)
            .WithOne(p => p.User)
            .HasForeignKey(p => p.UserId);
        
        modelBuilder.Entity<UserModel>()
            .HasMany(u => u.Comments)
            .WithOne(c => c.User)
            .HasForeignKey(c => c.UserId);

        modelBuilder.Entity<UserModel>()
            .HasMany(u => u.TeacherComments)
            .WithOne(c => c.User)
            .HasForeignKey(c => c.UserId);

        modelBuilder.Entity<PostModel>()
            .HasMany(x => x.Comments)
            .WithOne(x => x.Post)
            .HasForeignKey(x => x.PostId);

        modelBuilder.Entity<PostModel>()
            .HasOne(x => x.Tag)
            .WithMany()
            .HasForeignKey(x => x.TagId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<PostModel>()
            .HasMany(x => x.LikeUsers)
            .WithMany(x => x.LikePosts);

        modelBuilder.Entity<PostModel>()
            .HasMany(x => x.DislikeUsers)
            .WithMany(x => x.DislikesPosts);

        modelBuilder.Entity<CommentModel>()
            .HasOne(x => x.User)
            .WithMany(x => x.Comments)
            .HasForeignKey(x => x.UserId);

        modelBuilder.Entity<CommentModel>()
            .HasMany(x => x.LikeUsers)
            .WithMany(x => x.LikeComments);

        modelBuilder.Entity<CommentModel>()
            .HasMany(x => x.DislikeUsers)
            .WithMany(x => x.DislikesComments);

        modelBuilder.Entity<CommentModel>()
            .HasMany(x => x.Comments)
            .WithOne(x => x.ParentComment)
            .HasForeignKey(x => x.ParentCommentId)
            .OnDelete(DeleteBehavior.Cascade);

        // 关注关系 (User ↔ User)
        modelBuilder.Entity<UserModel>()
            .HasMany(u => u.Following)
            .WithMany(u => u.Followers)
            .UsingEntity(j => j.ToTable("user_follows"));

        // 屏蔽关系 (User ↔ User)
        modelBuilder.Entity<UserModel>()
            .HasMany(u => u.BlockedUsers)
            .WithMany(u => u.BlockedBy)
            .UsingEntity(j => j.ToTable("user_blocks"));

        modelBuilder.Entity<SensitiveWordModel>()
            .HasIndex(x => x.Word)
            .IsUnique();

        modelBuilder.Entity<PostTagModel>()
            .HasIndex(x => x.Name)
            .IsUnique();

        modelBuilder.Entity<UserModel>()
            .HasIndex(x => x.Email);

        modelBuilder.Entity<UserModel>()
            .HasIndex(x => x.Phone);

        modelBuilder.Entity<UserModel>()
            .HasIndex(x => x.GithubId);

        modelBuilder.Entity<UserModel>()
            .HasIndex(x => x.GoogleId);

        modelBuilder.Entity<UserModel>()
            .HasIndex(x => x.WeixinId);

        modelBuilder.Entity<UserModel>()
            .HasIndex(x => x.OursId);

        // 帖子列表查询：WHERE IsReview ORDER BY CreatedAt DESC
        // 复合索引覆盖筛选 + 排序，避免全表扫描与排序
        modelBuilder.Entity<PostModel>()
            .HasIndex(x => new { x.IsReview, x.CreatedAt });

        modelBuilder.Entity<PostModel>()
            .HasIndex(x => x.TagId);

        modelBuilder.Entity<PostModel>()
            .HasIndex(x => new { x.UserId, x.CreatedAt });

        modelBuilder.Entity<PostModel>()
            .HasIndex(x => new { x.IsReview, x.TagId, x.CreatedAt });
        modelBuilder.Entity<PostModel>()
            .Property(x => x.AiReason)
            .HasMaxLength(1024);
        modelBuilder.Entity<PostModel>()
            .Property(x => x.ReviewedBy)
            .HasMaxLength(64);

        // ParadeDB BM25 全文索引：标题/内容按中文分词，IsReview/TagId 用于过滤，CreatedAt 用于排序
        modelBuilder.Entity<PostModel>()
            .HasParadeDbIndex("posts_search_idx", e => e.Id)
            .HasField(e => e.Title, Tokenizer.ChineseCompatible())
            .HasField(e => e.Content, Tokenizer.ChineseCompatible())
            .HasField(e => e.IsReview)
            .HasField(e => e.TagId)
            .HasField(e => e.CreatedAt);

        // 评论查询：WHERE PostId（详情页加载评论的热路径）
        modelBuilder.Entity<CommentModel>()
            .HasIndex(x => x.PostId);

        modelBuilder.Entity<CommentModel>()
            .HasIndex(x => new { x.PostId, x.IsReview });

        // 评论审核 + 排序辅助
        modelBuilder.Entity<CommentModel>()
            .HasIndex(x => new { x.IsReview, x.CreatedAt });
        modelBuilder.Entity<CommentModel>()
            .Property(x => x.AiReason)
            .HasMaxLength(1024);
        modelBuilder.Entity<CommentModel>()
            .Property(x => x.ReviewedBy)
            .HasMaxLength(64);

        modelBuilder.Entity<ReportModel>()
            .HasIndex(x => new { x.ReporterUserId, x.TargetType, x.TargetId })
            .IsUnique();
        modelBuilder.Entity<ReportModel>()
            .HasIndex(x => new { x.Status, x.CreatedAt });

        // 教师评价（校园集市）
        modelBuilder.Entity<TeacherCommentModel>(entity =>
        {
            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => e.TeacherName);
            entity.HasIndex(e => new { e.CourseName, e.IsReview, e.CreatedOn });
            entity.HasIndex(e => e.IsReview);
            entity.HasIndex(e => new { e.TeacherName, e.IsReview });
            entity.Property(e => e.CreatedOn).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Star).HasDefaultValue(5);
            entity.Property(e => e.IsReview).HasDefaultValue(false);

            // ParadeDB BM25 全文索引，教师姓名/课程名按中文分词，IsReview/CreatedOn 用于过滤与排序
            entity.HasParadeDbIndex("teacher_comments_search_idx", e => e.Key)
                .HasField(e => e.TeacherName, Tokenizer.ChineseCompatible())
                .HasField(e => e.CourseName, Tokenizer.ChineseCompatible())
                .HasField(e => e.IsReview)
                .HasField(e => e.CreatedOn);
        });
    }
}

/// <summary>只暴露到 AddCourseCommentIndex 为止的旧迁移，执行的是仓库中原样的迁移类。</summary>
public sealed class LegacyMigrationsAssembly : IMigrationsAssembly
{
    public IReadOnlyDictionary<string, TypeInfo> Migrations { get; } = typeof(MarketOurs.Data.MarketContext).Assembly
        .DefinedTypes
        .Where(t => t.IsSubclassOf(typeof(Migration)) &&
                    t.GetCustomAttribute<DbContextAttribute>()?.ContextType == typeof(MarketOurs.Data.MarketContext))
        .Select(t => (Id: t.GetCustomAttribute<MigrationAttribute>()?.Id, Type: t))
        .Where(t => t.Id != null && string.CompareOrdinal(t.Id, SchoolSchema.LegacyBaselineMigration) <= 0)
        .OrderBy(t => t.Id, StringComparer.Ordinal)
        .ToDictionary(t => t.Id!, t => t.Type);

    public ModelSnapshot? ModelSnapshot => null;
    public Assembly Assembly => typeof(MarketOurs.Data.MarketContext).Assembly;

    public string? FindMigrationId(string nameOrId) => Migrations.Keys.FirstOrDefault(id =>
        string.Equals(id, nameOrId, StringComparison.OrdinalIgnoreCase) ||
        id.EndsWith("_" + nameOrId, StringComparison.OrdinalIgnoreCase));

    public Migration CreateMigration(TypeInfo migrationClass, string activeProvider)
    {
        var migration = (Migration)Activator.CreateInstance(migrationClass.AsType())!;
        migration.ActiveProvider = activeProvider;
        return migration;
    }
}
