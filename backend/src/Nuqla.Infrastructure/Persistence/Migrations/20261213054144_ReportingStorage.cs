using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportingStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reporting");

            migrationBuilder.CreateTable(
                name: "exports",
                schema: "reporting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    selection = table.Column<string>(type: "jsonb", nullable: false),
                    format = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    artifact_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    artifact_deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_exports", x => x.id);
                    table.CheckConstraint("ck_report_export_artifact", "artifact_key IS NULL OR artifact_key = 'report-exports/' || replace(owner_id::text, '-', '') || '/' || replace(id::text, '-', '') || '.' || format");
                    table.CheckConstraint("ck_report_export_deleted", "artifact_deleted_at IS NULL OR (status = 'Ready' AND expires_at IS NOT NULL AND artifact_deleted_at >= expires_at)");
                    table.CheckConstraint("ck_report_export_format", "format IN ('csv','pdf')");
                    table.CheckConstraint("ck_report_export_owner", "owner_id <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("ck_report_export_ready", "(status = 'Ready' AND expires_at IS NOT NULL AND artifact_key IS NOT NULL) OR (status <> 'Ready' AND expires_at IS NULL AND artifact_key IS NULL)");
                    table.CheckConstraint("ck_report_export_status", "status IN ('Queued','Running','Ready','Failed')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_exports_expires_at_id",
                schema: "reporting",
                table: "exports",
                columns: new[] { "expires_at", "id" },
                filter: "status = 'Ready' AND artifact_deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_exports_owner_id_id",
                schema: "reporting",
                table: "exports",
                columns: new[] { "owner_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_exports_status_id",
                schema: "reporting",
                table: "exports",
                columns: new[] { "status", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "exports",
                schema: "reporting");
        }
    }
}
