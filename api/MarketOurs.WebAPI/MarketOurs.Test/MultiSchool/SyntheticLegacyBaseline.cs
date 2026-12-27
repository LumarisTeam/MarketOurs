using System.Diagnostics;
using MarketOurs.Data;
using MarketOurs.Data.DataModels;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
// 本基线验证的是 24 个旧迁移的结构；模型固定为冻结副本，不随多校迁移变化。
using MarketContext = MarketOurs.Test.MultiSchool.LegacyV24.LegacyMarketContext;
using UserModel = MarketOurs.Test.MultiSchool.LegacyV24.UserModel;
using PostModel = MarketOurs.Test.MultiSchool.LegacyV24.PostModel;
using PostTagModel = MarketOurs.Test.MultiSchool.LegacyV24.PostTagModel;
using CommentModel = MarketOurs.Test.MultiSchool.LegacyV24.CommentModel;
using TeacherCommentModel = MarketOurs.Test.MultiSchool.LegacyV24.TeacherCommentModel;
using SensitiveWordModel = MarketOurs.Test.MultiSchool.LegacyV24.SensitiveWordModel;
using ReportModel = MarketOurs.Test.MultiSchool.LegacyV24.ReportModel;
using NotificationModel = MarketOurs.Test.MultiSchool.LegacyV24.NotificationModel;

namespace MarketOurs.Test.MultiSchool;

/// <summary>
/// M0 / T01 纯合成旧库基线生成器与对账工具。
/// 严格使用真实 EF Core 迁移（MigrateAsync）构建 SQLite 旧库，禁止使用 EnsureCreated。
/// 不读取任何 .env、Data.db 或真实用户/生产数据；仅用于本地可重现基线演练，不能代替正式生产脱敏副本验收。
/// </summary>
public static class SyntheticLegacyBaseline
{
    public const string DefaultBaselineSchoolSlug = "xauat";

    public static readonly DateTime FixedBaselineTimestamp = new(2026, 11, 15, 8, 0, 0, DateTimeKind.Utc);

    public static readonly string[] ExpectedLegacyTables =
    [
        "users",
        "posts",
        "comments",
        "post_tags",
        "teacher_comments",
        "reports",
        "notifications",
        "sensitive_words",
        "PostModelUserModel",
        "PostModelUserModel1",
        "CommentModelUserModel",
        "CommentModelUserModel1",
        "user_follows",
        "user_blocks"
    ];

    public static readonly string[] LegacyTagNames =
    [
        "数码科技",
        "生活闲聊",
        "八卦吐槽",
        "恋爱交友",
        "二手闲置",
        "校园生活"
    ];

    // 固定合成旧账号 ID（覆盖活跃、旧 Admin、旧 School、禁用、无邮箱、OAuth 变体）
    public const string UserA1Id = "legacy-u-a1";
    public const string UserAdminId = "legacy-u-admin";
    public const string UserSchoolRoleId = "legacy-u-school-role";
    public const string UserDisabledId = "legacy-u-disabled";
    public const string UserNoEmailId = "legacy-u-no-email";
    public const string UserOAuthId = "legacy-u-oauth";

    public const string PostApproved1Id = "legacy-p-001";
    public const string PostApproved2Id = "legacy-p-002";
    public const string PostPendingId = "legacy-p-003";
    public const string PostByDisabledUserId = "legacy-p-004";

    public const string CommentRootId = "legacy-c-001";
    public const string CommentReplyId = "legacy-c-002";
    public const string CommentPendingId = "legacy-c-003";

    public const string DeletedTargetAnomalyId = "legacy-deleted-post-404";

    public static DbContextOptions<MarketContext> CreateSqliteOptions(string sqlitePath)
    {
        return new DbContextOptionsBuilder<MarketContext>()
            .UseSqlite($"Data Source={sqlitePath};Foreign Keys=True")
            // 与 Program.cs SQLite 模式一致：迁移快照由 Npgsql 生成，忽略跨 Provider 的 PendingModelChangesWarning
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
    }

