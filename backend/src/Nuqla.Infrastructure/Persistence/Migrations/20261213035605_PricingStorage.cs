using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PricingStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "pricing");

            migrationBuilder.CreateTable(
                name: "tariff_revisions",
                schema: "pricing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    BaseFare = table.Column<long>(type: "bigint", nullable: false),
                    PerKilometer = table.Column<long>(type: "bigint", nullable: false),
                    PerMinute = table.Column<long>(type: "bigint", nullable: false),
                    MinimumFare = table.Column<long>(type: "bigint", nullable: false),
                    WaitingPerMinute = table.Column<long>(type: "bigint", nullable: false),
                    PeakMultiplierBasisPoints = table.Column<int>(type: "integer", nullable: false),
                    CommissionBasisPoints = table.Column<int>(type: "integer", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tariff_revisions", x => new { x.Id, x.Version });
                    table.CheckConstraint("ck_tariff_bps", "\"PeakMultiplierBasisPoints\" BETWEEN 1 AND 100000 AND \"CommissionBasisPoints\" BETWEEN 0 AND 10000");
                    table.CheckConstraint("ck_tariff_rates", "\"BaseFare\" >= 0 AND \"PerKilometer\" >= 0 AND \"PerMinute\" >= 0 AND \"MinimumFare\" >= 0 AND \"WaitingPerMinute\" >= 0");
                    table.CheckConstraint("ck_tariff_version", "\"Version\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "fare_quotes",
                schema: "pricing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupId = table.Column<Guid>(type: "uuid", nullable: false),
                    DestinationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TariffId = table.Column<Guid>(type: "uuid", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    TariffVersion = table.Column<long>(type: "bigint", nullable: false),
                    Seats = table.Column<int>(type: "integer", nullable: false),
                    DistanceMeters = table.Column<long>(type: "bigint", nullable: false),
                    DurationSeconds = table.Column<int>(type: "integer", nullable: false),
                    AmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    CommissionMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fare_quotes", x => x.Id);
                    table.CheckConstraint("ck_quote_amount", "\"AmountMinorUnits\" >= 0 AND \"CommissionMinorUnits\" BETWEEN 0 AND \"AmountMinorUnits\"");
                    table.CheckConstraint("ck_quote_expiration", "\"ExpiresAt\" > \"IssuedAt\"");
                    table.CheckConstraint("ck_quote_measurements", "\"Seats\" > 0 AND \"DistanceMeters\" >= 0 AND \"DurationSeconds\" >= 0");
                    table.ForeignKey(
                        name: "FK_fare_quotes_tariff_revisions_TariffId_TariffVersion",
                        columns: x => new { x.TariffId, x.TariffVersion },
                        principalSchema: "pricing",
                        principalTable: "tariff_revisions",
                        principalColumns: new[] { "Id", "Version" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fare_quotes_ExpiresAt",
                schema: "pricing",
                table: "fare_quotes",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_fare_quotes_RiderId_Id",
                schema: "pricing",
                table: "fare_quotes",
                columns: new[] { "RiderId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_fare_quotes_TariffId_TariffVersion",
                schema: "pricing",
                table: "fare_quotes",
                columns: new[] { "TariffId", "TariffVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_tariff_revisions_ZoneId_CategoryId_EffectiveFrom",
                schema: "pricing",
                table: "tariff_revisions",
                columns: new[] { "ZoneId", "CategoryId", "EffectiveFrom" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fare_quotes",
                schema: "pricing");

            migrationBuilder.DropTable(
                name: "tariff_revisions",
                schema: "pricing");
        }
    }
}
