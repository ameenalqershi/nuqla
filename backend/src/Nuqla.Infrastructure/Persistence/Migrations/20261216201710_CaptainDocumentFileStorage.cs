using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaptainDocumentFileStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                schema: "support",
                table: "ticket_attachments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "ticket");

            migrationBuilder.AddColumn<string>(
                name: "ReuploadInstructions",
                schema: "captain_onboarding",
                table: "document_reviews",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "document_file_views",
                schema: "captain_onboarding",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_document_file_views", x => x.Id);
                    table.ForeignKey(
                        name: "FK_document_file_views_document_reviews_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "captain_onboarding",
                        principalTable: "document_reviews",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachment_purpose",
                schema: "support",
                table: "ticket_attachments",
                sql: "\"Purpose\" IN ('ticket','identity','vehicleDocument') AND (\"TicketId\" IS NULL OR \"Purpose\" = 'ticket')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_document_instructions",
                schema: "captain_onboarding",
                table: "document_reviews",
                sql: "\"ReuploadInstructions\" IS NULL OR (\"State\" = 'Rejected' AND length(btrim(\"ReuploadInstructions\")) > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_document_file_views_DocumentId_ReviewerId",
                schema: "captain_onboarding",
                table: "document_file_views",
                columns: new[] { "DocumentId", "ReviewerId" });
            migrationBuilder.Sql("""
                CREATE FUNCTION captain_onboarding.protect_document_file_view() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN RAISE EXCEPTION 'Document file access history is immutable' USING ERRCODE='23514'; END;
                $fn$;
                CREATE TRIGGER protect_document_file_view BEFORE UPDATE OR DELETE OR TRUNCATE ON captain_onboarding.document_file_views
                    FOR EACH STATEMENT EXECUTE FUNCTION captain_onboarding.protect_document_file_view();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM captain_onboarding.document_file_views) OR
                        EXISTS(SELECT 1 FROM support.ticket_attachments WHERE "Purpose"<>'ticket') OR
                        EXISTS(SELECT 1 FROM captain_onboarding.document_reviews WHERE "ReuploadInstructions" IS NOT NULL)
                    THEN RAISE EXCEPTION 'Cannot discard captain document files or access history' USING ERRCODE='23514'; END IF;
                END $fn$;
                DROP TRIGGER protect_document_file_view ON captain_onboarding.document_file_views;
                DROP FUNCTION captain_onboarding.protect_document_file_view();
                """);
            migrationBuilder.DropTable(
                name: "document_file_views",
                schema: "captain_onboarding");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attachment_purpose",
                schema: "support",
                table: "ticket_attachments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_document_instructions",
                schema: "captain_onboarding",
                table: "document_reviews");

            migrationBuilder.DropColumn(
                name: "Purpose",
                schema: "support",
                table: "ticket_attachments");

            migrationBuilder.DropColumn(
                name: "ReuploadInstructions",
                schema: "captain_onboarding",
                table: "document_reviews");
        }
    }
}
