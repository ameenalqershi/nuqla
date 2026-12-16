using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CashSettlementDraftStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cash_settlement_drafts",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyVersion = table.Column<long>(type: "bigint", nullable: false),
                    PeriodFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PeriodTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GrossMinor = table.Column<long>(type: "bigint", nullable: false),
                    CommissionMinor = table.Column<long>(type: "bigint", nullable: false),
                    NetMinor = table.Column<long>(type: "bigint", nullable: false),
                    TripCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_settlement_drafts", x => x.Id);
                    table.UniqueConstraint("AK_cash_settlement_drafts_Id_CaptainId", x => new { x.Id, x.CaptainId });
                    table.CheckConstraint("ck_cash_settlement_draft", "\"PolicyVersion\">0 AND \"PeriodFrom\"<\"PeriodTo\" AND \"PeriodTo\"<=\"CreatedAt\"\nAND \"GrossMinor\">0 AND \"CommissionMinor\" BETWEEN 0 AND \"GrossMinor\"\nAND \"NetMinor\"=\"GrossMinor\"-\"CommissionMinor\" AND \"TripCount\" BETWEEN 1 AND 10000");
                    table.ForeignKey(
                        name: "FK_cash_settlement_drafts_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cash_settlement_lines",
                schema: "finance",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrossMinor = table.Column<long>(type: "bigint", nullable: false),
                    CommissionMinor = table.Column<long>(type: "bigint", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_settlement_lines", x => x.TripId);
                    table.CheckConstraint("ck_cash_settlement_line", " \"GrossMinor\">0 AND \"CommissionMinor\" BETWEEN 0 AND \"GrossMinor\" ");
                    table.ForeignKey(
                        name: "FK_cash_settlement_lines_cash_settlement_drafts_SettlementId_C~",
                        columns: x => new { x.SettlementId, x.CaptainId },
                        principalSchema: "finance",
                        principalTable: "cash_settlement_drafts",
                        principalColumns: new[] { "Id", "CaptainId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cash_settlement_lines_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cash_settlement_drafts_CaptainId_PeriodFrom_PeriodTo",
                schema: "finance",
                table: "cash_settlement_drafts",
                columns: new[] { "CaptainId", "PeriodFrom", "PeriodTo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cash_settlement_lines_SettlementId_CaptainId",
                schema: "finance",
                table: "cash_settlement_lines",
                columns: new[] { "SettlementId", "CaptainId" });
            migrationBuilder.Sql("""
                CREATE FUNCTION finance.guard_cash_settlement_draft() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    PERFORM pg_advisory_xact_lock(hashtextextended('finance:payables',0));
                    IF NEW."PeriodTo"-NEW."PeriodFrom">interval '31 days' OR EXISTS(
                        SELECT 1 FROM finance.cash_settlement_drafts d WHERE d."CaptainId"=NEW."CaptainId"
                        AND d."PeriodFrom"<NEW."PeriodTo" AND d."PeriodTo">NEW."PeriodFrom") THEN
                        RAISE EXCEPTION 'Overlapping or excessive settlement period' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER guard_cash_settlement_draft BEFORE INSERT ON finance.cash_settlement_drafts
                    FOR EACH ROW EXECUTE FUNCTION finance.guard_cash_settlement_draft();

                CREATE FUNCTION finance.guard_cash_settlement_line() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF NOT EXISTS(SELECT 1 FROM finance.cash_settlement_drafts d
                        JOIN trips.trips t ON t."Id"=NEW."TripId"
                        WHERE d."Id"=NEW."SettlementId" AND d."CaptainId"=NEW."CaptainId"
                        AND t."CaptainId"=NEW."CaptainId" AND t."Status"='Completed'
                        AND t."PaymentMethodId"='8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid
                        AND t."CashConfirmedAt"=NEW."ConfirmedAt" AND t."FinalFareMinor"=NEW."GrossMinor"
                        AND t."FinalCommissionMinor"=NEW."CommissionMinor"
                        AND NEW."ConfirmedAt">=d."PeriodFrom" AND NEW."ConfirmedAt"<d."PeriodTo"
                        AND NOT EXISTS(SELECT 1 FROM payments.operations p WHERE p."TripId"=t."Id"
                            AND p."Kind"='Fare' AND p."Status"<>'Failed')
                        AND NOT EXISTS(SELECT 1 FROM finance.earnings e WHERE e."TripId"=t."Id")
                        AND (SELECT COUNT(*) FROM finance.cash_settlement_lines l WHERE l."SettlementId"=d."Id")<d."TripCount")
                    THEN RAISE EXCEPTION 'Settlement line must match confirmed cash evidence' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER guard_cash_settlement_line BEFORE INSERT ON finance.cash_settlement_lines
                    FOR EACH ROW EXECUTE FUNCTION finance.guard_cash_settlement_line();

                CREATE FUNCTION finance.verify_cash_settlement_totals() RETURNS trigger LANGUAGE plpgsql AS $fn$
                DECLARE actual_count bigint; actual_gross numeric; actual_commission numeric; eligible_count bigint;
                BEGIN
                    SELECT COUNT(*),COALESCE(SUM("GrossMinor"),0),COALESCE(SUM("CommissionMinor"),0)
                    INTO actual_count,actual_gross,actual_commission
                    FROM finance.cash_settlement_lines WHERE "SettlementId"=NEW."Id";
                    SELECT COUNT(*) INTO eligible_count FROM trips.trips t WHERE t."CaptainId"=NEW."CaptainId"
                        AND t."Status"='Completed' AND t."PaymentMethodId"='8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid
                        AND t."CashConfirmedAt">=NEW."PeriodFrom" AND t."CashConfirmedAt"<NEW."PeriodTo";
                    IF actual_count<>NEW."TripCount" OR actual_count<>eligible_count OR
                        actual_gross<>NEW."GrossMinor" OR actual_commission<>NEW."CommissionMinor"
                    THEN RAISE EXCEPTION 'Settlement membership and totals must reconcile at commit' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END;
                $fn$;
                CREATE CONSTRAINT TRIGGER verify_cash_settlement_totals AFTER INSERT ON finance.cash_settlement_drafts
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance.verify_cash_settlement_totals();

                CREATE FUNCTION finance.protect_cash_settlement_draft() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN RAISE EXCEPTION 'Cash settlement proposal is immutable' USING ERRCODE='23514'; END;
                $fn$;
                CREATE TRIGGER protect_cash_settlement_draft BEFORE UPDATE OR DELETE OR TRUNCATE ON finance.cash_settlement_drafts
                    FOR EACH STATEMENT EXECUTE FUNCTION finance.protect_cash_settlement_draft();
                CREATE TRIGGER protect_cash_settlement_line BEFORE UPDATE OR DELETE OR TRUNCATE ON finance.cash_settlement_lines
                    FOR EACH STATEMENT EXECUTE FUNCTION finance.protect_cash_settlement_draft();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM finance.cash_settlement_drafts) THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded cash settlement proposals' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "cash_settlement_lines",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "cash_settlement_drafts",
                schema: "finance");
            migrationBuilder.Sql("""
                DROP FUNCTION finance.guard_cash_settlement_draft();
                DROP FUNCTION finance.guard_cash_settlement_line();
                DROP FUNCTION finance.verify_cash_settlement_totals();
                DROP FUNCTION finance.protect_cash_settlement_draft();
                """);
        }
    }
}
