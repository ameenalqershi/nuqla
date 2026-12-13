using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FleetStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fleet");

            migrationBuilder.CreateTable(
                name: "captain_duty",
                schema: "fleet",
                columns: table => new
                {
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    LastHeartbeat = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    BreakUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResumeMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    HomeLatitude = table.Column<double>(type: "double precision", nullable: true),
                    HomeLongitude = table.Column<double>(type: "double precision", nullable: true),
                    HomeUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AssignedTrip = table.Column<Guid>(type: "uuid", nullable: true),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_captain_duty", x => x.CaptainId);
                    table.CheckConstraint("ck_duty_break", "(\"State\" = 'Break' AND \"BreakUntil\" IS NOT NULL AND \"ResumeMode\" IN ('Manual','Automatic') AND \"ResumeMode\" IS NOT NULL) OR (\"State\" <> 'Break' AND \"BreakUntil\" IS NULL AND \"ResumeMode\" IS NULL)");
                    table.CheckConstraint("ck_duty_home", "(\"HomeLatitude\" IS NULL AND \"HomeLongitude\" IS NULL AND \"HomeUntil\" IS NULL) OR (\"State\" = 'Online' AND \"HomeLatitude\" IS NOT NULL AND \"HomeLatitude\" BETWEEN -90 AND 90 AND \"HomeLongitude\" IS NOT NULL AND \"HomeLongitude\" BETWEEN -180 AND 180 AND \"HomeUntil\" IS NOT NULL)");
                    table.CheckConstraint("ck_duty_presence", "(\"State\" = 'Offline') = (\"LastHeartbeat\" IS NULL)");
                    table.CheckConstraint("ck_duty_state", "\"State\" IN ('Offline','Online','Break','Busy')");
                    table.CheckConstraint("ck_duty_trip", "(\"State\" = 'Busy') = (\"AssignedTrip\" IS NOT NULL)");
                    table.CheckConstraint("ck_duty_vehicle", "(\"State\" = 'Offline') = (\"VehicleId\" IS NULL)");
                    table.CheckConstraint("ck_duty_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "vehicle_categories",
                schema: "fleet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Seats = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Requirements = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicle_categories", x => x.Id);
                    table.CheckConstraint("ck_category_name", "length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("ck_category_seats", "\"Seats\" > 0");
                    table.CheckConstraint("ck_category_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "vehicles",
                schema: "fleet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Make = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Plate = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Color = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Seats = table.Column<int>(type: "integer", nullable: false),
                    ManufactureYear = table.Column<int>(type: "integer", nullable: false),
                    Approval = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    DetailsVersion = table.Column<long>(type: "bigint", nullable: false),
                    ApprovedCategoryVersion = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicles", x => x.Id);
                    table.CheckConstraint("ck_vehicle_approval_revision", "(\"Approval\" = 'Approved') = (\"ApprovedCategoryVersion\" IS NOT NULL)");
                    table.CheckConstraint("ck_vehicle_capacity", "\"Seats\" > 0");
                    table.CheckConstraint("ck_vehicle_category_revision", "\"ApprovedCategoryVersion\" IS NULL OR \"ApprovedCategoryVersion\" > 0");
                    table.CheckConstraint("ck_vehicle_required_text", "length(btrim(\"Make\")) > 0 AND length(btrim(\"Model\")) > 0 AND length(btrim(\"Plate\")) > 0 AND length(btrim(\"Color\")) > 0");
                    table.CheckConstraint("ck_vehicle_status", "\"Approval\" IN ('Pending','Approved','Rejected','Disabled')");
                    table.CheckConstraint("ck_vehicle_version", "\"DetailsVersion\" BETWEEN 1 AND \"Version\"");
                    table.CheckConstraint("ck_vehicle_year", "\"ManufactureYear\" BETWEEN 1900 AND 2100");
                    table.ForeignKey(
                        name: "FK_vehicles_vehicle_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "fleet",
                        principalTable: "vehicle_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_captain_duty_AssignedTrip",
                schema: "fleet",
                table: "captain_duty",
                column: "AssignedTrip",
                unique: true,
                filter: "\"AssignedTrip\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_CaptainId",
                schema: "fleet",
                table: "vehicles",
                column: "CaptainId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_CategoryId",
                schema: "fleet",
                table: "vehicles",
                column: "CategoryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "captain_duty",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "vehicles",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "vehicle_categories",
                schema: "fleet");
        }
    }
}
