using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <summary>The city of a finished report file. A file of before without a chosen city does not say
    /// whose it is: only staff of every city may still read it, for the hour that is left of it.</summary>
    public partial class ReportExportCity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "city_id",
                schema: "reporting",
                table: "exports",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE reporting.exports SET city_id = (selection ->> 'CityId')::uuid WHERE status = 'Ready';
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_export_city",
                schema: "reporting",
                table: "exports",
                sql: "city_id IS NULL OR status = 'Ready'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_report_export_city",
                schema: "reporting",
                table: "exports");

            migrationBuilder.DropColumn(
                name: "city_id",
                schema: "reporting",
                table: "exports");
        }
    }
}
