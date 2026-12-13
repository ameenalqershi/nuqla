using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SupportStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "support");

            migrationBuilder.CreateTable(
                name: "notice_drafts",
                schema: "support",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    Audience = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RecipientCount = table.Column<int>(type: "integer", nullable: false),
                    RecipientFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CityId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScheduledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notice_drafts", x => x.Id);
                    table.CheckConstraint("ck_notice_draft_audience", "\"Audience\" IN ('riders','captains','staff','all')");
                    table.CheckConstraint("ck_notice_draft_count", "\"RecipientCount\" >= 0");
                    table.CheckConstraint("ck_notice_draft_expiry", "\"ExpiresAt\" > \"CreatedAt\"");
                });

            migrationBuilder.CreateTable(
                name: "notices",
                schema: "support",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    Kind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResourceKind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeliveryStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DeliveryUpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notices", x => x.Id);
                    table.CheckConstraint("ck_notice_delivery", "\"DeliveryStatus\" IN ('Pending','Delivered','Failed')");
                    table.CheckConstraint("ck_notice_read", "\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\"");
                    table.CheckConstraint("ck_notice_resource", "(\"ResourceId\" IS NULL) = (\"ResourceKind\" IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "tickets",
                schema: "support",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequesterId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequesterRole = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AssignedStaffId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosureReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    messages = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tickets", x => x.Id);
                    table.CheckConstraint("ck_ticket_closed", "(\"Status\" = 'Closed') = (\"ClosedAt\" IS NOT NULL AND \"ClosureReason\" IS NOT NULL)");
                    table.CheckConstraint("ck_ticket_role", "\"RequesterRole\" IN ('Rider','Captain')");
                    table.CheckConstraint("ck_ticket_status", "\"Status\" IN ('Open','InProgress','Closed')");
                    table.CheckConstraint("ck_ticket_version", "\"Version\" >= 1");
                });

            migrationBuilder.CreateTable(
                name: "ticket_attachments",
                schema: "support",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ObjectVersion = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    FailureCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TicketId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_attachments", x => x.Id);
                    table.CheckConstraint("ck_attachment_expiry", "\"ExpiresAt\" > \"CreatedAt\"");
                    table.CheckConstraint("ck_attachment_link", "\"TicketId\" IS NULL OR \"Status\" = 'Ready'");
                    table.CheckConstraint("ck_attachment_ready", "(\"Status\" = 'Ready') = (\"ObjectVersion\" IS NOT NULL)");
                    table.CheckConstraint("ck_attachment_sha256", "\"Sha256\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_attachment_size", "\"SizeBytes\" BETWEEN 1 AND 20971520");
                    table.CheckConstraint("ck_attachment_status", "\"Status\" IN ('Pending','Verifying','Ready','Rejected','Expired')");
                    table.CheckConstraint("ck_attachment_version", "\"Version\" >= 1");
                    table.ForeignKey(
                        name: "FK_ticket_attachments_tickets_TicketId",
                        column: x => x.TicketId,
                        principalSchema: "support",
                        principalTable: "tickets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notice_drafts_CreatorId_ExpiresAt",
                schema: "support",
                table: "notice_drafts",
                columns: new[] { "CreatorId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_notices_RecipientId_Id",
                schema: "support",
                table: "notices",
                columns: new[] { "RecipientId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_attachments_OwnerId_Id",
                schema: "support",
                table: "ticket_attachments",
                columns: new[] { "OwnerId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_attachments_TicketId_Id",
                schema: "support",
                table: "ticket_attachments",
                columns: new[] { "TicketId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_AssignedStaffId_Status_Id",
                schema: "support",
                table: "tickets",
                columns: new[] { "AssignedStaffId", "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_RequesterId_Id",
                schema: "support",
                table: "tickets",
                columns: new[] { "RequesterId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notice_drafts",
                schema: "support");

            migrationBuilder.DropTable(
                name: "notices",
                schema: "support");

            migrationBuilder.DropTable(
                name: "ticket_attachments",
                schema: "support");

            migrationBuilder.DropTable(
                name: "tickets",
                schema: "support");
        }
    }
}