    /// <summary>
    /// 通过真实 EF Core 迁移创建 SQLite 旧库并写入确定性合成旧数据。
    /// </summary>
    public static async Task<LegacyDatabaseBuildResult> CreateMigratedDatabaseAsync(string sqlitePath)
    {
        var directory = Path.GetDirectoryName(sqlitePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(sqlitePath))
        {
            File.Delete(sqlitePath);
        }

        var options = CreateSqliteOptions(sqlitePath);
        await using var context = new MarketContext(options);

        // 严禁 EnsureCreated：必须执行真实迁移
        await context.Database.MigrateAsync();

        var allMigrations = context.Database.GetMigrations().ToList();
        var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync()).ToList();
        var pendingMigrations = (await context.Database.GetPendingMigrationsAsync()).ToList();

        await SeedDeterministicSyntheticDataAsync(context);

        return new LegacyDatabaseBuildResult(
            sqlitePath,
            allMigrations,
            appliedMigrations,
            pendingMigrations);
    }

    /// <summary>
    /// 使用 SQLite 在线备份 API 执行备份与恢复演练，并返回耗时与完整性检查结果。
    /// </summary>
    public static async Task<LegacyBackupRestoreResult> BackupAndRestoreAsync(
        string sourcePath,
        string backupPath,
        string restoredPath)
    {
        var sw = Stopwatch.StartNew();

        EnsureParentDirectory(backupPath);
        EnsureParentDirectory(restoredPath);

        if (File.Exists(backupPath)) File.Delete(backupPath);
        if (File.Exists(restoredPath)) File.Delete(restoredPath);

        await using (var source = new SqliteConnection($"Data Source={sourcePath};Mode=ReadOnly"))
        await using (var backup = new SqliteConnection($"Data Source={backupPath}"))
        {
            await source.OpenAsync();
            await backup.OpenAsync();
            source.BackupDatabase(backup);
        }

        var backupElapsedMs = sw.ElapsedMilliseconds;
        sw.Restart();

        await using (var backup = new SqliteConnection($"Data Source={backupPath};Mode=ReadOnly"))
        await using (var restored = new SqliteConnection($"Data Source={restoredPath}"))
        {
            await backup.OpenAsync();
            await restored.OpenAsync();
            backup.BackupDatabase(restored);
        }

        var restoreElapsedMs = sw.ElapsedMilliseconds;

        var integrityStatus = await RunPragmaIntegrityCheckAsync(restoredPath);
        var foreignKeyViolations = await RunPragmaForeignKeyCheckAsync(restoredPath);

        return new LegacyBackupRestoreResult(
            sourcePath,
            backupPath,
            restoredPath,
            backupElapsedMs,
            restoreElapsedMs,
            integrityStatus,
            foreignKeyViolations);
    }

    /// <summary>
    /// 采集 14 张旧表主键、6 张关系表有向键、评论同帖父子一致性、用户变体统计、附件清单及已知异常。
    /// </summary>
    public static async Task<LegacyReconciliationSnapshot> CaptureReconciliationSnapshotAsync(string sqlitePath)
    {
        await using var conn = new SqliteConnection($"Data Source={sqlitePath};Mode=ReadOnly");
        await conn.OpenAsync();

        var existingTables = await QuerySingleColumnAsync(
            conn,
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name");

        var appliedMigrations = await QuerySingleColumnAsync(
            conn,
            "SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\"");

        var tablePrimaryKeys = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["users"] = await QuerySingleColumnAsync(conn, "SELECT \"id\" FROM \"users\" ORDER BY \"id\""),
            ["posts"] = await QuerySingleColumnAsync(conn, "SELECT \"Id\" FROM \"posts\" ORDER BY \"Id\""),
            ["comments"] = await QuerySingleColumnAsync(conn, "SELECT \"Id\" FROM \"comments\" ORDER BY \"Id\""),
            ["post_tags"] = await QuerySingleColumnAsync(conn, "SELECT \"Id\" FROM \"post_tags\" ORDER BY \"Id\""),
            ["teacher_comments"] = await QuerySingleColumnAsync(conn, "SELECT \"Key\" FROM \"teacher_comments\" ORDER BY \"Key\""),
            ["reports"] = await QuerySingleColumnAsync(conn, "SELECT \"Id\" FROM \"reports\" ORDER BY \"Id\""),
            ["notifications"] = await QuerySingleColumnAsync(conn, "SELECT \"Id\" FROM \"notifications\" ORDER BY \"Id\""),
            ["sensitive_words"] = await QuerySingleColumnAsync(conn, "SELECT \"Id\" FROM \"sensitive_words\" ORDER BY \"Id\"")
        };

        var relationshipKeys = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["PostModelUserModel"] = await QueryTupleColumnAsync(conn, "SELECT \"LikePostsId\", \"LikeUsersId\" FROM \"PostModelUserModel\" ORDER BY 1, 2"),
            ["PostModelUserModel1"] = await QueryTupleColumnAsync(conn, "SELECT \"DislikeUsersId\", \"DislikesPostsId\" FROM \"PostModelUserModel1\" ORDER BY 1, 2"),
            ["CommentModelUserModel"] = await QueryTupleColumnAsync(conn, "SELECT \"LikeCommentsId\", \"LikeUsersId\" FROM \"CommentModelUserModel\" ORDER BY 1, 2"),
            ["CommentModelUserModel1"] = await QueryTupleColumnAsync(conn, "SELECT \"DislikeUsersId\", \"DislikesCommentsId\" FROM \"CommentModelUserModel1\" ORDER BY 1, 2"),
            ["user_follows"] = await QueryTupleColumnAsync(conn, "SELECT \"FollowersId\", \"FollowingId\" FROM \"user_follows\" ORDER BY 1, 2"),
            ["user_blocks"] = await QueryTupleColumnAsync(conn, "SELECT \"BlockedById\", \"BlockedUsersId\" FROM \"user_blocks\" ORDER BY 1, 2")
        };

        var crossPostReplyCount = await QueryScalarIntAsync(
            conn,
            """
            SELECT COUNT(*)
            FROM "comments" child
            JOIN "comments" parent ON child."ParentCommentId" = parent."Id"
            WHERE child."PostId" <> parent."PostId"
            """);

        var options = CreateSqliteOptions(sqlitePath);
        await using var context = new MarketContext(options);

        var users = await context.Users.AsNoTracking().ToListAsync();
        var posts = await context.Posts.AsNoTracking().ToListAsync();
        var comments = await context.Commits.AsNoTracking().ToListAsync();
        var reports = await context.Reports.AsNoTracking().ToListAsync();

        var variants = new LegacyUserVariantSummary(
            TotalUsers: users.Count,
            DisabledUsers: users.Count(u => !u.IsActive),
            LegacyAdminUsers: users.Count(u => string.Equals(u.Role, "Admin", StringComparison.OrdinalIgnoreCase)),
            LegacySchoolRoleUsers: users.Count(u => string.Equals(u.Role, "School", StringComparison.OrdinalIgnoreCase)),
            NoEmailUsers: users.Count(u => string.IsNullOrWhiteSpace(u.Email)),
            OAuthUsers: users.Count(u =>
                !string.IsNullOrWhiteSpace(u.GithubId) ||
                !string.IsNullOrWhiteSpace(u.GoogleId) ||
                !string.IsNullOrWhiteSpace(u.WeixinId) ||
                !string.IsNullOrWhiteSpace(u.OursId)));

        var attachments = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var u in users.Where(u => !string.IsNullOrWhiteSpace(u.Avatar)))
            attachments.Add($"user:{u.Id}:{u.Avatar}");
        foreach (var p in posts)
            foreach (var img in p.Images.Where(i => !string.IsNullOrWhiteSpace(i)))
                attachments.Add($"post:{p.Id}:{img}");
        foreach (var c in comments)
            foreach (var img in c.Images.Where(i => !string.IsNullOrWhiteSpace(i)))
                attachments.Add($"comment:{c.Id}:{img}");

        var postIdSet = posts.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var commentIdSet = comments.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var userIdSet = users.Select(u => u.Id).ToHashSet(StringComparer.Ordinal);

        var knownAnomalies = new List<string>();
        foreach (var report in reports.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            var exists = report.TargetType switch
            {
                ReportTargetType.Post => postIdSet.Contains(report.TargetId),
                ReportTargetType.Comment => commentIdSet.Contains(report.TargetId),
                ReportTargetType.User => userIdSet.Contains(report.TargetId),
                _ => false
            };
            if (!exists)
            {
                knownAnomalies.Add($"report:{report.Id}:missing-{report.TargetType}:{report.TargetId}");
            }
        }

        return new LegacyReconciliationSnapshot(
            BaselineSchoolSlug: DefaultBaselineSchoolSlug,
            ExistingTables: existingTables,
            AppliedMigrations: appliedMigrations,
            TablePrimaryKeys: tablePrimaryKeys,
            RelationshipKeys: relationshipKeys,
            CrossPostReplyCount: crossPostReplyCount,
            UserVariants: variants,
            AttachmentManifest: attachments.ToList(),
            KnownAnomalies: knownAnomalies);
    }

    public static LegacyReconciliationDiff CompareSnapshots(
        LegacyReconciliationSnapshot expected,
        LegacyReconciliationSnapshot actual)
    {
        var differences = new List<string>();

        CompareSet("AppliedMigrations", expected.AppliedMigrations, actual.AppliedMigrations, differences);
        CompareSet("ExistingTables", expected.ExistingTables, actual.ExistingTables, differences);

        foreach (var (table, expectedKeys) in expected.TablePrimaryKeys)
        {
            var actualKeys = actual.TablePrimaryKeys.TryGetValue(table, out var found) ? found : [];
            CompareSet($"TablePK:{table}", expectedKeys, actualKeys, differences);
        }

        foreach (var (table, expectedPairs) in expected.RelationshipKeys)
        {
            var actualPairs = actual.RelationshipKeys.TryGetValue(table, out var found) ? found : [];
            CompareSet($"Relation:{table}", expectedPairs, actualPairs, differences);
        }

        CompareSet("AttachmentManifest", expected.AttachmentManifest, actual.AttachmentManifest, differences);
        CompareSet("KnownAnomalies", expected.KnownAnomalies, actual.KnownAnomalies, differences);

        if (expected.CrossPostReplyCount != actual.CrossPostReplyCount)
        {
            differences.Add($"CrossPostReplyCount mismatch: expected={expected.CrossPostReplyCount}, actual={actual.CrossPostReplyCount}");
        }

        if (expected.UserVariants != actual.UserVariants)
        {
            differences.Add($"UserVariants mismatch: expected={expected.UserVariants}, actual={actual.UserVariants}");
        }

        return new LegacyReconciliationDiff(differences.Count == 0, differences);
    }

    internal static async Task SeedDeterministicSyntheticDataAsync(MarketContext context)
    {
        // 使用确定性伪哈希（占位字符串，不含任何真实密码）
        const string syntheticPasswordHash = "$2a$12$SyntheticBaselinePlaceholderHash00000000000000000000000";

        var userA1 = new UserModel
        {
            Id = UserA1Id,
            Name = "Synthetic_A1",
            Email = "synth-a1@xauat.example.invalid",
            Phone = "19900000001",
            Password = syntheticPasswordHash,
            Role = "User",
            Avatar = "/uploads/avatars/synth-a1.png",
            Info = "Synthetic legacy active user",
            IsActive = true,
            IsEmailVerified = true,
            IsPhoneVerified = true,
            PushProvider = "mock",
            PushToken = "synth-push-token-a1",
            PushSettings = "{\"hotList\":true,\"commentReply\":true}",
            CreatedAt = FixedBaselineTimestamp,
            LastLoginAt = FixedBaselineTimestamp
        };

        var userAdmin = new UserModel
        {
            Id = UserAdminId,
            Name = "Synthetic_LegacyAdmin",
            Email = "synth-admin@xauat.example.invalid",
            Phone = "19900000002",
            Password = syntheticPasswordHash,
            Role = "Admin",
            Avatar = "/uploads/avatars/synth-admin.png",
            Info = "Synthetic legacy admin (maps to xauat SchoolAdmin, NOT platform admin)",
            IsActive = true,
            IsEmailVerified = true,
            IsPhoneVerified = false,
            CreatedAt = FixedBaselineTimestamp,
            LastLoginAt = FixedBaselineTimestamp
        };

        var userSchoolRole = new UserModel
        {
            Id = UserSchoolRoleId,
            Name = "Synthetic_LegacySchoolRole",
            Email = "synth-school@xauat.example.invalid",
            Phone = "19900000003",
            Password = syntheticPasswordHash,
            Role = "School",
            Avatar = "",
            Info = "Synthetic legacy School role (maps to ordinary Member pending review)",
            IsActive = true,
            IsEmailVerified = true,
            IsPhoneVerified = false,
            CreatedAt = FixedBaselineTimestamp,
            LastLoginAt = FixedBaselineTimestamp
        };

        var userDisabled = new UserModel
        {
            Id = UserDisabledId,
            Name = "Synthetic_Disabled",
            Email = "synth-disabled@xauat.example.invalid",
            Phone = "19900000004",
            Password = syntheticPasswordHash,
            Role = "User",
            Avatar = "",
            Info = "Synthetic disabled legacy account",
            IsActive = false,
            IsEmailVerified = true,
            IsPhoneVerified = false,
            CreatedAt = FixedBaselineTimestamp,
            LastLoginAt = FixedBaselineTimestamp
        };

        var userNoEmail = new UserModel
        {
            Id = UserNoEmailId,
            Name = "Synthetic_NoEmail",
            Email = "",
            Phone = "19900000005",
            Password = syntheticPasswordHash,
            Role = "User",
            Avatar = "",
            Info = "Synthetic phone-only user with empty email",
            IsActive = true,
            IsEmailVerified = false,
            IsPhoneVerified = true,
            CreatedAt = FixedBaselineTimestamp,
            LastLoginAt = FixedBaselineTimestamp
        };

        var userOAuth = new UserModel
        {
            Id = UserOAuthId,
            Name = "Synthetic_OAuth",
            Email = "synth-oauth@xauat.example.invalid",
            Phone = "",
            Password = syntheticPasswordHash,
            Role = "User",
            Avatar = "https://cdn.example.invalid/avatars/synth-oauth.png",
            Info = "Synthetic OAuth-bound user",
            IsActive = true,
            IsEmailVerified = true,
            IsPhoneVerified = false,
            GithubId = "gh-synth-1001",
            GoogleId = "gg-synth-1001",
            WeixinId = "wx-synth-1001",
            OursId = "ours-synth-1001",
            CreatedAt = FixedBaselineTimestamp,
            LastLoginAt = FixedBaselineTimestamp
        };

        context.Users.AddRange(userA1, userAdmin, userSchoolRole, userDisabled, userNoEmail, userOAuth);

        var tags = LegacyTagNames.Select(name => new PostTagModel
        {
            Id = DataTool.ToMd5Hash(name),
            Name = name,
            IsActive = true,
            CreatedAt = FixedBaselineTimestamp,
            UpdatedAt = FixedBaselineTimestamp
        }).ToList();
        context.PostTags.AddRange(tags);

        var secondHandTagId = DataTool.ToMd5Hash("二手闲置");
        var campusLifeTagId = DataTool.ToMd5Hash("校园生活");

        context.SensitiveWords.AddRange(
            new SensitiveWordModel
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111101"),
                Word = "synth_blocked_word_1",
                Category = "spam",
                IsEnabled = true,
                CreatedAt = FixedBaselineTimestamp,
                UpdatedAt = FixedBaselineTimestamp
            },
            new SensitiveWordModel
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111102"),
                Word = "synth_disabled_word_2",
                Category = "legacy",
                IsEnabled = false,
                CreatedAt = FixedBaselineTimestamp,
                UpdatedAt = FixedBaselineTimestamp
            });

        var post1 = new PostModel
        {
            Id = PostApproved1Id,
            Title = "高等数学二手教材转让 #1",
            Content = "合成基线已审核帖子 1",
            Images = ["/uploads/posts/synth-p1.jpg"],
            UserId = UserA1Id,
            TagId = secondHandTagId,
            IsReview = true,
            Likes = 1,
            Dislikes = 1,
            Watch = 42,
            ReviewedBy = UserAdminId,
            ReviewedOn = FixedBaselineTimestamp,
            CreatedAt = FixedBaselineTimestamp,
            UpdatedAt = FixedBaselineTimestamp
        };

        var post2 = new PostModel
        {
            Id = PostApproved2Id,
            Title = "高等数学二手教材转让 #2",
            Content = "合成基线已审核帖子 2（外链图片样本）",
            Images = ["https://cdn.example.invalid/legacy/synth-p2.jpg"],
            UserId = UserOAuthId,
            TagId = campusLifeTagId,
            IsReview = true,
            Likes = 1,
            Dislikes = 0,
            Watch = 15,
            ReviewedBy = UserAdminId,
            ReviewedOn = FixedBaselineTimestamp,
            CreatedAt = FixedBaselineTimestamp.AddMinutes(5),
            UpdatedAt = FixedBaselineTimestamp.AddMinutes(5)
        };

        var postPending = new PostModel
        {
            Id = PostPendingId,
            Title = "高等数学二手教材待审核",
            Content = "合成基线待审核帖子",
            Images = [],
            UserId = UserNoEmailId,
            TagId = secondHandTagId,
            IsReview = false,
            CreatedAt = FixedBaselineTimestamp.AddMinutes(10),
            UpdatedAt = FixedBaselineTimestamp.AddMinutes(10)
        };

        var postByDisabled = new PostModel
        {
            Id = PostByDisabledUserId,
            Title = "禁用账号历史帖子",
            Content = "验证禁用账号及其历史帖子均保留归属 xauat",
            Images = [],
            UserId = UserDisabledId,
            TagId = null,
            IsReview = true,
            CreatedAt = FixedBaselineTimestamp.AddMinutes(15),
            UpdatedAt = FixedBaselineTimestamp.AddMinutes(15)
        };

        // 显式建立赞/踩隐式多对多关系（方向可对账）
        post1.LikeUsers.Add(userAdmin);
        post1.DislikeUsers.Add(userSchoolRole);
        post2.LikeUsers.Add(userA1);

        context.Posts.AddRange(post1, post2, postPending, postByDisabled);

        var rootComment = new CommentModel
        {
            Id = CommentRootId,
            PostId = PostApproved1Id,
            UserId = UserOAuthId,
            Content = "合成父评论",
            Images = ["/uploads/comments/synth-c1.jpg"],
            IsReview = true,
            Likes = 1,
            Dislikes = 1,
            CreatedAt = FixedBaselineTimestamp.AddMinutes(20),
            UpdatedAt = FixedBaselineTimestamp.AddMinutes(20)
        };
        rootComment.LikeUsers.Add(userA1);
        rootComment.DislikeUsers.Add(userNoEmail);

        var replyComment = new CommentModel
        {
            Id = CommentReplyId,
            PostId = PostApproved1Id,
            ParentCommentId = CommentRootId,
            UserId = UserA1Id,
            Content = "合成子评论（同帖回复）",
            Images = [],
            IsReview = true,
            CreatedAt = FixedBaselineTimestamp.AddMinutes(25),
            UpdatedAt = FixedBaselineTimestamp.AddMinutes(25)
        };

        var pendingComment = new CommentModel
        {
            Id = CommentPendingId,
            PostId = PostApproved2Id,
            UserId = UserDisabledId,
            Content = "合成待审评论",
            Images = [],
            IsReview = false,
            CreatedAt = FixedBaselineTimestamp.AddMinutes(30),
            UpdatedAt = FixedBaselineTimestamp.AddMinutes(30)
        };

        context.Commits.AddRange(rootComment, replyComment, pendingComment);

        // 教师评价（A 校课程 高等数学 评分 5 和 3 + 1 条待审）
        context.TeacherComments.AddRange(
            new TeacherCommentModel
            {
                Key = "legacy-tc-001",
                TeacherName = "张教授",
                CourseName = "高等数学",
                UserId = UserA1Id,
                Comment = "讲解清晰",
                Star = 5,
                IsReview = true,
                ReviewedBy = UserAdminId,
                ReviewedOn = FixedBaselineTimestamp,
                CreatedOn = FixedBaselineTimestamp
            },
            new TeacherCommentModel
            {
                Key = "legacy-tc-002",
                TeacherName = "张教授",
                CourseName = "高等数学",
                UserId = UserOAuthId,
                Comment = "作业较多",
                Star = 3,
                IsReview = true,
                ReviewedBy = UserAdminId,
                ReviewedOn = FixedBaselineTimestamp,
                CreatedOn = FixedBaselineTimestamp.AddMinutes(2)
            },
            new TeacherCommentModel
            {
                Key = "legacy-tc-003",
                TeacherName = "张教授",
                CourseName = "高等数学",
                UserId = UserNoEmailId,
                Comment = "待审评价",
                Star = 1,
                IsReview = false,
                CreatedOn = FixedBaselineTimestamp.AddMinutes(4)
            });

        // 有向关注与屏蔽
        userA1.Following.Add(userAdmin);
        userOAuth.Following.Add(userA1);
        userA1.BlockedUsers.Add(userDisabled);

        // 举报（含一条历史已删除目标异常样本）
        context.Reports.AddRange(
            new ReportModel
            {
                Id = "legacy-rep-001",
                TargetType = ReportTargetType.Post,
                TargetId = PostApproved1Id,
                ReporterUserId = UserOAuthId,
                ReporterName = userOAuth.Name,
                TargetSummary = post1.Title,
                Reason = ReportReason.Other,
                Description = "合成待处理举报",
                Status = ReportStatus.Pending,
                CreatedAt = FixedBaselineTimestamp
            },
            new ReportModel
            {
                Id = "legacy-rep-002-orphan",
                TargetType = ReportTargetType.Post,
                TargetId = DeletedTargetAnomalyId,
                ReporterUserId = UserA1Id,
                ReporterName = userA1.Name,
                TargetSummary = "已删除历史帖子摘要",
                Reason = ReportReason.SpamOrAdvertising,
                Status = ReportStatus.Resolved,
                ReviewedByUserId = UserAdminId,
                ResolutionNote = "历史已删除目标保留证据",
                ReviewedAt = FixedBaselineTimestamp,
                CreatedAt = FixedBaselineTimestamp
            });

        // 通知（已读 + 未读 + 结构化 Params）
        var n1 = new NotificationModel
        {
            Id = "legacy-notif-001",
            UserId = UserA1Id,
            Title = "收到新评论",
            Content = "Synthetic_OAuth 评论了你的帖子",
            Type = NotificationType.PostReply,
            TargetId = PostApproved1Id,
            IsRead = false,
            CreatedAt = FixedBaselineTimestamp
        };
        n1.SetParams(new PostReplyParams("Synthetic_OAuth", "合成父评论"));

        var n2 = new NotificationModel
        {
            Id = "legacy-notif-002",
            UserId = UserOAuthId,
            Title = "审核通过",
            Content = "你的帖子已通过审核",
            Type = NotificationType.Review,
            TargetId = PostApproved2Id,
            IsRead = true,
            CreatedAt = FixedBaselineTimestamp
        };
        n2.SetParams(new ReviewParams("Post", post2.Title, true, null));

        context.Notifications.AddRange(n1, n2);

        await context.SaveChangesAsync();
    }

    private static void EnsureParentDirectory(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    private static async Task<string> RunPragmaIntegrityCheckAsync(string sqlitePath)
    {
        await using var conn = new SqliteConnection($"Data Source={sqlitePath};Mode=ReadOnly");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check;";
        var result = await cmd.ExecuteScalarAsync();
        return Convert.ToString(result) ?? string.Empty;
    }

    private static async Task<IReadOnlyList<string>> RunPragmaForeignKeyCheckAsync(string sqlitePath)
    {
        await using var conn = new SqliteConnection($"Data Source={sqlitePath};Mode=ReadOnly");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_key_check;";
        var violations = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            violations.Add($"{reader.GetString(0)}:rowid={reader.GetValue(1)}->parent={reader.GetString(2)}");
        }

        return violations;
    }

    private static async Task<IReadOnlyList<string>> QuerySingleColumnAsync(SqliteConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var results = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(Convert.ToString(reader.GetValue(0)) ?? string.Empty);
        }

        return results;
    }

    private static async Task<IReadOnlyList<string>> QueryTupleColumnAsync(SqliteConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var results = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add($"{reader.GetValue(0)}->{reader.GetValue(1)}");
        }

        return results;
    }

    private static async Task<int> QueryScalarIntAsync(SqliteConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var value = await cmd.ExecuteScalarAsync();
        return Convert.ToInt32(value);
    }

    private static void CompareSet(
        string scope,
        IReadOnlyList<string> expected,
        IReadOnlyList<string> actual,
        List<string> differences)
    {
        var expectedSet = expected.ToHashSet(StringComparer.Ordinal);
        var actualSet = actual.ToHashSet(StringComparer.Ordinal);

        foreach (var missing in expectedSet.Except(actualSet).OrderBy(x => x, StringComparer.Ordinal))
        {
            differences.Add($"{scope}: missing '{missing}'");
        }

        foreach (var extra in actualSet.Except(expectedSet).OrderBy(x => x, StringComparer.Ordinal))
        {
            differences.Add($"{scope}: unexpected '{extra}'");
        }
    }
}

