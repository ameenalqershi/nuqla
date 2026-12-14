using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nuqla.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromotionStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "promotions");

            migrationBuilder.CreateTable(
                name: "catalog",
                schema: "promotions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ValidFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Eligibility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    BasisPoints = table.Column<int>(type: "integer", nullable: true),
                    FixedMinor = table.Column<long>(type: "bigint", nullable: true),
                    MaximumMinor = table.Column<long>(type: "bigint", nullable: true),
                    TotalQuota = table.Column<int>(type: "integer", nullable: true),
                    PerActorQuota = table.Column<int>(type: "integer", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog", x => x.Id);
                    table.CheckConstraint("ck_promotion_code_title", "length(trim(\"Code\")) > 0 AND length(trim(\"Title\")) > 0");
                    table.CheckConstraint("ck_promotion_discount", "(\"Kind\" = 'Percentage' AND \"BasisPoints\" IS NOT NULL AND \"BasisPoints\" BETWEEN 1 AND 10000 AND \"FixedMinor\" IS NULL) OR (\"Kind\" = 'Fixed' AND \"BasisPoints\" IS NULL AND \"FixedMinor\" IS NOT NULL AND \"FixedMinor\" > 0)");
                    table.CheckConstraint("ck_promotion_eligibility", "\"Eligibility\" IN ('All','FirstTrip')");
                    table.CheckConstraint("ck_promotion_limits", "(\"MaximumMinor\" IS NULL OR \"MaximumMinor\" > 0) AND (\"TotalQuota\" IS NULL OR \"TotalQuota\" > 0) AND (\"PerActorQuota\" IS NULL OR \"PerActorQuota\" > 0)");
                    table.CheckConstraint("ck_promotion_version", "\"Version\" >= 1");
                    table.CheckConstraint("ck_promotion_window", "\"ValidTo\" > \"ValidFrom\"");
                });

            migrationBuilder.CreateTable(
                name: "incentive_campaigns",
                schema: "promotions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Target = table.Column<int>(type: "integer", nullable: false),
                    RewardMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incentive_campaigns", x => x.Id);
                    table.CheckConstraint("ck_incentive_values", "\"Target\" > 0 AND \"RewardMinor\" > 0");
                    table.CheckConstraint("ck_incentive_window", "\"ExpiresAt\" > \"StartsAt\"");
                });

            migrationBuilder.CreateTable(
                name: "referral_profiles",
                schema: "promotions",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    ShareUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_referral_profiles", x => x.OwnerId);
                    table.CheckConstraint("ck_referral_profile_code", "length(trim(\"Code\")) > 0");
                    table.CheckConstraint("ck_referral_profile_url", "\"ShareUrl\" LIKE 'https://%'");
                });

            migrationBuilder.CreateTable(
                name: "quote_bindings",
                schema: "promotions",
                columns: table => new
                {
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PromotionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PromotionVersion = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrossFareMinor = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quote_bindings", x => x.QuoteId);
                    table.CheckConstraint("ck_coupon_binding_amount", "\"GrossFareMinor\" >= 0 AND \"DiscountMinor\" >= 0 AND \"DiscountMinor\" <= \"GrossFareMinor\"");
                    table.CheckConstraint("ck_coupon_binding_code", "length(trim(\"Code\")) > 0");
                    table.CheckConstraint("ck_coupon_binding_ids", "\"QuoteId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"RiderId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_coupon_binding_version", "\"PromotionVersion\" >= 1");
                    table.ForeignKey(
                        name: "FK_quote_bindings_catalog_PromotionId",
                        column: x => x.PromotionId,
                        principalSchema: "promotions",
                        principalTable: "catalog",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "redemptions",
                schema: "promotions",
                columns: table => new
                {
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PromotionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PromotionVersion = table.Column<long>(type: "bigint", nullable: false),
                    RiderId = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrossFareMinor = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    ClaimsFirstTrip = table.Column<bool>(type: "boolean", nullable: false),
                    RedeemedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_redemptions", x => x.QuoteId);
                    table.CheckConstraint("ck_redemption_amount", "\"GrossFareMinor\" >= 0 AND \"DiscountMinor\" >= 0 AND \"DiscountMinor\" <= \"GrossFareMinor\"");
                    table.CheckConstraint("ck_redemption_ids", "\"QuoteId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"BookingId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"RiderId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_redemption_version", "\"PromotionVersion\" >= 1");
                    table.ForeignKey(
                        name: "FK_redemptions_catalog_PromotionId",
                        column: x => x.PromotionId,
                        principalSchema: "promotions",
                        principalTable: "catalog",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incentive_assignments",
                schema: "promotions",
                columns: table => new
                {
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tier = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incentive_assignments", x => new { x.CampaignId, x.CaptainId });
                    table.CheckConstraint("ck_incentive_captain", "\"CaptainId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_incentive_assignments_incentive_campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalSchema: "promotions",
                        principalTable: "incentive_campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "referral_attributions",
                schema: "promotions",
                columns: table => new
                {
                    ReferredId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReferrerId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttributedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_referral_attributions", x => x.ReferredId);
                    table.CheckConstraint("ck_referral_distinct_accounts", "\"ReferrerId\" <> \"ReferredId\"");
                    table.CheckConstraint("ck_referral_ids", "\"ReferrerId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"ReferredId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_referral_attributions_referral_profiles_ReferrerId",
                        column: x => x.ReferrerId,
                        principalSchema: "promotions",
                        principalTable: "referral_profiles",
                        principalColumn: "OwnerId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incentive_settlements",
                schema: "promotions",
                columns: table => new
                {
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaptainId = table.Column<Guid>(type: "uuid", nullable: false),
                    LedgerEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    SettledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incentive_settlements", x => new { x.CampaignId, x.CaptainId });
                    table.CheckConstraint("ck_incentive_ledger_entry", "\"LedgerEntryId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_incentive_settlement_amount", "\"AmountMinor\" > 0");
                    table.ForeignKey(
                        name: "FK_incentive_settlements_incentive_assignments_CampaignId_Capt~",
                        columns: x => new { x.CampaignId, x.CaptainId },
                        principalSchema: "promotions",
                        principalTable: "incentive_assignments",
                        principalColumns: new[] { "CampaignId", "CaptainId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_catalog_Code",
                schema: "promotions",
                table: "catalog",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_Enabled_ValidFrom_ValidTo",
                schema: "promotions",
                table: "catalog",
                columns: new[] { "Enabled", "ValidFrom", "ValidTo" });

            migrationBuilder.CreateIndex(
                name: "IX_incentive_assignments_CaptainId_CampaignId",
                schema: "promotions",
                table: "incentive_assignments",
                columns: new[] { "CaptainId", "CampaignId" });

            migrationBuilder.CreateIndex(
                name: "IX_incentive_settlements_LedgerEntryId",
                schema: "promotions",
                table: "incentive_settlements",
                column: "LedgerEntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_quote_bindings_ExpiresAt",
                schema: "promotions",
                table: "quote_bindings",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_quote_bindings_PromotionId",
                schema: "promotions",
                table: "quote_bindings",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_redemptions_BookingId",
                schema: "promotions",
                table: "redemptions",
                column: "BookingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_redemptions_PromotionId_RiderId",
                schema: "promotions",
                table: "redemptions",
                columns: new[] { "PromotionId", "RiderId" });

            migrationBuilder.CreateIndex(
                name: "IX_redemptions_RiderId",
                schema: "promotions",
                table: "redemptions",
                column: "RiderId",
                unique: true,
                filter: "\"ClaimsFirstTrip\"");

            migrationBuilder.CreateIndex(
                name: "IX_referral_attributions_ReferrerId",
                schema: "promotions",
                table: "referral_attributions",
                column: "ReferrerId");

            migrationBuilder.CreateIndex(
                name: "IX_referral_profiles_Code",
                schema: "promotions",
                table: "referral_profiles",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incentive_settlements",
                schema: "promotions");

            migrationBuilder.DropTable(
                name: "quote_bindings",
                schema: "promotions");

            migrationBuilder.DropTable(
                name: "redemptions",
                schema: "promotions");

            migrationBuilder.DropTable(
                name: "referral_attributions",
                schema: "promotions");

            migrationBuilder.DropTable(
                name: "incentive_assignments",
                schema: "promotions");

            migrationBuilder.DropTable(
                name: "catalog",
                schema: "promotions");

            migrationBuilder.DropTable(
                name: "referral_profiles",
                schema: "promotions");

            migrationBuilder.DropTable(
                name: "incentive_campaigns",
                schema: "promotions");
        }
    }
}
