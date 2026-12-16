using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripLifecycleStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "trips");

            migrationBuilder.CreateTable(
                name: "trips",
                schema: "trips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentMethodId = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupId = table.Column<Guid>(type: "uuid", nullable: false),
                    DestinationId = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupLatitude = table.Column<double>(type: "double precision", nullable: false),
                    PickupLongitude = table.Column<double>(type: "double precision", nullable: false),
                    DestinationLatitude = table.Column<double>(type: "double precision", nullable: false),
                    DestinationLongitude = table.Column<double>(type: "double precision", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryVersion = table.Column<long>(type: "bigint", nullable: false),
                    Passengers = table.Column<int>(type: "integer", nullable: false),
                    TariffId = table.Column<Guid>(type: "uuid", nullable: false),
                    TariffVersion = table.Column<long>(type: "bigint", nullable: false),
                    QuotedFareMinor = table.Column<long>(type: "bigint", nullable: false),
                    QuotedCommissionMinor = table.Column<long>(type: "bigint", nullable: false),
                    BookedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: true),
                    OfferId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ArrivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trips", x => x.Id);
                    table.CheckConstraint("ck_trip_assignment_state", "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" = 'Arrived' AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" <> 'Arrived' AND \"ArrivedAt\" IS NULL)))");
                    table.CheckConstraint("ck_trip_points", "\"PickupLatitude\" BETWEEN -90 AND 90 AND \"DestinationLatitude\" BETWEEN -90 AND 90\nAND \"PickupLongitude\" BETWEEN -180 AND 180 AND \"DestinationLongitude\" BETWEEN -180 AND 180\nAND (\"PickupLatitude\" <> \"DestinationLatitude\" OR \"PickupLongitude\" <> \"DestinationLongitude\")\nAND \"PickupId\" <> \"DestinationId\"");
                    table.CheckConstraint("ck_trip_quote_amounts", "\"QuotedFareMinor\" >= 0 AND \"QuotedCommissionMinor\" BETWEEN 0 AND \"QuotedFareMinor\"");
                    table.CheckConstraint("ck_trip_time", "\"UpdatedAt\" >= \"BookedAt\" AND (\"AssignedAt\" IS NULL OR\n\"AssignedAt\" BETWEEN \"BookedAt\" AND \"UpdatedAt\")\nAND (\"ArrivedAt\" IS NULL OR (\"AssignedAt\" IS NOT NULL AND\n\"ArrivedAt\" BETWEEN \"AssignedAt\" AND \"UpdatedAt\"))");
                    table.CheckConstraint("ck_trip_versions", "\"Version\" > 0 AND \"CategoryVersion\" > 0 AND \"TariffVersion\" > 0 AND \"Passengers\" > 0");
                    table.ForeignKey(
                        name: "FK_trips_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trips_accounts_RiderId",
                        column: x => x.RiderId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trips_fare_quotes_QuoteId_RiderId_QuotedFareMinor",
                        columns: x => new { x.QuoteId, x.RiderId, x.QuotedFareMinor },
                        principalSchema: "pricing",
                        principalTable: "fare_quotes",
                        principalColumns: new[] { "Id", "RiderId", "AmountMinorUnits" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trips_CaptainId",
                schema: "trips",
                table: "trips",
                column: "CaptainId",
                unique: true,
                filter: "\"CaptainId\" IS NOT NULL AND \"Status\" IN ('Assigned','Arriving','Arrived','InProgress')");

            migrationBuilder.CreateIndex(
                name: "IX_trips_OfferId",
                schema: "trips",
                table: "trips",
                column: "OfferId",
                unique: true,
                filter: "\"OfferId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_trips_QuoteId",
                schema: "trips",
                table: "trips",
                column: "QuoteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trips_QuoteId_RiderId_QuotedFareMinor",
                schema: "trips",
                table: "trips",
                columns: new[] { "QuoteId", "RiderId", "QuotedFareMinor" });

            migrationBuilder.CreateIndex(
                name: "IX_trips_RiderId_Id",
                schema: "trips",
                table: "trips",
                columns: new[] { "RiderId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_trips_Status_Id",
                schema: "trips",
                table: "trips",
                columns: new[] { "Status", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trips",
                schema: "trips");
        }
    }
}
