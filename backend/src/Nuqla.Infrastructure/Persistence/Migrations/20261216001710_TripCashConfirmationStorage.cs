using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripCashConfirmationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CashConfirmationKeyHash",
                schema: "trips",
                table: "trips",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CashConfirmationRequestVersion",
                schema: "trips",
                table: "trips",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CashConfirmedAt",
                schema: "trips",
                table: "trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_trips_CaptainId_CashConfirmationKeyHash",
                schema: "trips",
                table: "trips",
                columns: new[] { "CaptainId", "CashConfirmationKeyHash" },
                unique: true,
                filter: "\"CashConfirmationKeyHash\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_cash_confirmation",
                schema: "trips",
                table: "trips",
                sql: "(\"CashConfirmedAt\" IS NULL AND \"CashConfirmationKeyHash\" IS NULL AND \"CashConfirmationRequestVersion\" IS NULL)\nOR (\"CashConfirmedAt\" IS NOT NULL AND \"CashConfirmationKeyHash\" IS NOT NULL\n AND \"CashConfirmationKeyHash\" ~ '^[0-9a-f]{64}$'\n AND \"CashConfirmationRequestVersion\" IS NOT NULL AND \"CashConfirmationRequestVersion\" > 0\n AND \"CashConfirmationRequestVersion\" < \"Version\"\n AND \"Status\" = 'Completed' AND \"CompletedAt\" IS NOT NULL\n AND \"CashConfirmedAt\" BETWEEN \"CompletedAt\" AND \"UpdatedAt\"\n AND \"PaymentMethodId\" = '8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM trips.trips WHERE "CashConfirmedAt" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded cash confirmations' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropIndex(
                name: "IX_trips_CaptainId_CashConfirmationKeyHash",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_cash_confirmation",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CashConfirmationKeyHash",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CashConfirmationRequestVersion",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CashConfirmedAt",
                schema: "trips",
                table: "trips");
        }
    }
}
