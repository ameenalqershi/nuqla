using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <summary>Five operations left the contract because no screen used them and the API never served them:
    /// map context, captain locations, the vehicle list, the report summary and the event list. Their
    /// permissions are taken off every account and role, since a role saved with one of them again would be
    /// refused. Nothing else changes, and the schema is the same.</summary>
    [DbContext(typeof(NuqlaDbContext))]
    [Migration("20261221190000_RemoveUnservedPermissions")]
    public partial class RemoveUnservedPermissions : Migration
    {
        public static readonly string[] Removed = ["map-01.getMapContext", "map-01.listCaptainLocations", "cap-02.listVehicles",
            "adm-01.getReportSummary", "adm-01.listEvents"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "identity.accounts", "\"authorization\".staff_roles" })
                migrationBuilder.Sql($"""
                    UPDATE {table} SET "Permissions" = ARRAY(SELECT p FROM unnest("Permissions") AS p
                        WHERE p <> ALL (ARRAY['{string.Join("','", Removed)}']))
                    WHERE "Permissions" && ARRAY['{string.Join("','", Removed)}'];
                    """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The removed permissions open nothing; there is nothing to give back.
        }
    }
}
