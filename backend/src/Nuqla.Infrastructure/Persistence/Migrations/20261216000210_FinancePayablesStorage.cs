using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinancePayablesStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "finance");

            migrationBuilder.CreateTable(
                name: "earnings",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    GrossMinor = table.Column<long>(type: "bigint", nullable: false),
                    CommissionMinor = table.Column<long>(type: "bigint", nullable: false),
                    NetMinor = table.Column<long>(type: "bigint", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_earnings", x => x.Id);
                    table.CheckConstraint("ck_earning_amount", "\"GrossMinor\" > 0 AND \"CommissionMinor\" BETWEEN 0 AND \"GrossMinor\"\nAND \"NetMinor\" = \"GrossMinor\" - \"CommissionMinor\" AND \"RecordedBy\" <> \"CaptainId\"");
                    table.ForeignKey(
                        name: "FK_earnings_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_earnings_accounts_RecordedBy",
                        column: x => x.RecordedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_earnings_operations_PaymentId",
                        column: x => x.PaymentId,
                        principalSchema: "payments",
                        principalTable: "operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_earnings_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "withdrawals",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    PayoutMethodId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    FeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_withdrawals", x => x.Id);
                    table.CheckConstraint("ck_withdrawal_shape", "\"AmountMinor\" > 0 AND \"FeeMinor\" >= 0 AND \"FeeMinor\" < \"AmountMinor\" AND\n((\"Status\" = 'Pending' AND \"Version\" = 1)\nOR (\"Status\" = 'Approved' AND \"Version\" = 2)\nOR (\"Status\" = 'Processing' AND \"Version\" = 3)\nOR (\"Status\" IN ('Succeeded','Failed') AND \"Version\" = 4)\nOR (\"Status\" = 'Rejected' AND \"Version\" IN (2,3)))");
                    table.ForeignKey(
                        name: "FK_withdrawals_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "withdrawal_audit",
                schema: "finance",
                columns: table => new
                {
                    WithdrawalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_withdrawal_audit", x => new { x.WithdrawalId, x.Version });
                    table.CheckConstraint("ck_withdrawal_audit", "\"Version\" BETWEEN 1 AND 4 AND \"Status\" IN ('Pending','Approved','Processing','Succeeded','Rejected','Failed')");
                    table.ForeignKey(
                        name: "FK_withdrawal_audit_accounts_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_withdrawal_audit_withdrawals_WithdrawalId",
                        column: x => x.WithdrawalId,
                        principalSchema: "finance",
                        principalTable: "withdrawals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_earnings_CaptainId",
                schema: "finance",
                table: "earnings",
                column: "CaptainId");

            migrationBuilder.CreateIndex(
                name: "IX_earnings_EvidenceId",
                schema: "finance",
                table: "earnings",
                column: "EvidenceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_earnings_PaymentId",
                schema: "finance",
                table: "earnings",
                column: "PaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_earnings_RecordedBy",
                schema: "finance",
                table: "earnings",
                column: "RecordedBy");

            migrationBuilder.CreateIndex(
                name: "IX_earnings_TripId",
                schema: "finance",
                table: "earnings",
                column: "TripId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_withdrawal_audit_ActorId",
                schema: "finance",
                table: "withdrawal_audit",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_withdrawal_audit_EvidenceId",
                schema: "finance",
                table: "withdrawal_audit",
                column: "EvidenceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_withdrawals_CaptainId",
                schema: "finance",
                table: "withdrawals",
                column: "CaptainId");

            migrationBuilder.CreateIndex(
                name: "IX_withdrawals_ReferenceId",
                schema: "finance",
                table: "withdrawals",
                column: "ReferenceId",
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION finance.reject_history_change() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    RAISE EXCEPTION 'Financial history is append-only' USING ERRCODE = '23514';
                END;
                $fn$;
                CREATE TRIGGER protect_earnings BEFORE UPDATE OR DELETE OR TRUNCATE ON finance.earnings
                    FOR EACH STATEMENT EXECUTE FUNCTION finance.reject_history_change();
                CREATE TRIGGER protect_audit BEFORE UPDATE OR DELETE OR TRUNCATE ON finance.withdrawal_audit
                    FOR EACH STATEMENT EXECUTE FUNCTION finance.reject_history_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM finance.earnings) OR EXISTS (SELECT 1 FROM finance.withdrawals)
                       OR EXISTS (SELECT 1 FROM finance.withdrawal_audit) THEN
                        RAISE EXCEPTION 'Cannot downgrade populated financial history' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "earnings",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "withdrawal_audit",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "withdrawals",
                schema: "finance");
            migrationBuilder.Sql("DROP FUNCTION finance.reject_history_change();");
        }
    }
}
