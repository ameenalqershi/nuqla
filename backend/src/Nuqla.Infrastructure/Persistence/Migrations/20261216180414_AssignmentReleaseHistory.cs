using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssignmentReleaseHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_assignment_presentation",
                schema: "trips",
                table: "assignment_presentation");

            migrationBuilder.DropIndex(
                name: "IX_assignment_presentation_OfferId",
                schema: "trips",
                table: "assignment_presentation");

            migrationBuilder.AddPrimaryKey(
                name: "PK_assignment_presentation",
                schema: "trips",
                table: "assignment_presentation",
                column: "OfferId");

            migrationBuilder.CreateTable(
                name: "assignment_releases",
                schema: "trips",
                columns: table => new
                {
                    PreviousOfferId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousCaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetCaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetOfferId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyVersion = table.Column<long>(type: "bigint", nullable: false),
                    ReleasedVersion = table.Column<long>(type: "bigint", nullable: false),
                    AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReleasedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TargetExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assignment_releases", x => x.PreviousOfferId);
                    table.CheckConstraint("ck_assignment_release_shape", "\"ReleasedVersion\" > 1 AND \"PreviousCaptainId\" <> \"TargetCaptainId\"\nAND \"PreviousOfferId\" <> \"TargetOfferId\" AND \"AssignedAt\" <= \"ReleasedAt\"\nAND \"TargetExpiresAt\" > \"ReleasedAt\" AND \"PolicyVersion\" > 0\nAND length(btrim(\"ReasonCode\")) > 0");
                    table.ForeignKey(
                        name: "FK_assignment_releases_accounts_OperatorId",
                        column: x => x.OperatorId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_assignment_releases_assignment_presentation_PreviousOfferId",
                        column: x => x.PreviousOfferId,
                        principalSchema: "trips",
                        principalTable: "assignment_presentation",
                        principalColumn: "OfferId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_assignment_releases_offers_TargetOfferId",
                        column: x => x.TargetOfferId,
                        principalSchema: "dispatch",
                        principalTable: "offers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_assignment_releases_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assignment_presentation_TripId",
                schema: "trips",
                table: "assignment_presentation",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_assignment_releases_OperatorId",
                schema: "trips",
                table: "assignment_releases",
                column: "OperatorId");

            migrationBuilder.CreateIndex(
                name: "IX_assignment_releases_TargetOfferId",
                schema: "trips",
                table: "assignment_releases",
                column: "TargetOfferId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assignment_releases_TripId_ReleasedVersion",
                schema: "trips",
                table: "assignment_releases",
                columns: new[] { "TripId", "ReleasedVersion" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION trips.verify_assignment_release() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF NOT EXISTS(
                        SELECT 1 FROM trips.trips t
                        JOIN trips.assignment_presentation p ON p."OfferId"=NEW."PreviousOfferId"
                        JOIN dispatch.offers prior_offer ON prior_offer."Id"=p."OfferId"
                        JOIN dispatch.offers target ON target."Id"=NEW."TargetOfferId"
                        JOIN identity.accounts op ON op."Id"=NEW."OperatorId"
                        WHERE t."Id"=NEW."TripId" AND t."Status"='Searching'
                        AND t."Version"=NEW."ReleasedVersion" AND t."UpdatedAt"=NEW."ReleasedAt"
                        AND p."TripId"=t."Id" AND p."CaptainId"=NEW."PreviousCaptainId"
                        AND p."AssignedAt"=NEW."AssignedAt"
                        AND prior_offer."TripId"=t."Id" AND prior_offer."CaptainId"=p."CaptainId" AND prior_offer."State"='Accepted'
                        AND prior_offer."AssignedTripVersion"<NEW."ReleasedVersion"
                        AND target."TripId"=t."Id" AND target."TripVersion"=t."Version"
                        AND target."State"='Pending' AND target."CaptainId"=NEW."TargetCaptainId"
                        AND target."RiderId"=t."RiderId" AND target."CategoryId"=t."CategoryId"
                        AND target."CategoryVersion"=t."CategoryVersion" AND target."Passengers"=t."Passengers"
                        AND target."PickupLatitude"=t."PickupLatitude" AND target."PickupLongitude"=t."PickupLongitude"
                        AND target."IssuedAt"=NEW."ReleasedAt" AND target."ExpiresAt"=NEW."TargetExpiresAt"
                        AND target."PickupCalculatedAt" IS NOT NULL AND op."Role"='control'
                        AND NEW."PolicyId"<>'00000000-0000-0000-0000-000000000000'::uuid
                        AND NOT EXISTS(SELECT 1 FROM fleet.captain_duty d WHERE d."AssignedTrip"=t."Id"))
                    THEN RAISE EXCEPTION 'Assignment release must match original evidence and replacement offer' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END;
                $fn$;
                CREATE CONSTRAINT TRIGGER verify_assignment_release AFTER INSERT ON trips.assignment_releases
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trips.verify_assignment_release();
                CREATE FUNCTION trips.protect_assignment_release() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN RAISE EXCEPTION 'Assignment release is immutable' USING ERRCODE='23514'; END;
                $fn$;
                CREATE TRIGGER protect_assignment_release BEFORE UPDATE OR DELETE OR TRUNCATE ON trips.assignment_releases
                    FOR EACH STATEMENT EXECUTE FUNCTION trips.protect_assignment_release();
                CREATE FUNCTION trips.require_assignment_release() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF OLD."OfferId" IS NOT NULL AND NEW."OfferId" IS DISTINCT FROM OLD."OfferId" THEN
                        IF OLD."Status" NOT IN ('Assigned','Arriving') OR NEW."Status"<>'Searching'
                            OR NEW."OfferId" IS NOT NULL OR NEW."Version"<>OLD."Version"+1
                            OR NOT EXISTS(SELECT 1 FROM trips.assignment_releases r
                                WHERE r."PreviousOfferId"=OLD."OfferId" AND r."TripId"=OLD."Id"
                                AND r."PreviousCaptainId"=OLD."CaptainId" AND r."ReleasedVersion"=NEW."Version")
                        THEN RAISE EXCEPTION 'Assignment cannot change without immutable release' USING ERRCODE='23514';
                        END IF;
                    END IF;
                    IF OLD."OfferId" IS NOT NULL AND NEW."OfferId"=OLD."OfferId"
                        AND (NEW."CaptainId" IS DISTINCT FROM OLD."CaptainId" OR NEW."AssignedAt" IS DISTINCT FROM OLD."AssignedAt")
                    THEN RAISE EXCEPTION 'Accepted assignment identity cannot be rewritten' USING ERRCODE='23514'; END IF;
                    IF OLD."OfferId" IS NULL AND NEW."OfferId" IS NOT NULL
                        AND EXISTS(SELECT 1 FROM trips.assignment_releases r WHERE r."TripId"=NEW."Id")
                    THEN
                        IF OLD."Status"<>'Searching' OR NEW."Status"<>'Assigned' OR NEW."Version"<>OLD."Version"+1
                            OR EXISTS(SELECT 1 FROM trips.assignment_releases r WHERE r."TripId"=NEW."Id"
                                AND r."PreviousCaptainId"=NEW."CaptainId")
                            OR EXISTS(SELECT 1 FROM trips.assignment_releases r WHERE r."TripId"=NEW."Id"
                                AND r."ReleasedVersion"=OLD."Version" AND NEW."AssignedAt"<r."TargetExpiresAt"
                                AND r."TargetCaptainId"<>NEW."CaptainId")
                            OR NOT EXISTS(SELECT 1 FROM trips.assignment_presentation p
                                JOIN dispatch.offers o ON o."Id"=p."OfferId"
                                JOIN fleet.captain_duty d ON d."CaptainId"=p."CaptainId"
                                WHERE p."TripId"=NEW."Id" AND p."OfferId"=NEW."OfferId" AND p."CaptainId"=NEW."CaptainId"
                                AND o."State"='Accepted' AND o."TripVersion"=OLD."Version" AND o."AssignedTripVersion"=NEW."Version"
                                AND d."AssignedTrip"=NEW."Id" AND d."State"='Busy' AND d."VehicleId"=p."VehicleId")
                        THEN RAISE EXCEPTION 'Replacement assignment requires independent accepted evidence' USING ERRCODE='23514'; END IF;
                    END IF;
                    RETURN NULL;
                END;
                $fn$;
                CREATE CONSTRAINT TRIGGER require_assignment_release AFTER UPDATE ON trips.trips
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trips.require_assignment_release();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM trips.assignment_releases) OR
                        EXISTS(SELECT 1 FROM trips.assignment_presentation GROUP BY "TripId" HAVING count(*)>1)
                    THEN RAISE EXCEPTION 'Cannot discard assignment history' USING ERRCODE='23514'; END IF;
                END $fn$;
                DROP TRIGGER require_assignment_release ON trips.trips;
                DROP FUNCTION trips.require_assignment_release();
                DROP TRIGGER verify_assignment_release ON trips.assignment_releases;
                DROP FUNCTION trips.verify_assignment_release();
                DROP TRIGGER protect_assignment_release ON trips.assignment_releases;
                DROP FUNCTION trips.protect_assignment_release();
                """);
            migrationBuilder.DropTable(
                name: "assignment_releases",
                schema: "trips");

            migrationBuilder.DropPrimaryKey(
                name: "PK_assignment_presentation",
                schema: "trips",
                table: "assignment_presentation");

            migrationBuilder.DropIndex(
                name: "IX_assignment_presentation_TripId",
                schema: "trips",
                table: "assignment_presentation");

            migrationBuilder.AddPrimaryKey(
                name: "PK_assignment_presentation",
                schema: "trips",
                table: "assignment_presentation",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_assignment_presentation_OfferId",
                schema: "trips",
                table: "assignment_presentation",
                column: "OfferId",
                unique: true);
        }
    }
}
