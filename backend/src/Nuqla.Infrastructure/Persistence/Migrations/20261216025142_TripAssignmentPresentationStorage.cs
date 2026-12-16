using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripAssignmentPresentationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "assignment_presentation",
                schema: "trips",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    OfferId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleVersion = table.Column<long>(type: "bigint", nullable: false),
                    VehicleDetailsVersion = table.Column<long>(type: "bigint", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Make = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Color = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Plate = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CategoryName = table.Column<string>(type: "text", nullable: false),
                    Seats = table.Column<int>(type: "integer", nullable: false),
                    AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assignment_presentation", x => x.TripId);
                    table.CheckConstraint("ck_trip_assignment_presentation", "\"VehicleVersion\">0 AND \"VehicleDetailsVersion\">0 AND \"VehicleDetailsVersion\"<=\"VehicleVersion\"\nAND \"Seats\">0 AND length(btrim(\"Make\"))>0 AND length(btrim(\"Model\"))>0\nAND length(btrim(\"Color\"))>0 AND length(btrim(\"Plate\"))>0 AND length(btrim(\"CategoryName\"))>0");
                    table.ForeignKey(
                        name: "FK_assignment_presentation_offers_OfferId",
                        column: x => x.OfferId,
                        principalSchema: "dispatch",
                        principalTable: "offers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_assignment_presentation_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_assignment_presentation_vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalSchema: "fleet",
                        principalTable: "vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assignment_presentation_OfferId",
                schema: "trips",
                table: "assignment_presentation",
                column: "OfferId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assignment_presentation_VehicleId",
                schema: "trips",
                table: "assignment_presentation",
                column: "VehicleId");
            migrationBuilder.Sql("""
                CREATE FUNCTION trips.verify_assignment_presentation() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF NOT EXISTS(SELECT 1 FROM trips.trips t
                        JOIN dispatch.offers o ON o."Id"=t."OfferId"
                        JOIN fleet.vehicles v ON v."Id"=o."VehicleId"
                        JOIN pricing.fare_quote_presentation p ON p."QuoteId"=t."QuoteId"
                        WHERE t."Id"=NEW."TripId" AND t."Status"='Assigned'
                        AND t."OfferId"=NEW."OfferId" AND t."CaptainId"=NEW."CaptainId"
                        AND t."AssignedAt"=NEW."AssignedAt" AND t."CategoryId"=NEW."CategoryId"
                        AND o."TripId"=t."Id" AND o."CaptainId"=NEW."CaptainId"
                        AND o."State"='Accepted' AND o."AssignedTripVersion"=t."Version"
                        AND v."Id"=NEW."VehicleId" AND v."CaptainId"=NEW."CaptainId"
                        AND v."CategoryId"=NEW."CategoryId" AND v."Approval"='Approved'
                        AND v."ApprovedCategoryVersion"=t."CategoryVersion"
                        AND v."Version"=NEW."VehicleVersion" AND v."DetailsVersion"=NEW."VehicleDetailsVersion"
                        AND v."Make"=NEW."Make" AND v."Model"=NEW."Model" AND v."Color"=NEW."Color"
                        AND v."Plate"=NEW."Plate" AND v."Seats"=NEW."Seats" AND v."Seats">=t."Passengers"
                        AND p."CategoryName"=NEW."CategoryName")
                    THEN RAISE EXCEPTION 'Assignment presentation must match accepted vehicle evidence' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END;
                $fn$;
                CREATE CONSTRAINT TRIGGER verify_assignment_presentation AFTER INSERT ON trips.assignment_presentation
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trips.verify_assignment_presentation();
                CREATE FUNCTION trips.protect_assignment_presentation() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN RAISE EXCEPTION 'Assignment presentation is immutable' USING ERRCODE='23514'; END;
                $fn$;
                CREATE TRIGGER protect_assignment_presentation BEFORE UPDATE OR DELETE OR TRUNCATE ON trips.assignment_presentation
                    FOR EACH STATEMENT EXECUTE FUNCTION trips.protect_assignment_presentation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM trips.assignment_presentation) THEN
                        RAISE EXCEPTION 'Cannot discard recorded assignment presentation' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "assignment_presentation",
                schema: "trips");
            migrationBuilder.Sql("""
                DROP FUNCTION trips.verify_assignment_presentation();
                DROP FUNCTION trips.protect_assignment_presentation();
                """);
        }
    }
}
