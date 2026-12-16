using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentEvidenceStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payments");

            migrationBuilder.CreateTable(
                name: "operations",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operations", x => x.Id);
                    table.CheckConstraint("ck_payment_shape", "\"AmountMinor\" > 0 AND \"Version\" > 0 AND \"UpdatedAt\" >= \"CreatedAt\"\nAND \"ProviderId\" <> '00000000-0000-0000-0000-000000000000'::uuid\nAND \"ReferenceId\" <> '00000000-0000-0000-0000-000000000000'::uuid\nAND \"EvidenceId\" <> '00000000-0000-0000-0000-000000000000'::uuid\nAND ((\"Kind\" = 'Refund' AND \"ParentId\" IS NOT NULL AND \"ParentId\" <> \"Id\")\n  OR (\"Kind\" IN ('Fare','Tip') AND \"ParentId\" IS NULL))\nAND ((\"Status\" = 'Pending' AND \"Version\" = 1)\n  OR (\"Status\" IN ('Succeeded','Failed') AND \"Version\" = 2))");
                    table.ForeignKey(
                        name: "FK_operations_accounts_RiderId",
                        column: x => x.RiderId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_operations_operations_ParentId",
                        column: x => x.ParentId,
                        principalSchema: "payments",
                        principalTable: "operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_operations_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "event_receipts",
                schema: "payments",
                columns: table => new
                {
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BodyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_receipts", x => new { x.ProviderId, x.EventId });
                    table.CheckConstraint("ck_payment_event", "\"BodyHash\" ~ '^[0-9a-f]{64}$' AND \"Result\" IN ('Succeeded','Failed')");
                    table.ForeignKey(
                        name: "FK_event_receipts_operations_OperationId",
                        column: x => x.OperationId,
                        principalSchema: "payments",
                        principalTable: "operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_receipts_OperationId",
                schema: "payments",
                table: "event_receipts",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_operations_EvidenceId",
                schema: "payments",
                table: "operations",
                column: "EvidenceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_operations_Kind_ReferenceId",
                schema: "payments",
                table: "operations",
                columns: new[] { "Kind", "ReferenceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_operations_ParentId",
                schema: "payments",
                table: "operations",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_operations_RiderId",
                schema: "payments",
                table: "operations",
                column: "RiderId");

            migrationBuilder.CreateIndex(
                name: "IX_operations_TripId_Kind",
                schema: "payments",
                table: "operations",
                columns: new[] { "TripId", "Kind" },
                unique: true,
                filter: "\"Kind\" IN ('Fare','Tip') AND \"Status\" <> 'Failed'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM payments.operations) OR EXISTS (SELECT 1 FROM payments.event_receipts) THEN
                        RAISE EXCEPTION 'Cannot downgrade populated payment evidence' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "event_receipts",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "operations",
                schema: "payments");
        }
    }
}
