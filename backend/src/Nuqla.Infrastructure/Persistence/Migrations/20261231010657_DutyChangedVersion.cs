using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DutyChangedVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ChangedVersion",
                schema: "fleet",
                table: "captain_duty",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // What is stored cannot tell a change from a new position. The version itself ends the
            // offers that wait at this moment, and those live for seconds.
            migrationBuilder.Sql("""UPDATE fleet.captain_duty SET "ChangedVersion" = "Version";""");

            migrationBuilder.AddCheckConstraint(
                name: "ck_duty_changed",
                schema: "fleet",
                table: "captain_duty",
                sql: "\"ChangedVersion\" BETWEEN 1 AND \"Version\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_duty_changed",
                schema: "fleet",
                table: "captain_duty");

            migrationBuilder.DropColumn(
                name: "ChangedVersion",
                schema: "fleet",
                table: "captain_duty");
        }
    }
}
