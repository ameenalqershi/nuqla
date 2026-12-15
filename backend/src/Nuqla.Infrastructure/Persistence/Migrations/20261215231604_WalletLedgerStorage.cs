using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WalletLedgerStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "wallet");

            migrationBuilder.CreateTable(
                name: "postings",
                schema: "wallet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromOwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    FromBucket = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ToOwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToBucket = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_postings", x => x.Id);
                    table.CheckConstraint("ck_wallet_amount", "\"AmountMinor\" > 0 AND \"ReferenceId\" <> '00000000-0000-0000-0000-000000000000'::uuid\nAND \"EvidenceId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_wallet_legs", "(\"Kind\" = 'Funding' AND \"FromOwnerId\" IS NULL AND \"FromBucket\" = 'Clearing' AND \"ToBucket\" = 'Available')\nOR (\"Kind\" = 'Transfer' AND \"FromOwnerId\" IS NOT NULL AND \"FromOwnerId\" <> \"ToOwnerId\"\n    AND \"FromBucket\" = 'Available' AND \"ToBucket\" = 'Available')\nOR (\"Kind\" = 'Hold' AND \"FromOwnerId\" IS NOT NULL AND \"FromOwnerId\" = \"ToOwnerId\"\n    AND \"FromBucket\" = 'Available' AND \"ToBucket\" = 'Held')\nOR (\"Kind\" = 'Release' AND \"FromOwnerId\" IS NOT NULL AND \"FromOwnerId\" = \"ToOwnerId\"\n    AND \"FromBucket\" = 'Held' AND \"ToBucket\" = 'Available')");
                    table.ForeignKey(
                        name: "FK_postings_accounts_FromOwnerId",
                        column: x => x.FromOwnerId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_postings_accounts_ToOwnerId",
                        column: x => x.ToOwnerId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_postings_EvidenceId",
                schema: "wallet",
                table: "postings",
                column: "EvidenceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_postings_FromOwnerId_FromBucket",
                schema: "wallet",
                table: "postings",
                columns: new[] { "FromOwnerId", "FromBucket" });

            migrationBuilder.CreateIndex(
                name: "IX_postings_Kind_ReferenceId",
                schema: "wallet",
                table: "postings",
                columns: new[] { "Kind", "ReferenceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_postings_ToOwnerId_ToBucket",
                schema: "wallet",
                table: "postings",
                columns: new[] { "ToOwnerId", "ToBucket" });

            // Serialize all insertions even from maintenance SQL. Require the
            // same isolation level as the application, and reject overdrafts
            // independently of client-side checks. Authority is still a
            // separate application boundary, not inferred from a valid row.
            migrationBuilder.Sql("""
                CREATE FUNCTION wallet.enforce_posting() RETURNS trigger LANGUAGE plpgsql AS $fn$
                DECLARE debit_balance numeric; credit_balance numeric;
                BEGIN
                    IF current_setting('transaction_isolation') <> 'read committed' THEN
                        RAISE EXCEPTION 'Wallet requires READ COMMITTED' USING ERRCODE = '23514';
                    END IF;
                    PERFORM pg_advisory_xact_lock(hashtextextended('wallet:ledger', 0));
                    IF NEW."Kind" = 'Release' AND NOT EXISTS (
                        SELECT 1 FROM wallet.postings p
                        WHERE p."Kind" = 'Hold' AND p."ReferenceId" = NEW."ReferenceId"
                          AND p."FromOwnerId" = NEW."FromOwnerId" AND p."AmountMinor" = NEW."AmountMinor"
                    ) THEN
                        RAISE EXCEPTION 'Unmatched wallet release' USING ERRCODE = '23514';
                    END IF;
                    IF NEW."FromOwnerId" IS NOT NULL THEN
                        SELECT COALESCE((SELECT SUM(p."AmountMinor") FROM wallet.postings p
                            WHERE p."ToOwnerId" = NEW."FromOwnerId" AND p."ToBucket" = NEW."FromBucket"),0)
                            - COALESCE((SELECT SUM(p."AmountMinor") FROM wallet.postings p
                            WHERE p."FromOwnerId" = NEW."FromOwnerId" AND p."FromBucket" = NEW."FromBucket"),0)
                            INTO debit_balance;
                        IF debit_balance < NEW."AmountMinor" THEN
                            RAISE EXCEPTION 'Insufficient wallet balance' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    SELECT COALESCE((SELECT SUM(p."AmountMinor") FROM wallet.postings p
                        WHERE p."ToOwnerId" = NEW."ToOwnerId" AND p."ToBucket" = NEW."ToBucket"),0)
                        - COALESCE((SELECT SUM(p."AmountMinor") FROM wallet.postings p
                        WHERE p."FromOwnerId" = NEW."ToOwnerId" AND p."FromBucket" = NEW."ToBucket"),0)
                        INTO credit_balance;
                    IF credit_balance + NEW."AmountMinor" > 9223372036854775807 THEN
                        RAISE EXCEPTION 'Wallet balance exceeds minor unit limit' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $fn$;
                CREATE TRIGGER enforce_posting BEFORE INSERT ON wallet.postings
                    FOR EACH ROW EXECUTE FUNCTION wallet.enforce_posting();
                CREATE FUNCTION wallet.reject_posting_change() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    RAISE EXCEPTION 'Wallet postings are append-only' USING ERRCODE = '23514';
                END;
                $fn$;
                CREATE TRIGGER reject_posting_change BEFORE UPDATE OR DELETE OR TRUNCATE ON wallet.postings
                    FOR EACH STATEMENT EXECUTE FUNCTION wallet.reject_posting_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM wallet.postings) THEN
                        RAISE EXCEPTION 'Cannot downgrade a populated wallet journal' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                """);
            migrationBuilder.DropTable(
                name: "postings",
                schema: "wallet");
            migrationBuilder.Sql("DROP FUNCTION wallet.enforce_posting(); DROP FUNCTION wallet.reject_posting_change();");
        }
    }
}
