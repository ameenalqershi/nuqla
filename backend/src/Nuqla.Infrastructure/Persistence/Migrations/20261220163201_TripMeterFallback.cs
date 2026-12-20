using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripMeterFallback : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_completion",
                schema: "trips",
                table: "trips");

            migrationBuilder.AddColumn<string>(
                name: "FareBasis",
                schema: "trips",
                table: "trips",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BridgedGaps",
                schema: "trips",
                table: "trip_meters",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastGapBridgedAt",
                schema: "trips",
                table: "trip_meters",
                type: "timestamp with time zone",
                nullable: true);

            // Every trip completed before this release was priced by the sealed meter.
            migrationBuilder.Sql("""UPDATE trips.trips SET "FareBasis" = 'Metered' WHERE "Status" = 'Completed';""");
            // A bridged gap is counted only with the sample that closes it, never rewritten.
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

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_completion",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Completed' AND \"CompletedAt\" IS NOT NULL AND \"FareBasis\" = 'Metered'\n AND \"CompletionEvidenceId\" IS NOT NULL AND \"CompletionPolicyId\" IS NOT NULL\n AND \"ActualDistanceMeters\" IS NOT NULL AND \"ActualDistanceMeters\" > 0\n AND \"ActualDurationSeconds\" IS NOT NULL AND \"ActualDurationSeconds\" > 0\n AND \"ActualDurationSeconds\" <= EXTRACT(EPOCH FROM (\"CompletedAt\" - \"StartedAt\"))\n AND \"FinalPeakApplies\" IS NOT NULL\n AND \"FinalFareMinor\" IS NOT NULL AND \"FinalFareMinor\" >= 0\n AND \"FinalCommissionMinor\" IS NOT NULL\n AND \"FinalCommissionMinor\" BETWEEN 0 AND \"FinalFareMinor\")\nOR (\"Status\" = 'Completed' AND \"CompletedAt\" IS NOT NULL AND \"FareBasis\" = 'Estimated'\n AND \"CompletionEvidenceId\" IS NULL\n AND \"ActualDistanceMeters\" IS NOT NULL AND \"ActualDistanceMeters\" >= 0\n AND \"ActualDurationSeconds\" IS NOT NULL AND \"ActualDurationSeconds\" >= 0\n AND \"ActualDurationSeconds\" <= EXTRACT(EPOCH FROM (\"CompletedAt\" - \"StartedAt\"))\n AND \"FinalPeakApplies\" IS NULL\n AND \"FinalFareMinor\" IS NOT NULL AND \"FinalFareMinor\" = \"QuotedFareMinor\"\n AND \"FinalCommissionMinor\" IS NOT NULL AND \"FinalCommissionMinor\" = \"QuotedCommissionMinor\")\nOR (\"Status\" <> 'Completed' AND \"CompletedAt\" IS NULL AND \"FareBasis\" IS NULL\n AND \"CompletionEvidenceId\" IS NULL AND \"CompletionPolicyId\" IS NULL\n AND \"ActualDistanceMeters\" IS NULL AND \"ActualDurationSeconds\" IS NULL\n AND \"FinalPeakApplies\" IS NULL AND \"FinalFareMinor\" IS NULL AND \"FinalCommissionMinor\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM trips.trips WHERE "FareBasis" = 'Estimated') OR
                        EXISTS (SELECT 1 FROM trips.trip_meters WHERE "BridgedGaps" > 0) THEN
                        RAISE EXCEPTION 'Cannot downgrade trips completed at the estimate or meters with bridged gaps' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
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

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_completion",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "FareBasis",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "BridgedGaps",
                schema: "trips",
                table: "trip_meters");

            migrationBuilder.DropColumn(
                name: "LastGapBridgedAt",
                schema: "trips",
                table: "trip_meters");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_completion",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Completed' AND \"CompletedAt\" IS NOT NULL\n AND \"CompletionEvidenceId\" IS NOT NULL AND \"CompletionPolicyId\" IS NOT NULL\n AND \"ActualDistanceMeters\" IS NOT NULL AND \"ActualDistanceMeters\" > 0\n AND \"ActualDurationSeconds\" IS NOT NULL AND \"ActualDurationSeconds\" > 0\n AND \"ActualDurationSeconds\" <= EXTRACT(EPOCH FROM (\"CompletedAt\" - \"StartedAt\"))\n AND \"FinalPeakApplies\" IS NOT NULL\n AND \"FinalFareMinor\" IS NOT NULL AND \"FinalFareMinor\" >= 0\n AND \"FinalCommissionMinor\" IS NOT NULL\n AND \"FinalCommissionMinor\" BETWEEN 0 AND \"FinalFareMinor\")\nOR (\"Status\" <> 'Completed' AND \"CompletedAt\" IS NULL\n AND \"CompletionEvidenceId\" IS NULL AND \"CompletionPolicyId\" IS NULL\n AND \"ActualDistanceMeters\" IS NULL AND \"ActualDurationSeconds\" IS NULL\n AND \"FinalPeakApplies\" IS NULL AND \"FinalFareMinor\" IS NULL AND \"FinalCommissionMinor\" IS NULL)");
        }
    }
}
