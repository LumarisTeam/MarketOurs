using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace MarketOurs.Data;

/// <summary>表、复合外键与索引映射。所有校内关系都以 SchoolId 开头的复合键约束。</summary>
public partial class MarketContext
{
    /// <summary>有效校籍：每个账号最多一条 Active 或 Suspended 成员记录。</summary>
    private const string CurrentMembershipFilter = "\"Status\" IN ('Active', 'Suspended')";

    private static void ConfigurePlatform(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserModel>(entity =>
        {
            entity.HasIndex(x => x.Email);
            entity.HasIndex(x => x.Phone);
            entity.HasIndex(x => x.GithubId);
            entity.HasIndex(x => x.GoogleId);
            entity.HasIndex(x => x.WeixinId);
            entity.HasIndex(x => x.OursId);
        });

        modelBuilder.Entity<SchoolModel>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.StatusBeforeSuspension).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.ReadPolicy).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.JoinPolicy).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.ProvisioningStatus).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => x.Slug).IsUnique();
            entity.HasData(XauatSchool.Seed());
        });

        modelBuilder.Entity<ExternalIdentityModel>(entity =>
        {
            entity.HasIndex(x => new { x.Namespace, x.Subject }).IsUnique();
            entity.HasOne<UserModel>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlatformRoleModel>(entity =>
        {
            entity.Property(x => x.Role).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(x => new { x.AccountId, x.Role }).IsUnique().HasFilter("\"RevokedAt\" IS NULL");
            entity.HasOne<UserModel>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TransferRequestModel>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => x.AccountId).IsUnique().HasFilter("\"Status\" = 'Pending'")
                .HasDatabaseName("IX_transfer_requests_AccountId_pending");
            entity.HasOne<UserModel>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolMemberModel>().WithMany()
                .HasForeignKey(x => new { x.SourceSchoolId, x.SourceMemberId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.TargetSchoolId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditEventModel>(entity =>
        {
            entity.Property(x => x.Result).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.SchoolId, x.CreatedAt });
            entity.HasIndex(x => x.OperationId);
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureSchoolData(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SchoolJoinRequestModel>(entity =>
        {
            entity.HasIndex(x => new { x.SchoolId, x.AccountId }).IsUnique();
            entity.HasIndex(x => new { x.SchoolId, x.Rejected, x.CreatedAt });
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<UserModel>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SchoolEnrollmentModel>(entity =>
        {
            entity.HasKey(x => new { x.SchoolId, x.RequestId });
            entity.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlatformOperationModel>()
            .HasIndex(x => new { x.ActorAccountId, x.Command, x.TargetId, x.IdempotencyKey }).IsUnique();

        modelBuilder.Entity<SchoolProvisioningOperationModel>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.SchoolId, x.CreatedAt });
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AccountAppealModel>(entity =>
        {
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.AccountId, x.CreatedAt });
            entity.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SchoolMemberModel>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.JoinSource).HasConversion<string>().HasMaxLength(16);
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.HasIndex(x => new { x.SchoolId, x.AccountId }).IsUnique();
            entity.HasIndex(x => x.AccountId).IsUnique().HasFilter(CurrentMembershipFilter)
                .HasDatabaseName("IX_school_members_AccountId_current");
            entity.HasIndex(x => new { x.SchoolId, x.Status, x.JoinedAt });
            entity.HasOne(x => x.School).WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SchoolInviteModel>(entity =>
        {
            entity.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(16);
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.HasIndex(x => x.CodeDigest).IsUnique();
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SchoolInviteUseModel>(entity =>
        {
            entity.HasKey(x => new { x.InviteId, x.AccountId });
            entity.HasIndex(x => new { x.SchoolId, x.RequestId }).IsUnique();
            entity.HasOne<SchoolInviteModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.InviteId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<UserModel>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AttachmentModel>(entity =>
        {
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.HasIndex(x => new { x.SchoolId, x.ObjectKeyHash }).IsUnique();
            entity.HasIndex(x => new { x.SchoolId, x.Status, x.ExpiresAt });
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AttachmentReferenceModel>(entity =>
        {
            entity.HasKey(x => new { x.AttachmentId, x.OwnerType, x.OwnerId, x.Position });
            entity.HasIndex(x => new { x.SchoolId, x.OwnerType, x.OwnerId });
            entity.HasOne<AttachmentModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.AttachmentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SchoolEventModel>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => new { x.SchoolId, x.DedupKey }).IsUnique();
            entity.HasIndex(x => new { x.SchoolId, x.Status, x.CreatedAt });
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DeviceBindingModel>(entity =>
        {
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => new { x.SchoolId, x.MemberId });
            entity.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PostTagModel>(entity =>
        {
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.HasIndex(x => new { x.SchoolId, x.NormalizedName }).IsUnique();
            entity.HasIndex(x => new { x.SchoolId, x.TemplateKey }).IsUnique().HasFilter("\"TemplateKey\" IS NOT NULL");
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SensitiveWordModel>(entity =>
        {
            entity.HasIndex(x => new { x.SchoolId, x.Word }).IsUnique();
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PostModel>(entity =>
        {
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.HasOne(x => x.Member).WithMany(x => x.Posts)
                .HasForeignKey(x => new { x.SchoolId, x.UserId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            // 删除标签须先在本校解除 TagId：数据库拒绝级联，避免复合外键把 SchoolId 一并置空。
            entity.HasOne(x => x.Tag).WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.TagId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);

            // 帖子列表：先限学校与审核状态，再按时间与主键稳定排序。
            entity.HasIndex(x => new { x.SchoolId, x.IsReview, x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.SchoolId, x.IsReview, x.TagId, x.CreatedAt });
            entity.HasIndex(x => new { x.SchoolId, x.UserId, x.CreatedAt });
            entity.Property(x => x.AiReason).HasMaxLength(1024);
            entity.Property(x => x.ReviewedBy).HasMaxLength(64);

            // ParadeDB BM25 全文索引：标题/内容按中文分词，其余字段用于过滤与排序
            entity.HasParadeDbIndex("posts_search_idx", e => e.Id)
                .HasField(e => e.Title, Tokenizer.ChineseCompatible())
                .HasField(e => e.Content, Tokenizer.ChineseCompatible())
                .HasField(e => e.IsReview)
                .HasField(e => e.TagId)
                .HasField(e => e.CreatedAt)
                .HasField(e => e.SchoolId);
        });

        modelBuilder.Entity<CommentModel>(entity =>
        {
            entity.HasAlternateKey(x => new { x.SchoolId, x.Id });
            entity.HasAlternateKey(x => new { x.SchoolId, x.PostId, x.Id });
            entity.HasOne(x => x.Member).WithMany(x => x.Comments)
                .HasForeignKey(x => new { x.SchoolId, x.UserId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Post).WithMany(x => x.Comments)
                .HasForeignKey(x => new { x.SchoolId, x.PostId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            // 父评论必须同校且同帖。
            entity.HasOne(x => x.ParentComment).WithMany(x => x.Comments)
                .HasForeignKey(x => new { x.SchoolId, x.PostId, x.ParentCommentId })
                .HasPrincipalKey(x => new { x.SchoolId, x.PostId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => new { x.SchoolId, x.PostId, x.IsReview });
            entity.HasIndex(x => new { x.SchoolId, x.IsReview, x.CreatedAt });
            entity.Property(x => x.AiReason).HasMaxLength(1024);
            entity.Property(x => x.ReviewedBy).HasMaxLength(64);
        });

        modelBuilder.Entity<NotificationModel>(entity =>
        {
            entity.HasOne(x => x.Member).WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.UserId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => new { x.SchoolId, x.UserId, x.CreatedAt });
        });

        modelBuilder.Entity<ReportModel>(entity =>
        {
            entity.HasIndex(x => new { x.SchoolId, x.ReporterUserId, x.TargetType, x.TargetId }).IsUnique();
            entity.HasIndex(x => new { x.SchoolId, x.Status, x.CreatedAt });
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.ReporterMemberId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.ReviewerMemberId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        // 教师评价（校园集市）
        modelBuilder.Entity<TeacherCommentModel>(entity =>
        {
            entity.HasOne(x => x.Member).WithMany()
                .HasForeignKey(x => new { x.SchoolId, x.UserId })
                .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.SchoolId, e.IsReview, e.CreatedOn });
            entity.HasIndex(e => new { e.SchoolId, e.TeacherName, e.IsReview });
            entity.HasIndex(e => new { e.SchoolId, e.CourseName, e.IsReview, e.CreatedOn });
            entity.Property(e => e.CreatedOn).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.Star).HasDefaultValue(5);
            entity.Property(e => e.IsReview).HasDefaultValue(false);

            // ParadeDB BM25 全文索引，教师姓名/课程名按中文分词，其余字段用于过滤与排序
            entity.HasParadeDbIndex("teacher_comments_search_idx", e => e.Key)
                .HasField(e => e.TeacherName, Tokenizer.ChineseCompatible())
                .HasField(e => e.CourseName, Tokenizer.ChineseCompatible())
                .HasField(e => e.IsReview)
                .HasField(e => e.CreatedOn)
                .HasField(e => e.SchoolId);
        });
    }

    /// <summary>六张历史关联表：保留表名、列名与主键，两端改为同校复合外键。</summary>
    private static void ConfigureRelations(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PostModel>().HasMany(x => x.LikeUsers).WithMany(x => x.LikePosts)
            .UsingEntity<PostLikeModel>(
                r => r.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne<PostModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.PostId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                j =>
                {
                    j.ToTable("PostModelUserModel").HasKey(x => new { x.PostId, x.MemberId });
                    j.Property(x => x.PostId).HasColumnName("LikePostsId");
                    j.Property(x => x.MemberId).HasColumnName("LikeUsersId");
                });

        modelBuilder.Entity<PostModel>().HasMany(x => x.DislikeUsers).WithMany(x => x.DislikesPosts)
            .UsingEntity<PostDislikeModel>(
                r => r.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne<PostModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.PostId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                j =>
                {
                    j.ToTable("PostModelUserModel1").HasKey(x => new { x.MemberId, x.PostId });
                    j.Property(x => x.PostId).HasColumnName("DislikesPostsId");
                    j.Property(x => x.MemberId).HasColumnName("DislikeUsersId");
                });

        modelBuilder.Entity<CommentModel>().HasMany(x => x.LikeUsers).WithMany(x => x.LikeComments)
            .UsingEntity<CommentLikeModel>(
                r => r.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne<CommentModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.CommentId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                j =>
                {
                    j.ToTable("CommentModelUserModel").HasKey(x => new { x.CommentId, x.MemberId });
                    j.Property(x => x.CommentId).HasColumnName("LikeCommentsId");
                    j.Property(x => x.MemberId).HasColumnName("LikeUsersId");
                });

        modelBuilder.Entity<CommentModel>().HasMany(x => x.DislikeUsers).WithMany(x => x.DislikesComments)
            .UsingEntity<CommentDislikeModel>(
                r => r.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.MemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne<CommentModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.CommentId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                j =>
                {
                    j.ToTable("CommentModelUserModel1").HasKey(x => new { x.MemberId, x.CommentId });
                    j.Property(x => x.CommentId).HasColumnName("DislikesCommentsId");
                    j.Property(x => x.MemberId).HasColumnName("DislikeUsersId");
                });

        modelBuilder.Entity<SchoolMemberModel>().HasMany(x => x.Following).WithMany(x => x.Followers)
            .UsingEntity<MemberFollowModel>(
                r => r.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.ToMemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.FromMemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                j =>
                {
                    j.ToTable("user_follows").HasKey(x => new { x.FromMemberId, x.ToMemberId });
                    j.Property(x => x.FromMemberId).HasColumnName("FollowersId");
                    j.Property(x => x.ToMemberId).HasColumnName("FollowingId");
                });

        modelBuilder.Entity<SchoolMemberModel>().HasMany(x => x.BlockedUsers).WithMany(x => x.BlockedBy)
            .UsingEntity<MemberBlockModel>(
                r => r.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.ToMemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne<SchoolMemberModel>().WithMany().HasForeignKey(x => new { x.SchoolId, x.FromMemberId })
                    .HasPrincipalKey(x => new { x.SchoolId, x.Id }).OnDelete(DeleteBehavior.Cascade),
                j =>
                {
                    j.ToTable("user_blocks").HasKey(x => new { x.FromMemberId, x.ToMemberId });
                    j.Property(x => x.FromMemberId).HasColumnName("BlockedById");
                    j.Property(x => x.ToMemberId).HasColumnName("BlockedUsersId");
                });
    }

    private static void ConfigureMigrationEvidence(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SchoolBackfillBatchModel>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.HasOne<SchoolModel>().WithMany().HasForeignKey(x => x.SchoolId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<SchoolBackfillCheckpointModel>().HasKey(x => new { x.BatchId, x.Step });
        modelBuilder.Entity<SchoolBackfillBaselineModel>()
            .HasKey(x => new { x.BatchId, x.TableName, x.Key1, x.Key2 });
        modelBuilder.Entity<SchoolChangeLogModel>(entity =>
        {
            entity.HasIndex(x => x.ProcessedBatchId);
            entity.HasIndex(x => new { x.TableName, x.Key1, x.Key2, x.Seq });
        });
        modelBuilder.Entity<SchoolReconciliationReportModel>().HasIndex(x => new { x.BatchId, x.RunNumber }).IsUnique();
    }
}
