using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ElectronicMoneyStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_wallet_legs",
                schema: "wallet",
                table: "postings");

            migrationBuilder.AlterColumn<Guid>(
                name: "ToOwnerId",
                schema: "wallet",
                table: "postings",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateTable(
                name: "auto_tips",
                schema: "payments",
                columns: table => new
                {
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    BasisPoints = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_auto_tips", x => x.RiderId);
                    table.CheckConstraint("ck_auto_tip", "\"BasisPoints\" IN (0,500,1000,2000,3000)");
                    table.ForeignKey(
                        name: "FK_auto_tips_accounts_RiderId",
                        column: x => x.RiderId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "payout_accounts",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Phone = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payout_accounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_payout_accounts_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "provider_records",
                schema: "payments",
                columns: table => new
                {
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    InternalMinor = table.Column<long>(type: "bigint", nullable: false),
                    ProviderMinor = table.Column<long>(type: "bigint", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_provider_records", x => x.OperationId);
                    table.CheckConstraint("ck_provider_record", "\"InternalMinor\" > 0 AND \"ProviderMinor\" >= 0 AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"ApprovedAt\" IS NULL OR \"InternalMinor\" = \"ProviderMinor\")");
                    table.ForeignKey(
                        name: "FK_provider_records_accounts_ApprovedBy",
                        column: x => x.ApprovedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "provider_switches",
                schema: "payments",
                columns: table => new
                {
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_provider_switches", x => x.ProviderId);
                });

            migrationBuilder.CreateTable(
                name: "refund_requests",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ToWallet = table.Column<bool>(type: "boolean", nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refund_requests", x => x.Id);
                    table.CheckConstraint("ck_refund_request", "\"AmountMinor\" > 0 AND \"UpdatedAt\" >= \"CreatedAt\" AND (\"DecidedBy\" IS NULL) = (\"Status\" = 'Pending') AND \"DecidedBy\" IS DISTINCT FROM \"RequestedBy\"");
                    table.ForeignKey(
                        name: "FK_refund_requests_accounts_DecidedBy",
                        column: x => x.DecidedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_refund_requests_accounts_RequestedBy",
                        column: x => x.RequestedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_refund_requests_accounts_RiderId",
                        column: x => x.RiderId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_refund_requests_operations_PaymentId",
                        column: x => x.PaymentId,
                        principalSchema: "payments",
                        principalTable: "operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_refund_requests_trips_TripId",
                        column: x => x.TripId,
                        principalSchema: "trips",
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "top_ups",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FailureCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_top_ups", x => x.Id);
                    table.CheckConstraint("ck_top_up", "\"AmountMinor\" > 0 AND \"UpdatedAt\" >= \"CreatedAt\" AND ((\"Status\" = 'Quoted' AND \"Version\" = 1) OR (\"Status\" = 'Pending' AND \"Version\" = 2)\nOR (\"Status\" IN ('Succeeded','Failed') AND \"Version\" = 3)) AND (\"FailureCode\" IS NOT NULL) = (\"Status\" = 'Failed')");
                    table.ForeignKey(
                        name: "FK_top_ups_accounts_RiderId",
                        column: x => x.RiderId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transfers",
                schema: "wallet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Notes = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transfers", x => x.Id);
                    table.CheckConstraint("ck_wallet_transfer", "\"AmountMinor\" > 0 AND \"SenderId\" <> \"RecipientId\"");
                    table.ForeignKey(
                        name: "FK_transfers_accounts_RecipientId",
                        column: x => x.RecipientId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transfers_accounts_SenderId",
                        column: x => x.SenderId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payouts",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaskedAccount = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payouts", x => x.Id);
                    table.CheckConstraint("ck_payout", "\"AmountMinor\" > 0 AND \"UpdatedAt\" >= \"CreatedAt\" AND (\"DecidedBy\" IS NULL) = (\"Status\" = 'Pending') AND \"DecidedBy\" IS DISTINCT FROM \"CaptainId\"\nAND (\"ReasonCode\" IS NOT NULL) = (\"Status\" IN ('Rejected','Failed'))");
                    table.ForeignKey(
                        name: "FK_payouts_accounts_CaptainId",
                        column: x => x.CaptainId,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payouts_accounts_DecidedBy",
                        column: x => x.DecidedBy,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payouts_payout_accounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "payments",
                        principalTable: "payout_accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_wallet_legs",
                schema: "wallet",
                table: "postings",
                sql: "(\"Kind\" IN ('Funding','Earning','Refund') AND \"FromOwnerId\" IS NULL AND \"ToOwnerId\" IS NOT NULL AND \"FromBucket\" = 'Clearing' AND \"ToBucket\" = 'Available')\nOR (\"Kind\" = 'Payment' AND \"FromOwnerId\" IS NOT NULL AND \"ToOwnerId\" IS NULL AND \"FromBucket\" = 'Available' AND \"ToBucket\" = 'Clearing')\nOR (\"Kind\" = 'Payout' AND \"FromOwnerId\" IS NOT NULL AND \"ToOwnerId\" IS NULL AND \"FromBucket\" = 'Held' AND \"ToBucket\" = 'Clearing')\nOR (\"Kind\" = 'Transfer' AND \"FromOwnerId\" IS NOT NULL AND \"ToOwnerId\" IS NOT NULL AND \"FromOwnerId\" <> \"ToOwnerId\"\n    AND \"FromBucket\" = 'Available' AND \"ToBucket\" = 'Available')\nOR (\"Kind\" = 'Hold' AND \"FromOwnerId\" IS NOT NULL AND \"ToOwnerId\" IS NOT NULL AND \"FromOwnerId\" = \"ToOwnerId\"\n    AND \"FromBucket\" = 'Available' AND \"ToBucket\" = 'Held')\nOR (\"Kind\" = 'Release' AND \"FromOwnerId\" IS NOT NULL AND \"ToOwnerId\" IS NOT NULL AND \"FromOwnerId\" = \"ToOwnerId\"\n    AND \"FromBucket\" = 'Held' AND \"ToBucket\" = 'Available')");

            migrationBuilder.CreateIndex(
                name: "IX_payout_accounts_CaptainId_ProviderId_Phone",
                schema: "payments",
                table: "payout_accounts",
                columns: new[] { "CaptainId", "ProviderId", "Phone" },
                unique: true,
                filter: "\"Phone\" <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_AccountId",
                schema: "payments",
                table: "payouts",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_CaptainId_CreatedAt",
                schema: "payments",
                table: "payouts",
                columns: new[] { "CaptainId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_payouts_DecidedBy",
                schema: "payments",
                table: "payouts",
                column: "DecidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_open",
                schema: "payments",
                table: "payouts",
                column: "CaptainId",
                unique: true,
                filter: "\"Status\" IN ('Pending','Processing')");

            migrationBuilder.CreateIndex(
                name: "IX_provider_records_ApprovedBy",
                schema: "payments",
                table: "provider_records",
                column: "ApprovedBy");

            migrationBuilder.CreateIndex(
                name: "IX_provider_records_ProviderId_Reference",
                schema: "payments",
                table: "provider_records",
                columns: new[] { "ProviderId", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_provider_records_RecordedAt",
                schema: "payments",
                table: "provider_records",
                column: "RecordedAt");

            migrationBuilder.CreateIndex(
                name: "IX_refund_requests_CreatedAt",
                schema: "payments",
                table: "refund_requests",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_refund_requests_DecidedBy",
                schema: "payments",
                table: "refund_requests",
                column: "DecidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_refund_requests_PaymentId",
                schema: "payments",
                table: "refund_requests",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_refund_requests_RequestedBy",
                schema: "payments",
                table: "refund_requests",
                column: "RequestedBy");

            migrationBuilder.CreateIndex(
                name: "IX_refund_requests_RiderId",
                schema: "payments",
                table: "refund_requests",
                column: "RiderId");

            migrationBuilder.CreateIndex(
                name: "IX_refund_requests_TripId",
                schema: "payments",
                table: "refund_requests",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_top_ups_pending",
                schema: "payments",
                table: "top_ups",
                column: "UpdatedAt",
                filter: "\"Status\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_top_ups_RiderId_CreatedAt",
                schema: "payments",
                table: "top_ups",
                columns: new[] { "RiderId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_transfers_RecipientId",
                schema: "wallet",
                table: "transfers",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_transfers_SenderId_CreatedAt",
                schema: "wallet",
                table: "transfers",
                columns: new[] { "SenderId", "CreatedAt" });
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION wallet.enforce_posting() RETURNS trigger LANGUAGE plpgsql AS $fn$
                DECLARE debit_balance numeric; credit_balance numeric;
                BEGIN
                    IF current_setting('transaction_isolation') <> 'read committed' THEN
                        RAISE EXCEPTION 'Wallet requires READ COMMITTED' USING ERRCODE = '23514';
                    END IF;
                    PERFORM pg_advisory_xact_lock(hashtextextended('wallet:ledger', 0));
                    IF NEW."Kind" IN ('Release','Payout') AND (EXISTS (
                        -- A hold ends once: the money either comes back or is paid out.
                        SELECT 1 FROM wallet.postings p WHERE p."Kind" IN ('Release','Payout') AND p."ReferenceId" = NEW."ReferenceId"
                    ) OR NOT EXISTS (
                        SELECT 1 FROM wallet.postings p
                        WHERE p."Kind" = 'Hold' AND p."ReferenceId" = NEW."ReferenceId"
                          AND p."FromOwnerId" = NEW."FromOwnerId" AND p."AmountMinor" = NEW."AmountMinor"
                    )) THEN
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
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $fn$ BEGIN
                    IF EXISTS (SELECT 1 FROM wallet.postings WHERE "Kind" NOT IN ('Funding','Transfer','Hold','Release')) THEN
                        RAISE EXCEPTION 'Cannot downgrade a wallet journal with electronic payments' USING ERRCODE = '23514';
                    END IF;
                END $fn$;
                CREATE OR REPLACE FUNCTION wallet.enforce_posting() RETURNS trigger LANGUAGE plpgsql AS $fn$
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
                """);
            migrationBuilder.DropTable(
                name: "auto_tips",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "payouts",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "provider_records",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "provider_switches",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "refund_requests",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "top_ups",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "transfers",
                schema: "wallet");

            migrationBuilder.DropTable(
                name: "payout_accounts",
                schema: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_wallet_legs",
                schema: "wallet",
                table: "postings");

            // No back-fill: it would touch the append-only journal, and the guard above leaves nothing to fill.
            migrationBuilder.Sql("""ALTER TABLE wallet.postings ALTER COLUMN "ToOwnerId" SET NOT NULL;""");

            migrationBuilder.AddCheckConstraint(
                name: "ck_wallet_legs",
                schema: "wallet",
                table: "postings",
                sql: "(\"Kind\" = 'Funding' AND \"FromOwnerId\" IS NULL AND \"FromBucket\" = 'Clearing' AND \"ToBucket\" = 'Available')\nOR (\"Kind\" = 'Transfer' AND \"FromOwnerId\" IS NOT NULL AND \"FromOwnerId\" <> \"ToOwnerId\"\n    AND \"FromBucket\" = 'Available' AND \"ToBucket\" = 'Available')\nOR (\"Kind\" = 'Hold' AND \"FromOwnerId\" IS NOT NULL AND \"FromOwnerId\" = \"ToOwnerId\"\n    AND \"FromBucket\" = 'Available' AND \"ToBucket\" = 'Held')\nOR (\"Kind\" = 'Release' AND \"FromOwnerId\" IS NOT NULL AND \"FromOwnerId\" = \"ToOwnerId\"\n    AND \"FromBucket\" = 'Held' AND \"ToBucket\" = 'Available')");
        }
    }
}
