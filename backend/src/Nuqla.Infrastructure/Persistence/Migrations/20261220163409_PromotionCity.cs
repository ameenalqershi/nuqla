using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <summary>Every promotion belongs to exactly one city. Before this, an offer applied in every city,
    /// so each existing row is narrowed to one city, never widened:
    /// 1. A personal offer (an invitation reward, whose id is the invited rider) takes the city of the
    ///    service zone where that rider finished the first trip, and keeps its state.
    /// 2. If the service zones name exactly one city, every other offer takes it and keeps its state:
    ///    it applies exactly where it applied before.
    /// 3. With several cities nobody chose one, so the remaining offers take the first city that has an
    ///    enabled zone (by id; any zone's city if none is enabled) and are disabled, with a new version,
    ///    until staff of that city or the owner review them and move or enable them.
    /// 4. Without any service zone no trip could use an offer; the remaining offers are disabled and placed
    ///    in an unassigned city id that matches no city, so only the owner sees them and can move them.</summary>
    public partial class PromotionCity : Migration
    {
        /// <summary>Matches no service city: offers in it are seen by the owner only and apply to no trip.</summary>
        public const string UnassignedCity = "ffffffff-ffff-4fff-bfff-ffffffffffff";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CityId",
                schema: "promotions",
                table: "catalog",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql("""
                UPDATE promotions.catalog AS p SET "CityId" = COALESCE((
                    SELECT z."CityId" FROM trips.trips AS t JOIN geography.service_zones AS z ON z."Id" = t."ZoneId"
                    WHERE t."RiderId" = p."Id" AND t."Status" = 'Completed'
                    ORDER BY t."CompletedAt", t."Id" LIMIT 1), '00000000-0000-0000-0000-000000000000'::uuid)
                WHERE p."OwnerId" IS NOT NULL;
                """);
            migrationBuilder.Sql($"""
                DO $$
                DECLARE cities integer; chosen uuid;
                BEGIN
                    SELECT count(DISTINCT "CityId") INTO cities FROM geography.service_zones;
                    IF cities = 1 THEN
                        UPDATE promotions.catalog SET "CityId" = (SELECT "CityId" FROM geography.service_zones LIMIT 1)
                        WHERE "CityId" = '00000000-0000-0000-0000-000000000000'::uuid;
                    ELSE
                        SELECT "CityId" INTO chosen FROM geography.service_zones ORDER BY "Enabled" DESC, "CityId" LIMIT 1;
                        UPDATE promotions.catalog
                        SET "CityId" = COALESCE(chosen, '{UnassignedCity}'::uuid), "Enabled" = false, "Version" = "Version" + 1
                        WHERE "CityId" = '00000000-0000-0000-0000-000000000000'::uuid;
                    END IF;
                END $$;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_CityId",
                schema: "promotions",
                table: "catalog",
                column: "CityId");

            migrationBuilder.AddCheckConstraint(
                name: "ck_promotion_city",
                schema: "promotions",
                table: "catalog",
                sql: "\"CityId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_catalog_CityId",
                schema: "promotions",
                table: "catalog");

            migrationBuilder.DropCheckConstraint(
                name: "ck_promotion_city",
                schema: "promotions",
                table: "catalog");

            migrationBuilder.DropColumn(
                name: "CityId",
                schema: "promotions",
                table: "catalog");
        }
    }
}
