using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportedNoShowStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips");

            migrationBuilder.AddColumn<double>(
                name: "NoShowAccuracyMeters",
                schema: "trips",
                table: "trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "NoShowLatitude",
                schema: "trips",
                table: "trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "NoShowLongitude",
                schema: "trips",
                table: "trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NoShowObservedAt",
                schema: "trips",
                table: "trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "NoShowPolicyId",
                schema: "trips",
                table: "trips",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "NoShowPolicyVersion",
                schema: "trips",
                table: "trips",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "NoShowRadiusMeters",
                schema: "trips",
                table: "trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "NoShowSequence",
                schema: "trips",
                table: "trips",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NoShowWaitSeconds",
                schema: "trips",
                table: "trips",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL AND \"StartedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived','InProgress','Completed','NoShow') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" IN ('Arrived','InProgress','Completed','NoShow') AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" IN ('Assigned','Arriving') AND \"ArrivedAt\" IS NULL))\n AND ((\"Status\" IN ('InProgress','Completed') AND \"StartedAt\" IS NOT NULL)\n   OR (\"Status\" NOT IN ('InProgress','Completed') AND \"StartedAt\" IS NULL)))\nOR (\"Status\" = 'Cancelled' AND \"StartedAt\" IS NULL AND\n    ((\"CaptainId\" IS NULL AND \"OfferId\" IS NULL AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL)\n    OR (\"CaptainId\" IS NOT NULL AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_reported_no_show",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" <> 'NoShow' AND \"NoShowPolicyId\" IS NULL AND \"NoShowPolicyVersion\" IS NULL\n    AND \"NoShowWaitSeconds\" IS NULL AND \"NoShowRadiusMeters\" IS NULL AND \"NoShowObservedAt\" IS NULL\n    AND \"NoShowSequence\" IS NULL AND \"NoShowLatitude\" IS NULL AND \"NoShowLongitude\" IS NULL AND \"NoShowAccuracyMeters\" IS NULL)\nOR (\"Status\" = 'NoShow' AND \"NoShowPolicyId\" IS NOT NULL AND \"NoShowPolicyId\" <> '00000000-0000-0000-0000-000000000000'::uuid\n    AND \"NoShowPolicyVersion\" IS NOT NULL AND \"NoShowPolicyVersion\" > 0\n    AND \"NoShowWaitSeconds\" IS NOT NULL AND \"NoShowWaitSeconds\" BETWEEN 120 AND 1800\n    AND \"NoShowRadiusMeters\" IS NOT NULL AND \"NoShowRadiusMeters\" > 0 AND \"NoShowRadiusMeters\" <= 1000\n    AND \"NoShowObservedAt\" IS NOT NULL AND \"NoShowObservedAt\" BETWEEN \"ArrivedAt\" + (\"NoShowWaitSeconds\" * interval '1 second') AND \"UpdatedAt\"\n    AND \"NoShowSequence\" IS NOT NULL AND \"NoShowSequence\" >= 0\n    AND \"NoShowLatitude\" IS NOT NULL AND \"NoShowLatitude\" BETWEEN -90 AND 90\n    AND \"NoShowLongitude\" IS NOT NULL AND \"NoShowLongitude\" BETWEEN -180 AND 180\n    AND \"NoShowAccuracyMeters\" IS NOT NULL AND \"NoShowAccuracyMeters\" BETWEEN 0 AND \"NoShowRadiusMeters\"\n    AND \"PaymentMethodId\" = '8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid)");
            migrationBuilder.Sql("""
                CREATE FUNCTION trips.protect_reported_no_show() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF OLD."Status"='NoShow' THEN
                        RAISE EXCEPTION 'Reported no-show evidence is immutable' USING ERRCODE='23514';
                    END IF;
                    IF TG_OP='DELETE' THEN RETURN OLD; END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER protect_reported_no_show BEFORE UPDATE OR DELETE ON trips.trips
                    FOR EACH ROW EXECUTE FUNCTION trips.protect_reported_no_show();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM trips.trips WHERE "Status"='NoShow') THEN
                        RAISE EXCEPTION 'Cannot discard recorded no-show evidence' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                DROP TRIGGER protect_reported_no_show ON trips.trips;
                DROP FUNCTION trips.protect_reported_no_show();
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_reported_no_show",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowAccuracyMeters",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowLatitude",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowLongitude",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowObservedAt",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowPolicyId",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowPolicyVersion",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowRadiusMeters",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowSequence",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "NoShowWaitSeconds",
                schema: "trips",
                table: "trips");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL AND \"StartedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived','InProgress','Completed') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" IN ('Arrived','InProgress','Completed') AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" IN ('Assigned','Arriving') AND \"ArrivedAt\" IS NULL))\n AND ((\"Status\" IN ('InProgress','Completed') AND \"StartedAt\" IS NOT NULL)\n   OR (\"Status\" NOT IN ('InProgress','Completed') AND \"StartedAt\" IS NULL)))\nOR (\"Status\" = 'Cancelled' AND \"StartedAt\" IS NULL AND\n    ((\"CaptainId\" IS NULL AND \"OfferId\" IS NULL AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL)\n    OR (\"CaptainId\" IS NOT NULL AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL)))");
        }
    }
}
