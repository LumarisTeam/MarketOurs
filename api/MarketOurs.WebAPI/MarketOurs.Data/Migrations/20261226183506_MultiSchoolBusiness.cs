using System;
using MarketOurs.Data.Schools;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketOurs.Data.Migrations
{
    /// <inheritdoc />
    public partial class MultiSchoolBusiness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DeliveryPaused",
                table: "schools",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RequestLimitPerMinute",
                table: "schools",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UploadLimitPerDay",
                table: "schools",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Error",
                table: "school_events",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HandedOffAt",
                table: "school_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeaseUntil",
                table: "school_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAt",
                table: "school_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "school_events",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ContentType",
                table: "attachments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAt",
                table: "attachments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Size",
                table: "attachments",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "device_bindings",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchoolId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MemberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SessionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountVersion = table.Column<int>(type: "integer", nullable: false),
                    AccessVersion = table.Column<int>(type: "integer", nullable: false),
                    SchoolEpoch = table.Column<int>(type: "integer", nullable: false),
                    Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Token = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_device_bindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_device_bindings_school_members_SchoolId_MemberId",
                        columns: x => new { x.SchoolId, x.MemberId },
                        principalTable: "school_members",
                        principalColumns: new[] { "SchoolId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "schools",
                keyColumn: "Id",
                keyValue: "sch_407ae6932065ba50da0044dd090d3973",
                columns: new[] { "DeliveryPaused", "RequestLimitPerMinute", "UploadLimitPerDay" },
                values: new object[] { false, null, null });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_SchoolId_Status_ExpiresAt",
                table: "attachments",
                columns: new[] { "SchoolId", "Status", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_SchoolId_MemberId",
                table: "device_bindings",
                columns: new[] { "SchoolId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_TokenHash",
                table: "device_bindings",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            SchoolMigrationSql.RequireSingleSchool(migrationBuilder);
            migrationBuilder.DropTable(
                name: "device_bindings");

            migrationBuilder.DropIndex(
                name: "IX_attachments_SchoolId_Status_ExpiresAt",
                table: "attachments");

            migrationBuilder.DropColumn(
                name: "DeliveryPaused",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "RequestLimitPerMinute",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "UploadLimitPerDay",
                table: "schools");

            migrationBuilder.DropColumn(
                name: "Error",
                table: "school_events");

            migrationBuilder.DropColumn(
                name: "HandedOffAt",
                table: "school_events");

            migrationBuilder.DropColumn(
                name: "LeaseUntil",
                table: "school_events");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                table: "school_events");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "school_events");

            migrationBuilder.DropColumn(
                name: "ContentType",
                table: "attachments");

            migrationBuilder.DropColumn(
                name: "ExpiresAt",
                table: "attachments");

            migrationBuilder.DropColumn(
                name: "Size",
                table: "attachments");
        }
    }
}
