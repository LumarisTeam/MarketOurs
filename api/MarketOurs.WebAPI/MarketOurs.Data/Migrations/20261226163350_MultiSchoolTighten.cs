using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketOurs.Data.Migrations
{
    /// <inheritdoc />
    public partial class MultiSchoolTighten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 仅在回填对账通过后执行；归属列没有默认值，任何遗漏的空归属都会使迁移失败。
            var isNpgsql = migrationBuilder.ActiveProvider == SchoolMigrationSql.Npgsql;
            SchoolMigrationSql.LockLegacyTables(migrationBuilder);
            SchoolMigrationSql.RequireReconciled(migrationBuilder);
            if (!isNpgsql)
            {
                SchoolMigrationSql.SuspendSqliteForeignKeys(migrationBuilder);
                SchoolMigrationSql.RequireReconciled(migrationBuilder);
            }
            SchoolMigrationSql.DropChangeCapture(migrationBuilder);

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel_comments_LikeCommentsId",
                table: "CommentModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel_users_LikeUsersId",
                table: "CommentModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel1_comments_DislikesCommentsId",
                table: "CommentModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel1_users_DislikeUsersId",
                table: "CommentModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_comments_comments_ParentCommentId",
                table: "comments");

            migrationBuilder.DropForeignKey(
                name: "FK_comments_posts_PostId",
                table: "comments");

            migrationBuilder.DropForeignKey(
                name: "FK_comments_users_UserId",
                table: "comments");

            migrationBuilder.DropForeignKey(
                name: "FK_notifications_users_UserId",
                table: "notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel_posts_LikePostsId",
                table: "PostModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel_users_LikeUsersId",
                table: "PostModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel1_posts_DislikesPostsId",
                table: "PostModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel1_users_DislikeUsersId",
                table: "PostModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_posts_post_tags_TagId",
                table: "posts");

            migrationBuilder.DropForeignKey(
                name: "FK_posts_users_UserId",
                table: "posts");

            migrationBuilder.DropForeignKey(
                name: "FK_teacher_comments_users_UserId",
                table: "teacher_comments");

            migrationBuilder.DropForeignKey(
                name: "FK_user_blocks_users_BlockedById",
                table: "user_blocks");

            migrationBuilder.DropForeignKey(
                name: "FK_user_blocks_users_BlockedUsersId",
                table: "user_blocks");

            migrationBuilder.DropForeignKey(
                name: "FK_user_follows_users_FollowersId",
                table: "user_follows");

            migrationBuilder.DropForeignKey(
                name: "FK_user_follows_users_FollowingId",
                table: "user_follows");

            migrationBuilder.DropIndex(
                name: "IX_user_follows_FollowingId",
                table: "user_follows");

            migrationBuilder.DropIndex(
                name: "IX_user_blocks_BlockedUsersId",
                table: "user_blocks");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_CourseName_IsReview_CreatedOn",
                table: "teacher_comments");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_IsReview",
                table: "teacher_comments");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_TeacherName",
                table: "teacher_comments");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_TeacherName_IsReview",
                table: "teacher_comments");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_UserId",
                table: "teacher_comments");

            if (isNpgsql)
            {
                migrationBuilder.DropIndex(
                    name: "teacher_comments_search_idx",
                    table: "teacher_comments");
            }

            migrationBuilder.DropIndex(
                name: "IX_sensitive_words_Word",
                table: "sensitive_words");

            migrationBuilder.DropIndex(
                name: "IX_reports_ReporterUserId_TargetType_TargetId",
                table: "reports");

            migrationBuilder.DropIndex(
                name: "IX_reports_Status_CreatedAt",
                table: "reports");

            migrationBuilder.DropIndex(
                name: "IX_posts_IsReview_CreatedAt",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_IsReview_TagId_CreatedAt",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_TagId",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_UserId_CreatedAt",
                table: "posts");

            if (isNpgsql)
            {
                migrationBuilder.DropIndex(
                    name: "posts_search_idx",
                    table: "posts");
            }

            migrationBuilder.DropIndex(
                name: "IX_PostModelUserModel1_DislikesPostsId",
                table: "PostModelUserModel1");

            migrationBuilder.DropIndex(
                name: "IX_PostModelUserModel_LikeUsersId",
                table: "PostModelUserModel");

            migrationBuilder.DropIndex(
                name: "IX_post_tags_Name",
                table: "post_tags");

            migrationBuilder.DropIndex(
                name: "IX_notifications_UserId",
                table: "notifications");

            migrationBuilder.DropIndex(
                name: "IX_comments_IsReview_CreatedAt",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_ParentCommentId",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_PostId",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_PostId_IsReview",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_UserId",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_CommentModelUserModel1_DislikesCommentsId",
                table: "CommentModelUserModel1");

            migrationBuilder.DropIndex(
                name: "IX_CommentModelUserModel_LikeUsersId",
                table: "CommentModelUserModel");

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "user_follows",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "user_blocks",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "teacher_comments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "sensitive_words",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "reports",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "posts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "PostModelUserModel1",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "PostModelUserModel",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "post_tags",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedName",
                table: "post_tags",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "notifications",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "comments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "CommentModelUserModel1",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "CommentModelUserModel",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_posts_SchoolId_Id",
                table: "posts",
                columns: new[] { "SchoolId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_post_tags_SchoolId_Id",
                table: "post_tags",
                columns: new[] { "SchoolId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_comments_SchoolId_Id",
                table: "comments",
                columns: new[] { "SchoolId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_comments_SchoolId_PostId_Id",
                table: "comments",
                columns: new[] { "SchoolId", "PostId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_user_follows_SchoolId_FollowersId",
                table: "user_follows",
                columns: new[] { "SchoolId", "FollowersId" });

            migrationBuilder.CreateIndex(
                name: "IX_user_follows_SchoolId_FollowingId",
                table: "user_follows",
                columns: new[] { "SchoolId", "FollowingId" });

            migrationBuilder.CreateIndex(
                name: "IX_user_blocks_SchoolId_BlockedById",
                table: "user_blocks",
                columns: new[] { "SchoolId", "BlockedById" });

            migrationBuilder.CreateIndex(
                name: "IX_user_blocks_SchoolId_BlockedUsersId",
                table: "user_blocks",
                columns: new[] { "SchoolId", "BlockedUsersId" });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_SchoolId_CourseName_IsReview_CreatedOn",
                table: "teacher_comments",
                columns: new[] { "SchoolId", "CourseName", "IsReview", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_SchoolId_IsReview_CreatedOn",
                table: "teacher_comments",
                columns: new[] { "SchoolId", "IsReview", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_SchoolId_TeacherName_IsReview",
                table: "teacher_comments",
                columns: new[] { "SchoolId", "TeacherName", "IsReview" });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_SchoolId_UserId",
                table: "teacher_comments",
                columns: new[] { "SchoolId", "UserId" });

            if (isNpgsql)
            {
                migrationBuilder.CreateIndex(
                    name: "teacher_comments_search_idx",
                    table: "teacher_comments",
                    column: "Key")
                    .Annotation("ParadeDB:IndexFields", new[] { "\"Key\"", "(\"TeacherName\"::pdb.chinese_compatible)", "(\"CourseName\"::pdb.chinese_compatible)", "\"IsReview\"", "\"CreatedOn\"", "\"SchoolId\"" })
                    .Annotation("ParadeDB:IndexKeyField", "Key");
            }

            migrationBuilder.CreateIndex(
                name: "IX_sensitive_words_SchoolId_Word",
                table: "sensitive_words",
                columns: new[] { "SchoolId", "Word" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_SchoolId_ReporterMemberId",
                table: "reports",
                columns: new[] { "SchoolId", "ReporterMemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_reports_SchoolId_ReporterUserId_TargetType_TargetId",
                table: "reports",
                columns: new[] { "SchoolId", "ReporterUserId", "TargetType", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_SchoolId_ReviewerMemberId",
                table: "reports",
                columns: new[] { "SchoolId", "ReviewerMemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_reports_SchoolId_Status_CreatedAt",
                table: "reports",
                columns: new[] { "SchoolId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_SchoolId_IsReview_CreatedAt_Id",
                table: "posts",
                columns: new[] { "SchoolId", "IsReview", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_SchoolId_IsReview_TagId_CreatedAt",
                table: "posts",
                columns: new[] { "SchoolId", "IsReview", "TagId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_SchoolId_TagId",
                table: "posts",
                columns: new[] { "SchoolId", "TagId" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_SchoolId_UserId_CreatedAt",
                table: "posts",
                columns: new[] { "SchoolId", "UserId", "CreatedAt" });

            if (isNpgsql)
            {
                migrationBuilder.CreateIndex(
                    name: "posts_search_idx",
                    table: "posts",
                    column: "Id")
                    .Annotation("ParadeDB:IndexFields", new[] { "\"Id\"", "(\"Title\"::pdb.chinese_compatible)", "(\"Content\"::pdb.chinese_compatible)", "\"IsReview\"", "\"TagId\"", "\"CreatedAt\"", "\"SchoolId\"" })
                    .Annotation("ParadeDB:IndexKeyField", "Id");
            }

            migrationBuilder.CreateIndex(
                name: "IX_PostModelUserModel1_SchoolId_DislikesPostsId",
                table: "PostModelUserModel1",
                columns: new[] { "SchoolId", "DislikesPostsId" });

            migrationBuilder.CreateIndex(
                name: "IX_PostModelUserModel1_SchoolId_DislikeUsersId",
                table: "PostModelUserModel1",
                columns: new[] { "SchoolId", "DislikeUsersId" });

            migrationBuilder.CreateIndex(
                name: "IX_PostModelUserModel_SchoolId_LikePostsId",
                table: "PostModelUserModel",
                columns: new[] { "SchoolId", "LikePostsId" });

            migrationBuilder.CreateIndex(
                name: "IX_PostModelUserModel_SchoolId_LikeUsersId",
                table: "PostModelUserModel",
                columns: new[] { "SchoolId", "LikeUsersId" });

            migrationBuilder.CreateIndex(
                name: "IX_post_tags_SchoolId_NormalizedName",
                table: "post_tags",
                columns: new[] { "SchoolId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notifications_SchoolId_UserId_CreatedAt",
                table: "notifications",
                columns: new[] { "SchoolId", "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_comments_SchoolId_IsReview_CreatedAt",
                table: "comments",
                columns: new[] { "SchoolId", "IsReview", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_comments_SchoolId_PostId_IsReview",
                table: "comments",
                columns: new[] { "SchoolId", "PostId", "IsReview" });

            migrationBuilder.CreateIndex(
                name: "IX_comments_SchoolId_PostId_ParentCommentId",
                table: "comments",
                columns: new[] { "SchoolId", "PostId", "ParentCommentId" });

            migrationBuilder.CreateIndex(
                name: "IX_comments_SchoolId_UserId",
                table: "comments",
                columns: new[] { "SchoolId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_CommentModelUserModel1_SchoolId_DislikesCommentsId",
                table: "CommentModelUserModel1",
                columns: new[] { "SchoolId", "DislikesCommentsId" });

            migrationBuilder.CreateIndex(
                name: "IX_CommentModelUserModel1_SchoolId_DislikeUsersId",
                table: "CommentModelUserModel1",
                columns: new[] { "SchoolId", "DislikeUsersId" });

            migrationBuilder.CreateIndex(
                name: "IX_CommentModelUserModel_SchoolId_LikeCommentsId",
                table: "CommentModelUserModel",
                columns: new[] { "SchoolId", "LikeCommentsId" });

            migrationBuilder.CreateIndex(
                name: "IX_CommentModelUserModel_SchoolId_LikeUsersId",
                table: "CommentModelUserModel",
                columns: new[] { "SchoolId", "LikeUsersId" });

            migrationBuilder.AddForeignKey(
                name: "FK_attachments_school_members_SchoolId_MemberId",
                table: "attachments",
                columns: new[] { "SchoolId", "MemberId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel_comments_SchoolId_LikeCommentsId",
                table: "CommentModelUserModel",
                columns: new[] { "SchoolId", "LikeCommentsId" },
                principalTable: "comments",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel_school_members_SchoolId_LikeUsersId",
                table: "CommentModelUserModel",
                columns: new[] { "SchoolId", "LikeUsersId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel1_comments_SchoolId_DislikesCommentsId",
                table: "CommentModelUserModel1",
                columns: new[] { "SchoolId", "DislikesCommentsId" },
                principalTable: "comments",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel1_school_members_SchoolId_DislikeUsers~",
                table: "CommentModelUserModel1",
                columns: new[] { "SchoolId", "DislikeUsersId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_comments_comments_SchoolId_PostId_ParentCommentId",
                table: "comments",
                columns: new[] { "SchoolId", "PostId", "ParentCommentId" },
                principalTable: "comments",
                principalColumns: new[] { "SchoolId", "PostId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_comments_posts_SchoolId_PostId",
                table: "comments",
                columns: new[] { "SchoolId", "PostId" },
                principalTable: "posts",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_comments_school_members_SchoolId_UserId",
                table: "comments",
                columns: new[] { "SchoolId", "UserId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_notifications_school_members_SchoolId_UserId",
                table: "notifications",
                columns: new[] { "SchoolId", "UserId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_post_tags_schools_SchoolId",
                table: "post_tags",
                column: "SchoolId",
                principalTable: "schools",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel_posts_SchoolId_LikePostsId",
                table: "PostModelUserModel",
                columns: new[] { "SchoolId", "LikePostsId" },
                principalTable: "posts",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel_school_members_SchoolId_LikeUsersId",
                table: "PostModelUserModel",
                columns: new[] { "SchoolId", "LikeUsersId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel1_posts_SchoolId_DislikesPostsId",
                table: "PostModelUserModel1",
                columns: new[] { "SchoolId", "DislikesPostsId" },
                principalTable: "posts",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel1_school_members_SchoolId_DislikeUsersId",
                table: "PostModelUserModel1",
                columns: new[] { "SchoolId", "DislikeUsersId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_posts_post_tags_SchoolId_TagId",
                table: "posts",
                columns: new[] { "SchoolId", "TagId" },
                principalTable: "post_tags",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_posts_school_members_SchoolId_UserId",
                table: "posts",
                columns: new[] { "SchoolId", "UserId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_reports_school_members_SchoolId_ReporterMemberId",
                table: "reports",
                columns: new[] { "SchoolId", "ReporterMemberId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_reports_school_members_SchoolId_ReviewerMemberId",
                table: "reports",
                columns: new[] { "SchoolId", "ReviewerMemberId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_reports_schools_SchoolId",
                table: "reports",
                column: "SchoolId",
                principalTable: "schools",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sensitive_words_schools_SchoolId",
                table: "sensitive_words",
                column: "SchoolId",
                principalTable: "schools",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_teacher_comments_school_members_SchoolId_UserId",
                table: "teacher_comments",
                columns: new[] { "SchoolId", "UserId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_blocks_school_members_SchoolId_BlockedById",
                table: "user_blocks",
                columns: new[] { "SchoolId", "BlockedById" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_blocks_school_members_SchoolId_BlockedUsersId",
                table: "user_blocks",
                columns: new[] { "SchoolId", "BlockedUsersId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_follows_school_members_SchoolId_FollowersId",
                table: "user_follows",
                columns: new[] { "SchoolId", "FollowersId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_follows_school_members_SchoolId_FollowingId",
                table: "user_follows",
                columns: new[] { "SchoolId", "FollowingId" },
                principalTable: "school_members",
                principalColumns: new[] { "SchoolId", "Id" },
                onDelete: ReferentialAction.Cascade);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            var isNpgsql = migrationBuilder.ActiveProvider == SchoolMigrationSql.Npgsql;
            SchoolMigrationSql.LockLegacyTables(migrationBuilder);
            SchoolMigrationSql.RequireSingleSchool(migrationBuilder);
            if (!isNpgsql)
            {
                SchoolMigrationSql.SuspendSqliteForeignKeys(migrationBuilder);
                SchoolMigrationSql.RequireSingleSchool(migrationBuilder);
            }

            migrationBuilder.DropForeignKey(
                name: "FK_attachments_school_members_SchoolId_MemberId",
                table: "attachments");

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel_comments_SchoolId_LikeCommentsId",
                table: "CommentModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel_school_members_SchoolId_LikeUsersId",
                table: "CommentModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel1_comments_SchoolId_DislikesCommentsId",
                table: "CommentModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_CommentModelUserModel1_school_members_SchoolId_DislikeUsers~",
                table: "CommentModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_comments_comments_SchoolId_PostId_ParentCommentId",
                table: "comments");

            migrationBuilder.DropForeignKey(
                name: "FK_comments_posts_SchoolId_PostId",
                table: "comments");

            migrationBuilder.DropForeignKey(
                name: "FK_comments_school_members_SchoolId_UserId",
                table: "comments");

            migrationBuilder.DropForeignKey(
                name: "FK_notifications_school_members_SchoolId_UserId",
                table: "notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_post_tags_schools_SchoolId",
                table: "post_tags");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel_posts_SchoolId_LikePostsId",
                table: "PostModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel_school_members_SchoolId_LikeUsersId",
                table: "PostModelUserModel");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel1_posts_SchoolId_DislikesPostsId",
                table: "PostModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_PostModelUserModel1_school_members_SchoolId_DislikeUsersId",
                table: "PostModelUserModel1");

            migrationBuilder.DropForeignKey(
                name: "FK_posts_post_tags_SchoolId_TagId",
                table: "posts");

            migrationBuilder.DropForeignKey(
                name: "FK_posts_school_members_SchoolId_UserId",
                table: "posts");

            migrationBuilder.DropForeignKey(
                name: "FK_reports_school_members_SchoolId_ReporterMemberId",
                table: "reports");

            migrationBuilder.DropForeignKey(
                name: "FK_reports_school_members_SchoolId_ReviewerMemberId",
                table: "reports");

            migrationBuilder.DropForeignKey(
                name: "FK_reports_schools_SchoolId",
                table: "reports");

            migrationBuilder.DropForeignKey(
                name: "FK_sensitive_words_schools_SchoolId",
                table: "sensitive_words");

            migrationBuilder.DropForeignKey(
                name: "FK_teacher_comments_school_members_SchoolId_UserId",
                table: "teacher_comments");

            migrationBuilder.DropForeignKey(
                name: "FK_user_blocks_school_members_SchoolId_BlockedById",
                table: "user_blocks");

            migrationBuilder.DropForeignKey(
                name: "FK_user_blocks_school_members_SchoolId_BlockedUsersId",
                table: "user_blocks");

            migrationBuilder.DropForeignKey(
                name: "FK_user_follows_school_members_SchoolId_FollowersId",
                table: "user_follows");

            migrationBuilder.DropForeignKey(
                name: "FK_user_follows_school_members_SchoolId_FollowingId",
                table: "user_follows");

            migrationBuilder.DropIndex(
                name: "IX_user_follows_SchoolId_FollowersId",
                table: "user_follows");

            migrationBuilder.DropIndex(
                name: "IX_user_follows_SchoolId_FollowingId",
                table: "user_follows");

            migrationBuilder.DropIndex(
                name: "IX_user_blocks_SchoolId_BlockedById",
                table: "user_blocks");

            migrationBuilder.DropIndex(
                name: "IX_user_blocks_SchoolId_BlockedUsersId",
                table: "user_blocks");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_SchoolId_CourseName_IsReview_CreatedOn",
                table: "teacher_comments");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_SchoolId_IsReview_CreatedOn",
                table: "teacher_comments");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_SchoolId_TeacherName_IsReview",
                table: "teacher_comments");

            migrationBuilder.DropIndex(
                name: "IX_teacher_comments_SchoolId_UserId",
                table: "teacher_comments");

            if (isNpgsql)
            {
                migrationBuilder.DropIndex(
                    name: "teacher_comments_search_idx",
                    table: "teacher_comments");
            }

            migrationBuilder.DropIndex(
                name: "IX_sensitive_words_SchoolId_Word",
                table: "sensitive_words");

            migrationBuilder.DropIndex(
                name: "IX_reports_SchoolId_ReporterMemberId",
                table: "reports");

            migrationBuilder.DropIndex(
                name: "IX_reports_SchoolId_ReporterUserId_TargetType_TargetId",
                table: "reports");

            migrationBuilder.DropIndex(
                name: "IX_reports_SchoolId_ReviewerMemberId",
                table: "reports");

            migrationBuilder.DropIndex(
                name: "IX_reports_SchoolId_Status_CreatedAt",
                table: "reports");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_posts_SchoolId_Id",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_SchoolId_IsReview_CreatedAt_Id",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_SchoolId_IsReview_TagId_CreatedAt",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_SchoolId_TagId",
                table: "posts");

            migrationBuilder.DropIndex(
                name: "IX_posts_SchoolId_UserId_CreatedAt",
                table: "posts");

            if (isNpgsql)
            {
                migrationBuilder.DropIndex(
                    name: "posts_search_idx",
                    table: "posts");
            }

            migrationBuilder.DropIndex(
                name: "IX_PostModelUserModel1_SchoolId_DislikesPostsId",
                table: "PostModelUserModel1");

            migrationBuilder.DropIndex(
                name: "IX_PostModelUserModel1_SchoolId_DislikeUsersId",
                table: "PostModelUserModel1");

            migrationBuilder.DropIndex(
                name: "IX_PostModelUserModel_SchoolId_LikePostsId",
                table: "PostModelUserModel");

            migrationBuilder.DropIndex(
                name: "IX_PostModelUserModel_SchoolId_LikeUsersId",
                table: "PostModelUserModel");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_post_tags_SchoolId_Id",
                table: "post_tags");

            migrationBuilder.DropIndex(
                name: "IX_post_tags_SchoolId_NormalizedName",
                table: "post_tags");

            migrationBuilder.DropIndex(
                name: "IX_notifications_SchoolId_UserId_CreatedAt",
                table: "notifications");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_comments_SchoolId_Id",
                table: "comments");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_comments_SchoolId_PostId_Id",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_SchoolId_IsReview_CreatedAt",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_SchoolId_PostId_IsReview",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_SchoolId_PostId_ParentCommentId",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_comments_SchoolId_UserId",
                table: "comments");

            migrationBuilder.DropIndex(
                name: "IX_CommentModelUserModel1_SchoolId_DislikesCommentsId",
                table: "CommentModelUserModel1");

            migrationBuilder.DropIndex(
                name: "IX_CommentModelUserModel1_SchoolId_DislikeUsersId",
                table: "CommentModelUserModel1");

            migrationBuilder.DropIndex(
                name: "IX_CommentModelUserModel_SchoolId_LikeCommentsId",
                table: "CommentModelUserModel");

            migrationBuilder.DropIndex(
                name: "IX_CommentModelUserModel_SchoolId_LikeUsersId",
                table: "CommentModelUserModel");

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "user_follows",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "user_blocks",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "teacher_comments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "sensitive_words",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "reports",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "posts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "PostModelUserModel1",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "PostModelUserModel",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "post_tags",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedName",
                table: "post_tags",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "notifications",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "comments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "CommentModelUserModel1",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "SchoolId",
                table: "CommentModelUserModel",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.CreateIndex(
                name: "IX_user_follows_FollowingId",
                table: "user_follows",
                column: "FollowingId");

            migrationBuilder.CreateIndex(
                name: "IX_user_blocks_BlockedUsersId",
                table: "user_blocks",
                column: "BlockedUsersId");

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_CourseName_IsReview_CreatedOn",
                table: "teacher_comments",
                columns: new[] { "CourseName", "IsReview", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_IsReview",
                table: "teacher_comments",
                column: "IsReview");

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_TeacherName",
                table: "teacher_comments",
                column: "TeacherName");

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_TeacherName_IsReview",
                table: "teacher_comments",
                columns: new[] { "TeacherName", "IsReview" });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_comments_UserId",
                table: "teacher_comments",
                column: "UserId");

            if (isNpgsql)
            {
                migrationBuilder.CreateIndex(
                    name: "teacher_comments_search_idx",
                    table: "teacher_comments",
                    column: "Key")
                    .Annotation("ParadeDB:IndexFields", new[] { "\"Key\"", "(\"TeacherName\"::pdb.chinese_compatible)", "(\"CourseName\"::pdb.chinese_compatible)", "\"IsReview\"", "\"CreatedOn\"" })
                    .Annotation("ParadeDB:IndexKeyField", "Key");
            }

            migrationBuilder.CreateIndex(
                name: "IX_sensitive_words_Word",
                table: "sensitive_words",
                column: "Word",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_ReporterUserId_TargetType_TargetId",
                table: "reports",
                columns: new[] { "ReporterUserId", "TargetType", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_Status_CreatedAt",
                table: "reports",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_IsReview_CreatedAt",
                table: "posts",
                columns: new[] { "IsReview", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_IsReview_TagId_CreatedAt",
                table: "posts",
                columns: new[] { "IsReview", "TagId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_posts_TagId",
                table: "posts",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_posts_UserId_CreatedAt",
                table: "posts",
                columns: new[] { "UserId", "CreatedAt" });

            if (isNpgsql)
            {
                migrationBuilder.CreateIndex(
                    name: "posts_search_idx",
                    table: "posts",
                    column: "Id")
                    .Annotation("ParadeDB:IndexFields", new[] { "\"Id\"", "(\"Title\"::pdb.chinese_compatible)", "(\"Content\"::pdb.chinese_compatible)", "\"IsReview\"", "\"TagId\"", "\"CreatedAt\"" })
                    .Annotation("ParadeDB:IndexKeyField", "Id");
            }

            migrationBuilder.CreateIndex(
                name: "IX_PostModelUserModel1_DislikesPostsId",
                table: "PostModelUserModel1",
                column: "DislikesPostsId");

            migrationBuilder.CreateIndex(
                name: "IX_PostModelUserModel_LikeUsersId",
                table: "PostModelUserModel",
                column: "LikeUsersId");

            migrationBuilder.CreateIndex(
                name: "IX_post_tags_Name",
                table: "post_tags",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notifications_UserId",
                table: "notifications",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_comments_IsReview_CreatedAt",
                table: "comments",
                columns: new[] { "IsReview", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_comments_ParentCommentId",
                table: "comments",
                column: "ParentCommentId");

            migrationBuilder.CreateIndex(
                name: "IX_comments_PostId",
                table: "comments",
                column: "PostId");

            migrationBuilder.CreateIndex(
                name: "IX_comments_PostId_IsReview",
                table: "comments",
                columns: new[] { "PostId", "IsReview" });

            migrationBuilder.CreateIndex(
                name: "IX_comments_UserId",
                table: "comments",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_CommentModelUserModel1_DislikesCommentsId",
                table: "CommentModelUserModel1",
                column: "DislikesCommentsId");

            migrationBuilder.CreateIndex(
                name: "IX_CommentModelUserModel_LikeUsersId",
                table: "CommentModelUserModel",
                column: "LikeUsersId");

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel_comments_LikeCommentsId",
                table: "CommentModelUserModel",
                column: "LikeCommentsId",
                principalTable: "comments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel_users_LikeUsersId",
                table: "CommentModelUserModel",
                column: "LikeUsersId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel1_comments_DislikesCommentsId",
                table: "CommentModelUserModel1",
                column: "DislikesCommentsId",
                principalTable: "comments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CommentModelUserModel1_users_DislikeUsersId",
                table: "CommentModelUserModel1",
                column: "DislikeUsersId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_comments_comments_ParentCommentId",
                table: "comments",
                column: "ParentCommentId",
                principalTable: "comments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_comments_posts_PostId",
                table: "comments",
                column: "PostId",
                principalTable: "posts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_comments_users_UserId",
                table: "comments",
                column: "UserId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_notifications_users_UserId",
                table: "notifications",
                column: "UserId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel_posts_LikePostsId",
                table: "PostModelUserModel",
                column: "LikePostsId",
                principalTable: "posts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel_users_LikeUsersId",
                table: "PostModelUserModel",
                column: "LikeUsersId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel1_posts_DislikesPostsId",
                table: "PostModelUserModel1",
                column: "DislikesPostsId",
                principalTable: "posts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_PostModelUserModel1_users_DislikeUsersId",
                table: "PostModelUserModel1",
                column: "DislikeUsersId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_posts_post_tags_TagId",
                table: "posts",
                column: "TagId",
                principalTable: "post_tags",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_posts_users_UserId",
                table: "posts",
                column: "UserId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_teacher_comments_users_UserId",
                table: "teacher_comments",
                column: "UserId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_blocks_users_BlockedById",
                table: "user_blocks",
                column: "BlockedById",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_blocks_users_BlockedUsersId",
                table: "user_blocks",
                column: "BlockedUsersId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_follows_users_FollowersId",
                table: "user_follows",
                column: "FollowersId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_follows_users_FollowingId",
                table: "user_follows",
                column: "FollowingId",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);


            // 收紧期间的变更没有日志，旧批次不能再作为收紧依据，须以新批次重新建立基线并对账。
            migrationBuilder.Sql("UPDATE \"school_backfill_batches\" SET \"Status\" = 'Superseded';");
            SchoolMigrationSql.CreateChangeCapture(migrationBuilder);
        }
    }
}