public sealed record LegacyDatabaseBuildResult(
    string SqlitePath,
    IReadOnlyList<string> AllDefinedMigrations,
    IReadOnlyList<string> AppliedMigrations,
    IReadOnlyList<string> PendingMigrations);

public sealed record LegacyBackupRestoreResult(
    string SourcePath,
    string BackupPath,
    string RestoredPath,
    long BackupElapsedMs,
    long RestoreElapsedMs,
    string IntegrityCheckStatus,
    IReadOnlyList<string> ForeignKeyViolations);

public sealed record LegacyUserVariantSummary(
    int TotalUsers,
    int DisabledUsers,
    int LegacyAdminUsers,
    int LegacySchoolRoleUsers,
    int NoEmailUsers,
    int OAuthUsers);

public sealed record LegacyReconciliationSnapshot(
    string BaselineSchoolSlug,
    IReadOnlyList<string> ExistingTables,
    IReadOnlyList<string> AppliedMigrations,
    IReadOnlyDictionary<string, IReadOnlyList<string>> TablePrimaryKeys,
    IReadOnlyDictionary<string, IReadOnlyList<string>> RelationshipKeys,
    int CrossPostReplyCount,
    LegacyUserVariantSummary UserVariants,
    IReadOnlyList<string> AttachmentManifest,
    IReadOnlyList<string> KnownAnomalies);

public sealed record LegacyReconciliationDiff(
    bool IsZeroDiff,
    IReadOnlyList<string> Differences);
