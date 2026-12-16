using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PricingRouteEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fare_quote_route_evidence",
                schema: "pricing",
                columns: table => new
                {
                    FareQuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupZoneId = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupZoneVersion = table.Column<long>(type: "bigint", nullable: false),
                    PickupMultiplier = table.Column<int>(type: "integer", nullable: false),
                    DestinationZoneId = table.Column<Guid>(type: "uuid", nullable: false),
                    DestinationZoneVersion = table.Column<long>(type: "bigint", nullable: false),
                    DestinationMultiplier = table.Column<int>(type: "integer", nullable: false),
                    CategoryVersion = table.Column<long>(type: "bigint", nullable: false),
                    PickupLatitude = table.Column<double>(type: "double precision", nullable: false),
                    PickupLongitude = table.Column<double>(type: "double precision", nullable: false),
                    DestinationLatitude = table.Column<double>(type: "double precision", nullable: false),
                    DestinationLongitude = table.Column<double>(type: "double precision", nullable: false),
                    CalculatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fare_quote_route_evidence", x => x.FareQuoteId);
                    table.CheckConstraint("ck_route_evidence_points", "\"PickupLatitude\" BETWEEN -90 AND 90 AND \"DestinationLatitude\" BETWEEN -90 AND 90 AND \"PickupLongitude\" BETWEEN -180 AND 180 AND \"DestinationLongitude\" BETWEEN -180 AND 180");
                    table.CheckConstraint("ck_route_evidence_policy", "\"PickupZoneId\" = \"DestinationZoneId\" AND \"PickupZoneVersion\" = \"DestinationZoneVersion\" AND \"PickupMultiplier\" = 10000 AND \"DestinationMultiplier\" = 10000");
                    table.CheckConstraint("ck_route_evidence_versions", "\"PickupZoneVersion\" > 0 AND \"DestinationZoneVersion\" > 0 AND \"CategoryVersion\" > 0");
                    table.ForeignKey(
                        name: "FK_fare_quote_route_evidence_fare_quotes_FareQuoteId",
                        column: x => x.FareQuoteId,
                        principalSchema: "pricing",
                        principalTable: "fare_quotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fare_quote_route_evidence",
                schema: "pricing");
        }
    }
}
