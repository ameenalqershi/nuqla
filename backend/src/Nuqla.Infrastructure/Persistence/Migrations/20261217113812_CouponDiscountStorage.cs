using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CouponDiscountStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_quote_amounts",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_settlement_line",
                schema: "finance",
                table: "cash_settlement_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_settlement_draft",
                schema: "finance",
                table: "cash_settlement_drafts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_remittance",
                schema: "finance",
                table: "cash_remittances");

            migrationBuilder.AddColumn<long>(
                name: "DiscountMinor",
                schema: "trips",
                table: "trips",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "DiscountMinor",
                schema: "finance",
                table: "cash_settlement_lines",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "BonusMinor",
                schema: "finance",
                table: "cash_settlement_drafts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "DiscountMinor",
                schema: "finance",
                table: "cash_settlement_drafts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_quote_amounts",
                schema: "trips",
                table: "trips",
                sql: "\"QuotedFareMinor\" >= 0 AND \"QuotedCommissionMinor\" BETWEEN 0 AND \"QuotedFareMinor\"\nAND \"DiscountMinor\" BETWEEN 0 AND \"QuotedFareMinor\"");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_settlement_line",
                schema: "finance",
                table: "cash_settlement_lines",
                sql: " \"GrossMinor\">0 AND \"CommissionMinor\" BETWEEN 0 AND \"GrossMinor\" AND \"DiscountMinor\" BETWEEN 0 AND \"GrossMinor\" ");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_settlement_draft",
                schema: "finance",
                table: "cash_settlement_drafts",
                sql: "\"PolicyVersion\">0 AND \"PeriodFrom\"<\"PeriodTo\" AND \"PeriodTo\"<=\"CreatedAt\"\nAND \"GrossMinor\">0 AND \"CommissionMinor\" BETWEEN 0 AND \"GrossMinor\"\nAND \"NetMinor\"=\"GrossMinor\"-\"CommissionMinor\" AND \"TripCount\" BETWEEN 1 AND 10000\nAND \"DiscountMinor\" BETWEEN 0 AND \"GrossMinor\" AND \"BonusMinor\">=0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_remittance",
                schema: "finance",
                table: "cash_remittances",
                sql: " \"Method\" IN ('transfer','wallet','office') AND length(\"Reference\") BETWEEN 3 AND 60 AND \"RecordedBy\"<>\"CaptainId\" ");
            migrationBuilder.Sql(Guards(
                """ AND LEAST(t."DiscountMinor",t."FinalFareMinor")=NEW."DiscountMinor" """,
                """ OR (SELECT COALESCE(SUM("DiscountMinor"),0) FROM finance.cash_settlement_lines WHERE "SettlementId"=NEW."Id")<>NEW."DiscountMinor" """,
                """ d."CommissionMinor"-d."DiscountMinor"-d."BonusMinor" """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM trips.trips WHERE "DiscountMinor"<>0)
                        OR EXISTS(SELECT 1 FROM finance.cash_settlement_drafts WHERE "DiscountMinor"<>0 OR "BonusMinor"<>0) THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded discounts or rewards' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.Sql(Guards("","",""" d."CommissionMinor" """));
            migrationBuilder.DropCheckConstraint(
                name: "ck_trip_quote_amounts",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_settlement_line",
                schema: "finance",
                table: "cash_settlement_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_settlement_draft",
                schema: "finance",
                table: "cash_settlement_drafts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_remittance",
                schema: "finance",
                table: "cash_remittances");

            migrationBuilder.DropColumn(
                name: "DiscountMinor",
                schema: "trips",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "DiscountMinor",
                schema: "finance",
                table: "cash_settlement_lines");

            migrationBuilder.DropColumn(
                name: "BonusMinor",
                schema: "finance",
                table: "cash_settlement_drafts");

            migrationBuilder.DropColumn(
                name: "DiscountMinor",
                schema: "finance",
                table: "cash_settlement_drafts");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trip_quote_amounts",
                schema: "trips",
                table: "trips",
                sql: "\"QuotedFareMinor\" >= 0 AND \"QuotedCommissionMinor\" BETWEEN 0 AND \"QuotedFareMinor\"");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_settlement_line",
                schema: "finance",
                table: "cash_settlement_lines",
                sql: " \"GrossMinor\">0 AND \"CommissionMinor\" BETWEEN 0 AND \"GrossMinor\" ");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_settlement_draft",
                schema: "finance",
                table: "cash_settlement_drafts",
                sql: "\"PolicyVersion\">0 AND \"PeriodFrom\"<\"PeriodTo\" AND \"PeriodTo\"<=\"CreatedAt\"\nAND \"GrossMinor\">0 AND \"CommissionMinor\" BETWEEN 0 AND \"GrossMinor\"\nAND \"NetMinor\"=\"GrossMinor\"-\"CommissionMinor\" AND \"TripCount\" BETWEEN 1 AND 10000");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_remittance",
                schema: "finance",
                table: "cash_remittances",
                sql: " \"AmountMinor\">=0 AND \"Method\" IN ('transfer','wallet','office') AND length(\"Reference\") BETWEEN 3 AND 60 AND \"RecordedBy\"<>\"CaptainId\" ");
        }

        // The same three guards as before, which now also compare the discount and the amount due.
        private static string Guards(string line, string totals, string due) => $"""
            CREATE OR REPLACE FUNCTION finance.guard_cash_settlement_line() RETURNS trigger LANGUAGE plpgsql AS $fn$
            BEGIN
                IF NOT EXISTS(SELECT 1 FROM finance.cash_settlement_drafts d
                    JOIN trips.trips t ON t."Id"=NEW."TripId"
                    WHERE d."Id"=NEW."SettlementId" AND d."CaptainId"=NEW."CaptainId"
                    AND t."CaptainId"=NEW."CaptainId" AND t."Status"='Completed'
                    AND t."PaymentMethodId"='8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid
                    AND t."CashConfirmedAt"=NEW."ConfirmedAt" AND t."FinalFareMinor"=NEW."GrossMinor"
                    AND t."FinalCommissionMinor"=NEW."CommissionMinor"{line}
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
            CREATE OR REPLACE FUNCTION finance.verify_cash_settlement_totals() RETURNS trigger LANGUAGE plpgsql AS $fn$
            DECLARE actual_count bigint; actual_gross numeric; actual_commission numeric; eligible_count bigint;
            BEGIN
                SELECT COUNT(*),COALESCE(SUM("GrossMinor"),0),COALESCE(SUM("CommissionMinor"),0)
                INTO actual_count,actual_gross,actual_commission
                FROM finance.cash_settlement_lines WHERE "SettlementId"=NEW."Id";
                SELECT COUNT(*) INTO eligible_count FROM trips.trips t WHERE t."CaptainId"=NEW."CaptainId"
                    AND t."Status"='Completed' AND t."PaymentMethodId"='8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid
                    AND t."CashConfirmedAt">=NEW."PeriodFrom" AND t."CashConfirmedAt"<NEW."PeriodTo";
                IF actual_count<>NEW."TripCount" OR actual_count<>eligible_count OR
                    actual_gross<>NEW."GrossMinor" OR actual_commission<>NEW."CommissionMinor"{totals}
                THEN RAISE EXCEPTION 'Settlement membership and totals must reconcile at commit' USING ERRCODE='23514';
                END IF;
                RETURN NULL;
            END;
            $fn$;
            CREATE OR REPLACE FUNCTION finance.guard_cash_remittance() RETURNS trigger LANGUAGE plpgsql AS $fn$
            BEGIN
                PERFORM pg_advisory_xact_lock(hashtextextended('finance:payables',0));
                IF NOT EXISTS(SELECT 1 FROM finance.cash_settlement_drafts d
                    JOIN identity.accounts a ON a."Id"=NEW."RecordedBy"
                    JOIN finance.cash_settlement_approval_decisions x ON x."SettlementId"=d."Id" AND x."Approved"
                    WHERE d."Id"=NEW."SettlementId" AND d."CaptainId"=NEW."CaptainId"
                    AND a."Role"='control' AND a."Status"='active'
                    AND NEW."AmountMinor"={due}AND NEW."RecordedAt">=x."DecidedAt")
                OR EXISTS(SELECT 1 FROM finance.cash_remittances r WHERE r."Method"=NEW."Method"
                    AND r."Reference"=NEW."Reference" AND r."CaptainId"<>NEW."CaptainId")
                THEN RAISE EXCEPTION 'Invalid cash remittance' USING ERRCODE='23514';
                END IF;
                RETURN NEW;
            END;
            $fn$;
            """;
    }
}
