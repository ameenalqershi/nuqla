using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TripCancellationStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips");

            migrationBuilder.AddColumn<Guid>(
                name: "CancellationQuoteId",
                schema: "trips",
                table: "trips",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReasonCode",
                schema: "trips",
                table: "trips",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelledAt",
                schema: "trips",
                table: "trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cancellation_quotes",
                schema: "trips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripVersion = table.Column<long>(type: "bigint", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorRole = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyVersion = table.Column<long>(type: "bigint", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cancellation_quotes", x => x.Id);
                    table.UniqueConstraint("AK_cancellation_quotes_Id_TripId_ReasonCode", x => new { x.Id, x.TripId, x.ReasonCode });
                    table.CheckConstraint("ck_cancellation_quote_shape", "\"TripVersion\" > 0 AND \"PolicyVersion\" > 0 AND \"ExpiresAt\" > \"IssuedAt\"\nAND \"ActorRole\" IN ('rider','captain','control') AND length(btrim(\"ReasonCode\")) > 0");
                    table.ForeignKey(
                        name: "FK_cancellation_quotes_accounts_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cancellation_quotes_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trips_CancellationQuoteId",
                schema: "trips",
                table: "trips",
                column: "CancellationQuoteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trips_CancellationQuoteId_Id_CancellationReasonCode",
                schema: "trips",
                table: "trips",
                columns: new[] { "CancellationQuoteId", "Id", "CancellationReasonCode" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL AND \"StartedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived','InProgress','Completed') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" IN ('Arrived','InProgress','Completed') AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" IN ('Assigned','Arriving') AND \"ArrivedAt\" IS NULL))\n AND ((\"Status\" IN ('InProgress','Completed') AND \"StartedAt\" IS NOT NULL)\n   OR (\"Status\" NOT IN ('InProgress','Completed') AND \"StartedAt\" IS NULL)))\nOR (\"Status\" = 'Cancelled' AND \"StartedAt\" IS NULL AND\n    ((\"CaptainId\" IS NULL AND \"OfferId\" IS NULL AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL)\n    OR (\"CaptainId\" IS NOT NULL AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_cancellation",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" <> 'Cancelled' AND \"CancellationQuoteId\" IS NULL AND \"CancellationReasonCode\" IS NULL AND \"CancelledAt\" IS NULL)\nOR (\"Status\" = 'Cancelled' AND \"CancellationQuoteId\" IS NOT NULL\n    AND \"CancellationReasonCode\" IS NOT NULL AND length(btrim(\"CancellationReasonCode\")) > 0\n    AND \"CancelledAt\" IS NOT NULL AND \"CancelledAt\" = \"UpdatedAt\"\n    AND \"PaymentMethodId\" = '8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid)");

            migrationBuilder.CreateIndex(
                name: "IX_cancellation_quotes_ActorId",
                schema: "trips",
                table: "cancellation_quotes",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_cancellation_quotes_TripId",
                schema: "trips",
                table: "cancellation_quotes",
                column: "TripId");

            migrationBuilder.AddForeignKey(
                name: "FK_trips_cancellation_quotes_CancellationQuoteId_Id_Cancellati~",
                schema: "trips",
                table: "trips",
                columns: new[] { "CancellationQuoteId", "Id", "CancellationReasonCode" },
                principalSchema: "trips",
                principalTable: "cancellation_quotes",
                principalColumns: new[] { "Id", "TripId", "ReasonCode" },
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                CREATE FUNCTION trips.protect_cancellation_quote() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    RAISE EXCEPTION 'Cancellation quote is immutable' USING ERRCODE = '23514';
                END;
                $fn$;
                CREATE TRIGGER protect_cancellation_quote
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON trips.cancellation_quotes
                    FOR EACH STATEMENT EXECUTE FUNCTION trips.protect_cancellation_quote();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM trips.cancellation_quotes) THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded cancellation quotes' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_trips_cancellation_quotes_CancellationQuoteId_Id_Cancellati~",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropTable(
                name: "cancellation_quotes",
                schema: "trips");
            migrationBuilder.Sql("DROP FUNCTION trips.protect_cancellation_quote();");

            migrationBuilder.DropIndex(
                name: "IX_trips_CancellationQuoteId",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropIndex(
                name: "IX_trips_CancellationQuoteId_Id_CancellationReasonCode",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_cancellation",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CancellationQuoteId",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CancellationReasonCode",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                schema: "trips",
                table: "trips");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_assignment_state",
                schema: "trips",
                table: "trips",
                sql: "(\"Status\" = 'Searching' AND \"CaptainId\" IS NULL AND \"OfferId\" IS NULL\n AND \"AssignedAt\" IS NULL AND \"ArrivedAt\" IS NULL AND \"StartedAt\" IS NULL)\nOR (\"Status\" IN ('Assigned','Arriving','Arrived','InProgress','Completed') AND \"CaptainId\" IS NOT NULL\n AND \"CaptainId\" <> \"RiderId\" AND \"OfferId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL\n AND ((\"Status\" IN ('Arrived','InProgress','Completed') AND \"ArrivedAt\" IS NOT NULL)\n   OR (\"Status\" IN ('Assigned','Arriving') AND \"ArrivedAt\" IS NULL))\n AND ((\"Status\" IN ('InProgress','Completed') AND \"StartedAt\" IS NOT NULL)\n   OR (\"Status\" NOT IN ('InProgress','Completed') AND \"StartedAt\" IS NULL)))");
        }
    }
}
