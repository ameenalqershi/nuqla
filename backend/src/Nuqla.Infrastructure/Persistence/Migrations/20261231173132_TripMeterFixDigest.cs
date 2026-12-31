using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripMeterFixDigest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_meter_shape",
                schema: "trips",
                table: "trip_meters");

            migrationBuilder.AddColumn<string>(
                name: "LastFixDigest",
                schema: "trips",
                table: "trip_meters",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_meter_shape",
                schema: "trips",
                table: "trip_meters",
                sql: "\"TripVersion\" > 0 AND \"PolicyVersion\" > 0 AND \"LastSequence\" >= 0\nAND \"DistanceMillimeters\" >= 0 AND \"Samples\" BETWEEN 1 AND 20000\nAND \"PolicyHash\" ~ '^[0-9a-f]{64}$'\nAND (\"SealedAt\" IS NULL OR (NOT \"Invalidated\" AND \"Samples\" >= 2 AND \"DistanceMillimeters\" >= 1000\n    AND \"LastRecordedAt\" > \"StartedAt\" AND \"SealedAt\" >= \"LastRecordedAt\"))\nAND (\"LastFixDigest\" IS NULL OR \"LastFixDigest\" ~ '^[0-9a-f]{64}$' AND \"SealedAt\" IS NULL AND NOT \"Invalidated\")");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_meter_shape",
                schema: "trips",
                table: "trip_meters");

            migrationBuilder.DropColumn(
                name: "LastFixDigest",
                schema: "trips",
                table: "trip_meters");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_meter_shape",
                schema: "trips",
                table: "trip_meters",
                sql: "\"TripVersion\" > 0 AND \"PolicyVersion\" > 0 AND \"LastSequence\" >= 0\nAND \"DistanceMillimeters\" >= 0 AND \"Samples\" BETWEEN 1 AND 20000\nAND \"PolicyHash\" ~ '^[0-9a-f]{64}$'\nAND (\"SealedAt\" IS NULL OR (NOT \"Invalidated\" AND \"Samples\" >= 2 AND \"DistanceMillimeters\" >= 1000\n    AND \"LastRecordedAt\" > \"StartedAt\" AND \"SealedAt\" >= \"LastRecordedAt\"))");
        }
    }
}
