using System;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MarketOurs.Data.Migrations
{
    /// <inheritdoc />
    public partial class MultiSchoolExpansion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 只新增表与可空归属列，保留全部旧字段、外键与唯一约束，旧版本应用可继续运行。
            var isNpgsql = migrationBuilder.ActiveProvider == SchoolMigrationSql.Npgsql;

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "user_follows",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "user_blocks",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "teacher_comments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "sensitive_words",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReporterMemberId",
                table: "reports",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewerMemberId",
                table: "reports",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "reports",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "posts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "PostModelUserModel1",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "PostModelUserModel",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedName",
                table: "post_tags",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "post_tags",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "notifications",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "comments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "CommentModelUserModel1",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchoolId",
                table: "CommentModelUserModel",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "external_identities",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Namespace = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_external_identities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_external_identities_users_AccountId",
                        column: x => x.AccountId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "platform_roles",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    GrantedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    GrantedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevokedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_roles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_platform_roles_users_AccountId",
                        column: x => x.AccountId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "school_backfill_baseline",
                columns: table => new
                {
                    BatchId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TableName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Key1 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Key2 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_backfill_baseline", x => new { x.BatchId, x.TableName, x.Key1, x.Key2 });
                });

            migrationBuilder.CreateTable(
                name: "school_backfill_checkpoints",
                columns: table => new
                {
                    BatchId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Step = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Processed = table.Column<long>(type: "bigint", nullable: false),
                    Completed = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_backfill_checkpoints", x => new { x.BatchId, x.Step });
                });

            migrationBuilder.CreateTable(
                name: "school_change_log",
                columns: table => new
                {
                    Seq = table.Column<long>(type: isNpgsql ? "bigint" : "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TableName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Key1 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Key2 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Op = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    BaselineBatchId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProcessedBatchId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_change_log", x => x.Seq);
                });

            migrationBuilder.CreateTable(
                name: "school_reconciliation_reports",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BatchId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RunNumber = table.Column<int>(type: "integer", nullable: false),
                    Passed = table.Column<bool>(type: "boolean", nullable: false),
                    Report = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_reconciliation_reports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "schools",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StatusBeforeSuspension = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ReadPolicy = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    JoinPolicy = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProvisioningStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PolicyVersion = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schools", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "audit_events",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OperationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ActorAccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ActorMemberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TargetType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BeforeState = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    AfterState = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    RequestId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_audit_events_schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "school_backfill_batches",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RunCount = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReconciledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_backfill_batches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_school_backfill_batches_schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "school_events",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TargetId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MemberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DedupKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Payload = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_school_events_schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "school_invites",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CodeDigest = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RecipientDigest = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    MaxUses = table.Column<int>(type: "integer", nullable: false),
                    UsedCount = table.Column<int>(type: "integer", nullable: false),
                    IssuedByAccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_invites", x => x.Id);
                    table.UniqueConstraint("AK_school_invites_SchoolId_Id", x => new { x.SchoolId, x.Id });
                    table.ForeignKey(
                        name: "FK_school_invites_schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "school_members",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Avatar = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Info = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    JoinSource = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    VerifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PushSettings = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LeftAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_members", x => x.Id);
                    table.UniqueConstraint("AK_school_members_SchoolId_Id", x => new { x.SchoolId, x.Id });
                    table.ForeignKey(
                        name: "FK_school_members_schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_school_members_users_AccountId",
                        column: x => x.AccountId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "school_invite_uses",
                columns: table => new
                {
                    InviteId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    UsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_school_invite_uses", x => new { x.InviteId, x.AccountId });
                    table.ForeignKey(
                        name: "FK_school_invite_uses_school_invites_SchoolId_InviteId",
                        columns: x => new { x.SchoolId, x.InviteId },
                        principalTable: "school_invites",
                        principalColumns: new[] { "SchoolId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_school_invite_uses_users_AccountId",
                        column: x => x.AccountId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "attachments",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MemberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ObjectKeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ObjectKey = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IsLegacyPublic = table.Column<bool>(type: "boolean", nullable: false),
                    IsExternal = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attachments", x => x.Id);
                    table.UniqueConstraint("AK_attachments_SchoolId_Id", x => new { x.SchoolId, x.Id });
                    table.ForeignKey(
                        name: "FK_attachments_schools_SchoolId",
                        column: x => x.SchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transfer_requests",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceSchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceMemberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceMemberVersion = table.Column<int>(type: "integer", nullable: false),
                    TargetSchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    InviteId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    DecidedByAccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transfer_requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_transfer_requests_school_members_SourceSchoolId_SourceMembe~",
                        columns: x => new { x.SourceSchoolId, x.SourceMemberId },
                        principalTable: "school_members",
                        principalColumns: new[] { "SchoolId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transfer_requests_schools_TargetSchoolId",
                        column: x => x.TargetSchoolId,
                        principalTable: "schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transfer_requests_users_AccountId",
                        column: x => x.AccountId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attachment_references",
                columns: table => new
                {
                    AttachmentId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OwnerType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OwnerId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attachment_references", x => new { x.AttachmentId, x.OwnerType, x.OwnerId, x.Position });
                    table.ForeignKey(
                        name: "FK_attachment_references_attachments_SchoolId_AttachmentId",
                        columns: x => new { x.SchoolId, x.AttachmentId },
                        principalTable: "attachments",
                        principalColumns: new[] { "SchoolId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "schools",
                columns: new[] { "Id", "CreatedAt", "JoinPolicy", "Name", "PolicyVersion", "ProvisioningStatus", "ReadPolicy", "Slug", "Status", "StatusBeforeSuspension", "UpdatedAt", "Version" },
                values: new object[] { "sch_407ae6932065ba50da0044dd090d3973", new DateTime(2026, 12, 27, 0, 0, 0, 0, DateTimeKind.Utc), "Open", "西安建筑科技大学", 1, "Ready", "Public", "xauat", "Active", null, new DateTime(2026, 12, 27, 0, 0, 0, 0, DateTimeKind.Utc), 1 });

            migrationBuilder.CreateIndex(
                name: "IX_attachment_references_SchoolId_AttachmentId",
                table: "attachment_references",
                columns: new[] { "SchoolId", "AttachmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_attachment_references_SchoolId_OwnerType_OwnerId",
                table: "attachment_references",
                columns: new[] { "SchoolId", "OwnerType", "OwnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_SchoolId_MemberId",
                table: "attachments",
                columns: new[] { "SchoolId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_SchoolId_ObjectKeyHash",
                table: "attachments",
                columns: new[] { "SchoolId", "ObjectKeyHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_OperationId",
                table: "audit_events",
                column: "OperationId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_SchoolId_CreatedAt",
                table: "audit_events",
                columns: new[] { "SchoolId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_external_identities_AccountId",
                table: "external_identities",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_external_identities_Namespace_Subject",
                table: "external_identities",
                columns: new[] { "Namespace", "Subject" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_platform_roles_AccountId_Role",
                table: "platform_roles",
                columns: new[] { "AccountId", "Role" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_school_backfill_batches_SchoolId",
                table: "school_backfill_batches",
                column: "SchoolId");

            migrationBuilder.CreateIndex(
                name: "IX_school_change_log_ProcessedBatchId",
                table: "school_change_log",
                column: "ProcessedBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_school_change_log_TableName_Key1_Key2_Seq",
                table: "school_change_log",
                columns: new[] { "TableName", "Key1", "Key2", "Seq" });

            migrationBuilder.CreateIndex(
                name: "IX_school_events_SchoolId_DedupKey",
                table: "school_events",
                columns: new[] { "SchoolId", "DedupKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_school_events_SchoolId_Status_CreatedAt",
                table: "school_events",
                columns: new[] { "SchoolId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_school_invite_uses_AccountId",
                table: "school_invite_uses",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_school_invite_uses_SchoolId_InviteId",
                table: "school_invite_uses",
                columns: new[] { "SchoolId", "InviteId" });

            migrationBuilder.CreateIndex(
                name: "IX_school_invite_uses_SchoolId_RequestId",
                table: "school_invite_uses",
                columns: new[] { "SchoolId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_school_invites_CodeDigest",
                table: "school_invites",
                column: "CodeDigest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_school_members_AccountId_current",
                table: "school_members",
                column: "AccountId",
                unique: true,
                filter: "\"Status\" IN ('Active', 'Suspended')");

            migrationBuilder.CreateIndex(
                name: "IX_school_members_SchoolId_AccountId",
                table: "school_members",
                columns: new[] { "SchoolId", "AccountId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_school_members_SchoolId_Status_JoinedAt",
                table: "school_members",
                columns: new[] { "SchoolId", "Status", "JoinedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_school_reconciliation_reports_BatchId_RunNumber",
                table: "school_reconciliation_reports",
                columns: new[] { "BatchId", "RunNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_schools_Slug",
                table: "schools",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_transfer_requests_AccountId_pending",
                table: "transfer_requests",
                column: "AccountId",
                unique: true,
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_transfer_requests_SourceSchoolId_SourceMemberId",
                table: "transfer_requests",
                columns: new[] { "SourceSchoolId", "SourceMemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_transfer_requests_TargetSchoolId",
                table: "transfer_requests",
                column: "TargetSchoolId");

            SchoolMigrationSql.CreateChangeCapture(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            SchoolMigrationSql.RequireSingleSchool(migrationBuilder);
            SchoolMigrationSql.DropChangeCapture(migrationBuilder);

            migrationBuilder.DropTable(
                name: "attachment_references");

            migrationBuilder.DropTable(
                name: "audit_events");

            migrationBuilder.DropTable(
                name: "external_identities");

            migrationBuilder.DropTable(
                name: "platform_roles");

            migrationBuilder.DropTable(
                name: "school_backfill_baseline");

            migrationBuilder.DropTable(
                name: "school_backfill_batches");

            migrationBuilder.DropTable(
                name: "school_backfill_checkpoints");

            migrationBuilder.DropTable(
                name: "school_change_log");

            migrationBuilder.DropTable(
                name: "school_events");

            migrationBuilder.DropTable(
                name: "school_invite_uses");

            migrationBuilder.DropTable(
                name: "school_reconciliation_reports");

            migrationBuilder.DropTable(
                name: "transfer_requests");

            migrationBuilder.DropTable(
                name: "attachments");

            migrationBuilder.DropTable(
                name: "school_invites");

            migrationBuilder.DropTable(
                name: "school_members");

            migrationBuilder.DropTable(
                name: "schools");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "user_follows");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "user_blocks");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "teacher_comments");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "sensitive_words");

            migrationBuilder.DropColumn(
                name: "ReporterMemberId",
                table: "reports");

            migrationBuilder.DropColumn(
                name: "ReviewerMemberId",
                table: "reports");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "reports");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "posts");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "PostModelUserModel1");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "PostModelUserModel");

            migrationBuilder.DropColumn(
                name: "NormalizedName",
                table: "post_tags");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "post_tags");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "comments");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "CommentModelUserModel1");

            migrationBuilder.DropColumn(
                name: "SchoolId",
                table: "CommentModelUserModel");
        }
    }
}
