using System;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketOurs.Data.Migrations
{
    /// <inheritdoc />
    public partial class MultiSchoolAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 只新增列与表。代次从 1 开始，功能开关对已有学校保持开启。
            migrationBuilder.AddColumn<int>(
                name: "SessionVersion",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "TargetMemberId",
                table: "transfer_requests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CampusNamespaces",
                table: "schools",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "schools",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "HotListEnabled",
                table: "schools",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoUrl",
                table: "schools",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MemberLimit",
                table: "schools",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PostReviewRequired",
                table: "schools",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "ProvisioningError",
                table: "schools",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProvisioningStep",
                table: "schools",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Region",
                table: "schools",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SessionEpoch",
                table: "schools",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "TeacherReviewEnabled",
                table: "schools",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplateId",
                table: "schools",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TemplateVersion",
                table: "schools",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerifiedDomains",
                table: "schools",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "AccessVersion",
                table: "school_members",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuspendedAt",
                table: "school_members",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuspensionReason",
                table: "school_members",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuedByMemberId",
                table: "school_invites",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplateKey",
                table: "post_tags",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "account_appeals",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MemberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    TargetId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Statement = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DecidedByAccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_appeals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_account_appeals_school_members_SchoolId_MemberId",
                        columns: x => new { x.SchoolId, x.MemberId },
                        principalTable: "school_members",
                        principalColumns: new[] { "SchoolId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "platform_operations",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorAccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Command = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Result = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_operations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "school_enrollments",
                columns: table => new
                {
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MemberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_enrollments", x => new { x.SchoolId, x.RequestId });
                    table.ForeignKey(
                        name: "FK_school_enrollments_school_members_SchoolId_MemberId",
                        columns: x => new { x.SchoolId, x.MemberId },
                        principalTable: "school_members",
                        principalColumns: new[] { "SchoolId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "school_provisioning_operations",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TemplateId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TemplateVersion = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Step = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ActorAccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_provisioning_operations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_school_provisioning_operations_schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "schools",
                keyColumn: "Id",
                keyValue: "sch_407ae6932065ba50da0044dd090d3973",
                columns: new[] { "CampusNamespaces", "Description", "HotListEnabled", "LogoUrl", "MemberLimit", "PostReviewRequired", "ProvisioningError", "ProvisioningStep", "Region", "SessionEpoch", "TeacherReviewEnabled", "TemplateId", "TemplateVersion", "VerifiedDomains" },
                values: new object[] { "", "", true, null, null, true, null, null, "", 1, true, null, null, "" });

            migrationBuilder.CreateIndex(
                name: "IX_post_tags_SchoolId_TemplateKey",
                table: "post_tags",
                columns: new[] { "SchoolId", "TemplateKey" },
                unique: true,
                filter: "\"TemplateKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_account_appeals_AccountId_CreatedAt",
                table: "account_appeals",
                columns: new[] { "AccountId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_account_appeals_SchoolId_MemberId",
                table: "account_appeals",
                columns: new[] { "SchoolId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_account_appeals_Status_CreatedAt",
                table: "account_appeals",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_platform_operations_ActorAccountId_Command_TargetId_Idempot~",
                table: "platform_operations",
                columns: new[] { "ActorAccountId", "Command", "TargetId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_school_enrollments_SchoolId_MemberId",
                table: "school_enrollments",
                columns: new[] { "SchoolId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_school_provisioning_operations_SchoolId_CreatedAt",
                table: "school_provisioning_operations",
                columns: new[] { "SchoolId", "CreatedAt" });

            // 已有冻结成员视为存在处分记录，重入须平台复核。
            migrationBuilder.Sql("UPDATE \"school_members\" SET \"SuspendedAt\" = \"UpdatedAt\", \"SuspensionReason\" = 'legacy-disabled' WHERE \"Status\" = 'Suspended';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            SchoolMigrationSql.RequireSingleSchool(migrationBuilder);

            migrationBuilder.DropTable(
                name: "account_appeals");

            migrationBuilder.DropTable(
                name: "platform_operations");

            migrationBuilder.DropTable(
                name: "school_enrollments");

            migrationBuilder.DropTable(
                name: "school_provisioning_operations");

            migrationBuilder.DropIndex(
                name: "IX_post_tags_SchoolId_TemplateKey",
                table: "post_tags");

            migrationBuilder.DropColumn(
                name: "SessionVersion",
                table: "users");

            migrationBuilder.DropColumn(
                name: "TargetMemberId",
                table: "transfer_requests");

            migrationBuilder.DropColumn(
                name: "CampusNamespaces",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "HotListEnabled",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "LogoUrl",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "MemberLimit",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "PostReviewRequired",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "ProvisioningError",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "ProvisioningStep",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "Region",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "SessionEpoch",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "TeacherReviewEnabled",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "TemplateId",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "TemplateVersion",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "VerifiedDomains",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "AccessVersion",
                table: "school_members");

            migrationBuilder.DropColumn(
                name: "SuspendedAt",
                table: "school_members");

            migrationBuilder.DropColumn(
                name: "SuspensionReason",
                table: "school_members");

            migrationBuilder.DropColumn(
                name: "IssuedByMemberId",
                table: "school_invites");

            migrationBuilder.DropColumn(
                name: "TemplateKey",
                table: "post_tags");
        }
    }
}
