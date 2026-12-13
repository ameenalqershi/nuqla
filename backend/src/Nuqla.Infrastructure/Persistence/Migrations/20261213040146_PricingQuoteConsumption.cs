using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PricingQuoteConsumption : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConsumedAt",
                schema: "pricing",
                table: "fare_quotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConsumedBookingId",
                schema: "pricing",
                table: "fare_quotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_fare_quotes_ConsumedBookingId",
                schema: "pricing",
                table: "fare_quotes",
                column: "ConsumedBookingId",
                unique: true,
                filter: "\"ConsumedBookingId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_quote_consumption",
                schema: "pricing",
                table: "fare_quotes",
                sql: "(\"ConsumedBookingId\" IS NULL AND \"ConsumedAt\" IS NULL) OR (\"ConsumedBookingId\" IS NOT NULL AND \"ConsumedAt\" IS NOT NULL AND \"ConsumedAt\" >= \"IssuedAt\" AND \"ConsumedAt\" < \"ExpiresAt\")");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fare_quotes_ConsumedBookingId",
                schema: "pricing",
                table: "fare_quotes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quote_consumption",
                schema: "pricing",
                table: "fare_quotes");

            migrationBuilder.DropColumn(
                name: "ConsumedAt",
                schema: "pricing",
                table: "fare_quotes");

            migrationBuilder.DropColumn(
                name: "ConsumedBookingId",
                schema: "pricing",
                table: "fare_quotes");
        }
    }
}
