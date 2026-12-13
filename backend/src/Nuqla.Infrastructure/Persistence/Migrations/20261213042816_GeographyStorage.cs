using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GeographyStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "geography");

            migrationBuilder.CreateTable(
                name: "captain_locations",
                schema: "geography",
                columns: table => new
                {
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AccuracyMeters = table.Column<double>(type: "double precision", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    HeadingDegrees = table.Column<double>(type: "double precision", nullable: true),
                    SpeedMetersPerSecond = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_captain_locations", x => x.CaptainId);
                    table.CheckConstraint("ck_captain_location_accuracy", "\"AccuracyMeters\" >= 0 AND \"AccuracyMeters\" < 'Infinity'::float8");
                    table.CheckConstraint("ck_captain_location_heading", "\"HeadingDegrees\" IS NULL OR (\"HeadingDegrees\" >= 0 AND \"HeadingDegrees\" < 360)");
                    table.CheckConstraint("ck_captain_location_lat", "\"Latitude\" BETWEEN -90 AND 90");
                    table.CheckConstraint("ck_captain_location_lon", "\"Longitude\" BETWEEN -180 AND 180");
                    table.CheckConstraint("ck_captain_location_sequence", "\"Sequence\" >= 0");
                    table.CheckConstraint("ck_captain_location_speed", "\"SpeedMetersPerSecond\" IS NULL OR (\"SpeedMetersPerSecond\" >= 0 AND \"SpeedMetersPerSecond\" < 'Infinity'::float8)");
                    table.ForeignKey(
                        name: "FK_captain_locations_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_zones",
                schema: "geography",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PolygonJson = table.Column<string>(type: "jsonb", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    PriceMultiplierBasisPoints = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_zones", x => x.Id);
                    table.CheckConstraint("ck_service_zone_city", "\"CityId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_service_zone_multiplier", "\"PriceMultiplierBasisPoints\" BETWEEN 1 AND 100000");
                    table.CheckConstraint("ck_service_zone_name", "length(btrim(\"Name\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("ck_service_zone_polygon", "CASE WHEN jsonb_typeof(\"PolygonJson\") = 'array' THEN jsonb_array_length(\"PolygonJson\") BETWEEN 3 AND 512 ELSE FALSE END");
                    table.CheckConstraint("ck_service_zone_version", "\"Version\" >= 1");
                });

            migrationBuilder.CreateIndex(
                name: "IX_captain_locations_RecordedAt",
                schema: "geography",
                table: "captain_locations",
                column: "RecordedAt");

            migrationBuilder.CreateIndex(
                name: "IX_service_zones_CityId_Id",
                schema: "geography",
                table: "service_zones",
                columns: new[] { "CityId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "captain_locations",
                schema: "geography");

            migrationBuilder.DropTable(
                name: "service_zones",
                schema: "geography");
        }
    }
}
