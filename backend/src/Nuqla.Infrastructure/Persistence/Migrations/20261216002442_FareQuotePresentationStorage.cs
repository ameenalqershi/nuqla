using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FareQuotePresentationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fare_quote_presentation",
                schema: "pricing",
                columns: table => new
                {
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupLabel = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    PickupAddress = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DestinationLabel = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DestinationAddress = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CategoryName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    PickupEtaMinSeconds = table.Column<int>(type: "integer", nullable: false),
                    PickupEtaMaxSeconds = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fare_quote_presentation", x => x.QuoteId);
                    table.CheckConstraint("ck_quote_presentation", "length(btrim(\"PickupLabel\")) > 0 AND length(btrim(\"PickupAddress\")) > 0\nAND length(btrim(\"DestinationLabel\")) > 0 AND length(btrim(\"DestinationAddress\")) > 0\nAND length(btrim(\"CategoryName\")) > 0\nAND \"PickupEtaMinSeconds\" > 0 AND \"PickupEtaMaxSeconds\" >= \"PickupEtaMinSeconds\"");
                    table.ForeignKey(
                        name: "FK_fare_quote_presentation_fare_quotes_QuoteId",
                        column: x => x.QuoteId,
                        principalSchema: "pricing",
                        principalTable: "fare_quotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.Sql("""
                CREATE FUNCTION pricing.reject_fare_presentation_change() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    RAISE EXCEPTION 'Verified fare presentation is immutable' USING ERRCODE = '23514';
                END;
                $fn$;
                CREATE TRIGGER protect_fare_presentation BEFORE UPDATE OR DELETE OR TRUNCATE ON pricing.fare_quote_presentation
                    FOR EACH STATEMENT EXECUTE FUNCTION pricing.reject_fare_presentation_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM pricing.fare_quote_presentation) THEN
                        RAISE EXCEPTION 'Cannot downgrade verified fare presentations' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "fare_quote_presentation",
                schema: "pricing");
            migrationBuilder.Sql("DROP FUNCTION pricing.reject_fare_presentation_change();");
        }
    }
}
