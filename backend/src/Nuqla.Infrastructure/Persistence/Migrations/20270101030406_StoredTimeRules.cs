using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <summary>Times the database holds to: a ready report has a ready time before its expiry, a ticket
    /// keeps when it last changed, and a trip meter may take a second fix of the same instant that adds nothing.</summary>
    public partial class StoredTimeRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_report_export_ready",
                schema: "reporting",
                table: "exports");

            // A file is kept for an hour after it is ready; a row whose times contradict each other goes by its expiry.
            migrationBuilder.Sql("""
                UPDATE reporting.exports SET ready_at = expires_at - interval '1 hour'
                    WHERE status = 'Ready' AND (ready_at IS NULL OR ready_at >= expires_at);
                UPDATE reporting.exports SET ready_at = NULL WHERE status <> 'Ready' AND ready_at IS NOT NULL;
                """);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChangedAt",
                schema: "support",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            // When an older ticket was assigned was never kept; its latest message or its closing is the last change known.
            migrationBuilder.Sql("""
                UPDATE support.tickets t SET "ChangedAt" = GREATEST(t."CreatedAt", t."ClosedAt",
                    (SELECT max((m ->> 'CreatedAt')::timestamptz) FROM jsonb_array_elements(t.messages) m));
                """);

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ChangedAt",
                schema: "support",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_ticket_changed",
                schema: "support",
                table: "tickets",
                sql: "\"ChangedAt\" >= \"CreatedAt\" AND (\"ClosedAt\" IS NULL OR \"ClosedAt\" <= \"ChangedAt\")");

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_export_ready",
                schema: "reporting",
                table: "exports",
                sql: "(status = 'Ready' AND expires_at IS NOT NULL AND artifact_key IS NOT NULL AND ready_at IS NOT NULL AND ready_at < expires_at) OR (status <> 'Ready' AND expires_at IS NULL AND artifact_key IS NULL AND ready_at IS NULL)");

            migrationBuilder.Sql(""""
                CREATE OR REPLACE FUNCTION trips.guard_trip_meter() RETURNS trigger LANGUAGE plpgsql AS $fn$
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
                        NEW."BridgedGaps" < OLD."BridgedGaps" OR
                        NEW."BridgedGaps" > OLD."BridgedGaps" + (NEW."Samples" - OLD."Samples") OR
                        (NEW."BridgedGaps" > OLD."BridgedGaps" AND NEW."LastGapBridgedAt" IS DISTINCT FROM NEW."LastRecordedAt") OR
                        (NEW."BridgedGaps" = OLD."BridgedGaps" AND NEW."LastGapBridgedAt" IS DISTINCT FROM OLD."LastGapBridgedAt") OR
                        (NEW."Samples" = OLD."Samples" AND
                            (NEW."DistanceMillimeters" <> OLD."DistanceMillimeters" OR
                             NEW."LastSequence" <> OLD."LastSequence" OR
                             NEW."LastRecordedAt" <> OLD."LastRecordedAt")) OR
                        (NEW."Samples" > OLD."Samples" AND
                            (OLD."Invalidated" OR NEW."Invalidated" OR NEW."LastSequence" <= OLD."LastSequence" OR
                             (NEW."LastRecordedAt" = OLD."LastRecordedAt" AND
                                 (NEW."DistanceMillimeters" <> OLD."DistanceMillimeters" OR NEW."BridgedGaps" <> OLD."BridgedGaps")))) THEN
                        RAISE EXCEPTION 'Meter identity, evidence or sequence cannot be rewritten' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                """");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_ticket_changed",
                schema: "support",
                table: "tickets");

            migrationBuilder.DropCheckConstraint(
                name: "ck_report_export_ready",
                schema: "reporting",
                table: "exports");

            migrationBuilder.DropColumn(
                name: "ChangedAt",
                schema: "support",
                table: "tickets");

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_export_ready",
                schema: "reporting",
                table: "exports",
                sql: "(status = 'Ready' AND expires_at IS NOT NULL AND artifact_key IS NOT NULL) OR (status <> 'Ready' AND expires_at IS NULL AND artifact_key IS NULL)");

            migrationBuilder.Sql(""""
                CREATE OR REPLACE FUNCTION trips.guard_trip_meter() RETURNS trigger LANGUAGE plpgsql AS $fn$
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
                        NEW."BridgedGaps" < OLD."BridgedGaps" OR
                        NEW."BridgedGaps" > OLD."BridgedGaps" + (NEW."Samples" - OLD."Samples") OR
                        (NEW."BridgedGaps" > OLD."BridgedGaps" AND NEW."LastGapBridgedAt" IS DISTINCT FROM NEW."LastRecordedAt") OR
                        (NEW."BridgedGaps" = OLD."BridgedGaps" AND NEW."LastGapBridgedAt" IS DISTINCT FROM OLD."LastGapBridgedAt") OR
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
                """");
        }
    }
}
