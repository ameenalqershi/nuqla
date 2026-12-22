using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <summary>When a report artifact was finished, so it cannot be fetched before it existed (#117).
    /// The export worker always gives a finished artifact one hour, so earlier ready rows are dated an hour before
    /// their expiry.</summary>
    [DbContext(typeof(NuqlaDbContext))]
    [Migration("20261222090000_ReportExportReadyAt")]
    public partial class ReportExportReadyAt : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ready_at", schema: "reporting", table: "exports",
                type: "timestamp with time zone", nullable: true);
            migrationBuilder.Sql("""
                UPDATE reporting.exports SET ready_at = expires_at - interval '1 hour'
                WHERE status = 'Ready' AND ready_at IS NULL;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropColumn(name: "ready_at", schema: "reporting", table: "exports");
    }
}
