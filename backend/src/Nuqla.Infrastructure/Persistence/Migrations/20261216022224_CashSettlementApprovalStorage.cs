using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CashSettlementApprovalStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cash_settlement_approvals",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequesterId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestKeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CommandDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResourceVersion = table.Column<long>(type: "bigint", nullable: false),
                    CommissionMinor = table.Column<long>(type: "bigint", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyVersion = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_settlement_approvals", x => x.Id);
                    table.UniqueConstraint("AK_cash_settlement_approvals_Id_SettlementId", x => new { x.Id, x.SettlementId });
                    table.CheckConstraint("ck_cash_settlement_approval", "\"ResourceVersion\"=1 AND \"PolicyVersion\">0 AND \"CommissionMinor\">=0\nAND \"CreatedAt\"<\"ExpiresAt\" AND \"ExpiresAt\"-\"CreatedAt\"<=interval '7 days'\nAND \"CommandDigest\" ~ '^[0-9a-f]{64}$' AND \"RequestKeyHash\" ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "FK_cash_settlement_approvals_accounts_RequesterId",
                        column: x => x.RequesterId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cash_settlement_approvals_cash_settlement_drafts_Settlement~",
                        column: x => x.SettlementId,
                        principalSchema: "finance",
                        principalTable: "cash_settlement_drafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cash_settlement_approval_decisions",
                schema: "finance",
                columns: table => new
                {
                    ApprovalId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Approved = table.Column<bool>(type: "boolean", nullable: false),
                    DecisionKeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CommandDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_settlement_approval_decisions", x => x.ApprovalId);
                    table.CheckConstraint("ck_cash_settlement_decision", " \"CommandDigest\" ~ '^[0-9a-f]{64}$' AND \"DecisionKeyHash\" ~ '^[0-9a-f]{64}$' ");
                    table.ForeignKey(
                        name: "FK_cash_settlement_approval_decisions_accounts_ReviewerId",
                        column: x => x.ReviewerId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cash_settlement_approval_decisions_cash_settlement_approval~",
                        columns: x => new { x.ApprovalId, x.SettlementId },
                        principalSchema: "finance",
                        principalTable: "cash_settlement_approvals",
                        principalColumns: new[] { "Id", "SettlementId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cash_settlement_approval_decisions_ApprovalId_SettlementId",
                schema: "finance",
                table: "cash_settlement_approval_decisions",
                columns: new[] { "ApprovalId", "SettlementId" });

            migrationBuilder.CreateIndex(
                name: "IX_cash_settlement_approval_decisions_ReviewerId_DecisionKeyHa~",
                schema: "finance",
                table: "cash_settlement_approval_decisions",
                columns: new[] { "ReviewerId", "DecisionKeyHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cash_settlement_approval_decisions_SettlementId",
                schema: "finance",
                table: "cash_settlement_approval_decisions",
                column: "SettlementId",
                unique: true,
                filter: " \"Approved\" ");

            migrationBuilder.CreateIndex(
                name: "IX_cash_settlement_approvals_RequesterId_RequestKeyHash",
                schema: "finance",
                table: "cash_settlement_approvals",
                columns: new[] { "RequesterId", "RequestKeyHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cash_settlement_approvals_SettlementId",
                schema: "finance",
                table: "cash_settlement_approvals",
                column: "SettlementId");
            migrationBuilder.Sql("""
                CREATE FUNCTION finance.guard_cash_settlement_approval() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    PERFORM pg_advisory_xact_lock(hashtextextended('finance:payables',0));
                    IF NOT EXISTS(SELECT 1 FROM finance.cash_settlement_drafts d
                        JOIN identity.accounts a ON a."Id"=NEW."RequesterId"
                        WHERE d."Id"=NEW."SettlementId" AND a."Role"='control' AND a."Status"='active'
                        AND NEW."RequesterId"<>d."CaptainId" AND NEW."CreatedAt">=d."CreatedAt"
                        AND NEW."CommissionMinor"=d."CommissionMinor" AND NEW."PolicyId"=d."PolicyId"
                        AND NEW."PolicyVersion"=d."PolicyVersion")
                    OR EXISTS(SELECT 1 FROM finance.cash_settlement_approval_decisions d
                        WHERE d."SettlementId"=NEW."SettlementId" AND d."Approved")
                    OR EXISTS(SELECT 1 FROM finance.cash_settlement_approvals p
                        WHERE p."SettlementId"=NEW."SettlementId" AND p."ExpiresAt">NEW."CreatedAt"
                        AND NOT EXISTS(SELECT 1 FROM finance.cash_settlement_approval_decisions d WHERE d."ApprovalId"=p."Id"))
                    THEN RAISE EXCEPTION 'Invalid or overlapping cash approval proposal' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER guard_cash_settlement_approval BEFORE INSERT ON finance.cash_settlement_approvals
                    FOR EACH ROW EXECUTE FUNCTION finance.guard_cash_settlement_approval();
                CREATE FUNCTION finance.guard_cash_settlement_approval_decision() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    PERFORM pg_advisory_xact_lock(hashtextextended('finance:payables',0));
                    IF NOT EXISTS(SELECT 1 FROM finance.cash_settlement_approvals p
                        JOIN identity.accounts a ON a."Id"=NEW."ReviewerId"
                        WHERE p."Id"=NEW."ApprovalId" AND p."SettlementId"=NEW."SettlementId"
                        AND a."Role"='control' AND a."Status"='active'
                        AND p."RequesterId"<>NEW."ReviewerId" AND NEW."CommandDigest"=p."CommandDigest"
                        AND NEW."DecidedAt">=p."CreatedAt" AND NEW."DecidedAt"<p."ExpiresAt")
                    OR EXISTS(SELECT 1 FROM finance.cash_settlement_approval_decisions d
                        WHERE d."SettlementId"=NEW."SettlementId" AND d."Approved")
                    THEN RAISE EXCEPTION 'Invalid independent cash settlement decision' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER guard_cash_settlement_approval_decision BEFORE INSERT ON finance.cash_settlement_approval_decisions
                    FOR EACH ROW EXECUTE FUNCTION finance.guard_cash_settlement_approval_decision();
                CREATE TRIGGER protect_cash_settlement_approval BEFORE UPDATE OR DELETE OR TRUNCATE ON finance.cash_settlement_approvals
                    FOR EACH STATEMENT EXECUTE FUNCTION finance.protect_cash_settlement_draft();
                CREATE TRIGGER protect_cash_settlement_approval_decision BEFORE UPDATE OR DELETE OR TRUNCATE ON finance.cash_settlement_approval_decisions
                    FOR EACH STATEMENT EXECUTE FUNCTION finance.protect_cash_settlement_draft();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS(SELECT 1 FROM finance.cash_settlement_approvals) THEN
                        RAISE EXCEPTION 'Cannot downgrade recorded cash approvals' USING ERRCODE='23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "cash_settlement_approval_decisions",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "cash_settlement_approvals",
                schema: "finance");
            migrationBuilder.Sql("""
                DROP FUNCTION finance.guard_cash_settlement_approval_decision();
                DROP FUNCTION finance.guard_cash_settlement_approval();
                """);
        }
    }
}
