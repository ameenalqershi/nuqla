using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CashRemittanceStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cash_remittances",
                schema: "finance",
                columns: table => new
                {
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Method = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_remittances", x => x.SettlementId);
                    table.CheckConstraint("ck_cash_remittance", " \"AmountMinor\">=0 AND \"Method\" IN ('transfer','wallet','office') AND length(\"Reference\") BETWEEN 3 AND 60 AND \"RecordedBy\"<>\"CaptainId\" ");
                    table.ForeignKey(
                        name: "FK_cash_remittances_accounts_RecordedBy",
                        column: x => x.RecordedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cash_remittances_cash_settlement_drafts_SettlementId_Captai~",
                        columns: x => new { x.SettlementId, x.CaptainId },
                        principalSchema: "finance",
                        principalTable: "cash_settlement_drafts",
                        principalColumns: new[] { "Id", "CaptainId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cash_remittances_Method_Reference",
                schema: "finance",
                table: "cash_remittances",
                columns: new[] { "Method", "Reference" });

            migrationBuilder.CreateIndex(
                name: "IX_cash_remittances_RecordedBy",
                schema: "finance",
                table: "cash_remittances",
                column: "RecordedBy");

            migrationBuilder.CreateIndex(
                name: "IX_cash_remittances_SettlementId_CaptainId",
                schema: "finance",
                table: "cash_remittances",
                columns: new[] { "SettlementId", "CaptainId" },
                unique: true);
            migrationBuilder.Sql("""
                CREATE FUNCTION finance.guard_cash_remittance() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    PERFORM pg_advisory_xact_lock(hashtextextended('finance:payables',0));
                    IF NOT EXISTS(SELECT 1 FROM finance.cash_settlement_drafts d
                        JOIN identity.accounts a ON a."Id"=NEW."RecordedBy"
                        JOIN finance.cash_settlement_approval_decisions x ON x."SettlementId"=d."Id" AND x."Approved"
                        WHERE d."Id"=NEW."SettlementId" AND d."CaptainId"=NEW."CaptainId"
                        AND a."Role"='control' AND a."Status"='active'
                        AND NEW."AmountMinor"=d."CommissionMinor" AND NEW."RecordedAt">=x."DecidedAt")
                    OR EXISTS(SELECT 1 FROM finance.cash_remittances r WHERE r."Method"=NEW."Method"
                        AND r."Reference"=NEW."Reference" AND r."CaptainId"<>NEW."CaptainId")
                    THEN RAISE EXCEPTION 'Invalid cash remittance' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER guard_cash_remittance BEFORE INSERT ON finance.cash_remittances
                    FOR EACH ROW EXECUTE FUNCTION finance.guard_cash_remittance();
                CREATE TRIGGER protect_cash_remittance BEFORE UPDATE OR DELETE OR TRUNCATE ON finance.cash_remittances
                    FOR EACH STATEMENT EXECUTE FUNCTION finance.protect_cash_settlement_draft();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM finance.cash_remittances) THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded cash remittances' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "cash_remittances",
                schema: "finance");
            migrationBuilder.Sql("DROP FUNCTION finance.guard_cash_remittance();");
        }
    }
}
