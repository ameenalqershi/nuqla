using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromotionQuoteIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_quote_bindings_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "quote_bindings",
                columns: new[] { "QuoteId", "RiderId", "GrossFareMinor" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_fare_quotes_Id_RiderId_AmountMinorUnits",
                schema: "pricing",
                table: "fare_quotes",
                columns: new[] { "Id", "RiderId", "AmountMinorUnits" });

            migrationBuilder.CreateIndex(
                name: "IX_redemptions_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "redemptions",
                columns: new[] { "QuoteId", "RiderId", "GrossFareMinor" });

            migrationBuilder.AddForeignKey(
                name: "FK_quote_bindings_fare_quotes_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "quote_bindings",
                columns: new[] { "QuoteId", "RiderId", "GrossFareMinor" },
                principalSchema: "pricing",
                principalTable: "fare_quotes",
                principalColumns: new[] { "Id", "RiderId", "AmountMinorUnits" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_redemptions_quote_bindings_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "redemptions",
                columns: new[] { "QuoteId", "RiderId", "GrossFareMinor" },
                principalSchema: "promotions",
                principalTable: "quote_bindings",
                principalColumns: new[] { "QuoteId", "RiderId", "GrossFareMinor" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_quote_bindings_fare_quotes_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "quote_bindings");

            migrationBuilder.DropForeignKey(
                name: "FK_redemptions_quote_bindings_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "redemptions");

            migrationBuilder.DropIndex(
                name: "IX_redemptions_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "redemptions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_quote_bindings_QuoteId_RiderId_GrossFareMinor",
                schema: "promotions",
                table: "quote_bindings");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_fare_quotes_Id_RiderId_AmountMinorUnits",
                schema: "pricing",
                table: "fare_quotes");
        }
    }
}
