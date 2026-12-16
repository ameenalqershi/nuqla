using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DispatchPickupMetricsStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PickupCalculatedAt",
                schema: "dispatch",
                table: "offers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PickupDistanceMeters",
                schema: "dispatch",
                table: "offers",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PickupEtaSeconds",
                schema: "dispatch",
                table: "offers",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_offer_pickup_metrics",
                schema: "dispatch",
                table: "offers",
                sql: "(\"PickupDistanceMeters\" IS NULL AND \"PickupEtaSeconds\" IS NULL AND \"PickupCalculatedAt\" IS NULL)\nOR (\"PickupDistanceMeters\" IS NOT NULL AND \"PickupDistanceMeters\" > 0\n    AND \"PickupEtaSeconds\" IS NOT NULL AND \"PickupEtaSeconds\" > 0\n    AND \"PickupCalculatedAt\" IS NOT NULL AND \"PickupCalculatedAt\" <= \"IssuedAt\")");
            migrationBuilder.Sql("""
                CREATE FUNCTION dispatch.protect_pickup_metrics() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF NEW."PickupDistanceMeters" IS DISTINCT FROM OLD."PickupDistanceMeters" OR
                        NEW."PickupEtaSeconds" IS DISTINCT FROM OLD."PickupEtaSeconds" OR
                        NEW."PickupCalculatedAt" IS DISTINCT FROM OLD."PickupCalculatedAt" THEN
                        RAISE EXCEPTION 'Issued pickup metrics are immutable' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER protect_pickup_metrics BEFORE UPDATE ON dispatch.offers
                    FOR EACH ROW EXECUTE FUNCTION dispatch.protect_pickup_metrics();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM dispatch.offers WHERE "PickupCalculatedAt" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade issued pickup metrics' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.Sql("DROP TRIGGER protect_pickup_metrics ON dispatch.offers; DROP FUNCTION dispatch.protect_pickup_metrics();");
            migrationBuilder.DropCheckConstraint(
                name: "ck_offer_pickup_metrics",
                schema: "dispatch",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "PickupCalculatedAt",
                schema: "dispatch",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "PickupDistanceMeters",
                schema: "dispatch",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "PickupEtaSeconds",
                schema: "dispatch",
                table: "offers");
        }
    }
}
