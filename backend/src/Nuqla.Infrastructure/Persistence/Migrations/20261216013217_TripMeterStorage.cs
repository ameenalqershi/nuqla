using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripMeterStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trip_meters",
                schema: "trips",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripVersion = table.Column<long>(type: "bigint", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyVersion = table.Column<long>(type: "bigint", nullable: false),
                    PolicyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastRecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSequence = table.Column<long>(type: "bigint", nullable: false),
                    DistanceMillimeters = table.Column<long>(type: "bigint", nullable: false),
                    Samples = table.Column<int>(type: "integer", nullable: false),
                    Invalidated = table.Column<bool>(type: "boolean", nullable: false),
                    SealedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trip_meters", x => x.TripId);
                    table.CheckConstraint("ck_trip_meter_shape", "\"TripVersion\" > 0 AND \"PolicyVersion\" > 0 AND \"LastSequence\" >= 0\nAND \"DistanceMillimeters\" >= 0 AND \"Samples\" BETWEEN 1 AND 20000\nAND \"PolicyHash\" ~ '^[0-9a-f]{64}$'\nAND (\"SealedAt\" IS NULL OR (NOT \"Invalidated\" AND \"Samples\" >= 2 AND \"DistanceMillimeters\" >= 1000\n    AND \"LastRecordedAt\" > \"StartedAt\" AND \"SealedAt\" >= \"LastRecordedAt\"))");
                    table.ForeignKey(
                        name: "FK_trip_meters_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trip_meters_EvidenceId",
                schema: "trips",
                table: "trip_meters",
                column: "EvidenceId",
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION trips.guard_trip_meter() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF OLD."SealedAt" IS NOT NULL OR
                        NEW."TripId" IS DISTINCT FROM OLD."TripId" OR
                        NEW."EvidenceId" IS DISTINCT FROM OLD."EvidenceId" OR
                        NEW."CaptainId" IS DISTINCT FROM OLD."CaptainId" OR
                        NEW."VehicleId" IS DISTINCT FROM OLD."VehicleId" OR
                        NEW."TripVersion" IS DISTINCT FROM OLD."TripVersion" OR
                        NEW."PolicyId" IS DISTINCT FROM OLD."PolicyId" OR
                        NEW."PolicyVersion" IS DISTINCT FROM OLD."PolicyVersion" OR
                        NEW."PolicyHash" IS DISTINCT FROM OLD."PolicyHash" OR
                        NEW."StartedAt" IS DISTINCT FROM OLD."StartedAt" OR
                        NEW."DistanceMillimeters" < OLD."DistanceMillimeters" OR
                        NEW."Samples" < OLD."Samples" OR NEW."Samples" > OLD."Samples"+1 OR
                        NEW."LastSequence" < OLD."LastSequence" OR
                        NEW."LastRecordedAt" < OLD."LastRecordedAt" OR
                        (OLD."Invalidated" AND NOT NEW."Invalidated") OR
                        (NEW."Samples" = OLD."Samples" AND
                            (NEW."DistanceMillimeters" <> OLD."DistanceMillimeters" OR
                             NEW."LastSequence" <> OLD."LastSequence" OR
                             NEW."LastRecordedAt" <> OLD."LastRecordedAt")) OR
                        (NEW."Samples" > OLD."Samples" AND
                            (OLD."Invalidated" OR NEW."Invalidated" OR NEW."LastSequence" <= OLD."LastSequence" OR
                             NEW."LastRecordedAt" <= OLD."LastRecordedAt")) THEN
                        RAISE EXCEPTION 'Meter identity, evidence or sequence cannot be rewritten' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER guard_trip_meter BEFORE UPDATE ON trips.trip_meters
                    FOR EACH ROW EXECUTE FUNCTION trips.guard_trip_meter();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM trips.trip_meters) THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded trip meters' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.Sql("DROP TRIGGER guard_trip_meter ON trips.trip_meters; DROP FUNCTION trips.guard_trip_meter();");
            migrationBuilder.DropTable(
                name: "trip_meters",
                schema: "trips");
        }
    }
}
