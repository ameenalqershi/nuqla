using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Explicit activation only by the serial shared integration owner.
/// Isolated tests use their own schema; no production migration is generated here.</summary>
public static class PromotionConfiguration
{
    public static void Configure(ModelBuilder model, string schema = "promotions")
    {
        var p = model.Entity<VersionedPromotion>();
        p.ToTable("catalog", schema, t =>
        {
            t.HasCheckConstraint("ck_promotion_version", "\"Version\" >= 1");
            t.HasCheckConstraint("ck_promotion_window", "\"ValidTo\" > \"ValidFrom\"");
            t.HasCheckConstraint("ck_promotion_code_title", "length(trim(\"Code\")) > 0 AND length(trim(\"Title\")) > 0");
            t.HasCheckConstraint("ck_promotion_eligibility", "\"Eligibility\" IN ('All','FirstTrip')");
            t.HasCheckConstraint("ck_promotion_discount", "(\"Kind\" = 'Percentage' AND \"BasisPoints\" IS NOT NULL AND \"BasisPoints\" BETWEEN 1 AND 10000 AND \"FixedMinor\" IS NULL) OR (\"Kind\" = 'Fixed' AND \"BasisPoints\" IS NULL AND \"FixedMinor\" IS NOT NULL AND \"FixedMinor\" > 0)");
            t.HasCheckConstraint("ck_promotion_city", "\"CityId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
            t.HasCheckConstraint("ck_promotion_limits", "(\"MaximumMinor\" IS NULL OR \"MaximumMinor\" > 0) AND (\"TotalQuota\" IS NULL OR \"TotalQuota\" > 0) AND (\"PerActorQuota\" IS NULL OR \"PerActorQuota\" > 0)");
        });
        p.HasKey(x => x.Id);
        p.Property(x => x.Id).ValueGeneratedNever();
        p.Ignore(x => x.Terms);
        p.Property(x => x.Code).UseCollation("C").HasMaxLength(128).IsRequired();
        p.Property(x => x.Title).HasMaxLength(200).IsRequired();
        p.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        p.Property(x => x.Eligibility).HasConversion<string>().HasMaxLength(16);
        p.Property(x => x.Version).IsConcurrencyToken();
        p.HasIndex(x => x.Code).IsUnique();
        p.HasIndex(x => x.OwnerId);
        p.HasIndex(x => x.CityId);
        p.HasIndex(x => new { x.Enabled, x.ValidFrom, x.ValidTo });

        var r = model.Entity<CouponRedemption>();
        r.ToTable("redemptions", schema, t =>
        {
            t.HasCheckConstraint("ck_redemption_amount", "\"GrossFareMinor\" >= 0 AND \"DiscountMinor\" >= 0 AND \"DiscountMinor\" <= \"GrossFareMinor\"");
            t.HasCheckConstraint("ck_redemption_version", "\"PromotionVersion\" >= 1");
            t.HasCheckConstraint("ck_redemption_ids", "\"QuoteId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"BookingId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"RiderId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
        });
        r.HasKey(x => x.QuoteId);
        r.Property(x => x.QuoteId).ValueGeneratedNever();
        r.HasIndex(x => x.BookingId).IsUnique();
        r.HasIndex(x => x.RiderId).IsUnique().HasFilter("\"ClaimsFirstTrip\"");
        r.HasIndex(x => new { x.PromotionId, x.RiderId });
        r.HasOne<VersionedPromotion>().WithMany().HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.Restrict);

        var binding = model.Entity<QuotedCoupon>();
        binding.ToTable("quote_bindings", schema, t =>
        {
            t.HasCheckConstraint("ck_coupon_binding_ids", "\"QuoteId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"RiderId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
            t.HasCheckConstraint("ck_coupon_binding_amount", "\"GrossFareMinor\" >= 0 AND \"DiscountMinor\" >= 0 AND \"DiscountMinor\" <= \"GrossFareMinor\"");
            t.HasCheckConstraint("ck_coupon_binding_version", "\"PromotionVersion\" >= 1");
            t.HasCheckConstraint("ck_coupon_binding_code", "length(trim(\"Code\")) > 0");
        });
        binding.HasKey(x => x.QuoteId);
        binding.Property(x => x.QuoteId).ValueGeneratedNever();
        binding.Property(x => x.Code).UseCollation("C").HasMaxLength(128).IsRequired();
        binding.Ignore(x => x.NetFareMinor);
        binding.HasOne<VersionedPromotion>().WithMany().HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.Restrict);
        binding.HasIndex(x => x.ExpiresAt);

        var profiles = model.Entity<ReferralProfile>();
        profiles.ToTable("referral_profiles", schema, t =>
        {
            t.HasCheckConstraint("ck_referral_profile_code", "length(trim(\"Code\")) > 0");
            t.HasCheckConstraint("ck_referral_profile_url", "\"ShareUrl\" LIKE 'https://%'");
        });
        profiles.HasKey(x => x.OwnerId);
        profiles.Property(x => x.OwnerId).ValueGeneratedNever();
        profiles.Property(x => x.Code).UseCollation("C").HasMaxLength(128).IsRequired();
        profiles.Property(x => x.ShareUrl).HasMaxLength(2048).IsRequired();
        profiles.HasIndex(x => x.Code).IsUnique();

        var attribution = model.Entity<ReferralAttribution>();
        attribution.ToTable("referral_attributions", schema, t =>
        {
            t.HasCheckConstraint("ck_referral_distinct_accounts", "\"ReferrerId\" <> \"ReferredId\"");
            t.HasCheckConstraint("ck_referral_ids", "\"ReferrerId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"ReferredId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
        });
        attribution.HasKey(x => x.ReferredId);
        attribution.Property(x => x.ReferredId).ValueGeneratedNever();
        attribution.Property(x => x.ReferrerId);
        attribution.Property(x => x.AttributedAt);
        attribution.HasOne<ReferralProfile>().WithMany().HasForeignKey(x => x.ReferrerId).OnDelete(DeleteBehavior.Restrict);

        var campaign = model.Entity<IncentiveCampaign>();
        campaign.ToTable("incentive_campaigns", schema, t =>
        {
            t.HasCheckConstraint("ck_incentive_window", "\"ExpiresAt\" > \"StartsAt\"");
            t.HasCheckConstraint("ck_incentive_values", "\"Target\" > 0 AND \"RewardMinor\" > 0");
        });
        campaign.HasKey(x => x.Id);
        campaign.Property(x => x.Id).ValueGeneratedNever();
        campaign.Property(x => x.Title).HasMaxLength(200).IsRequired();
        campaign.Property(x => x.StartsAt);
        campaign.Property(x => x.ExpiresAt);
        campaign.Property(x => x.Target);
        campaign.Property(x => x.RewardMinor);

        var assignment = model.Entity<IncentiveAssignment>();
        assignment.ToTable("incentive_assignments", schema, t =>
            t.HasCheckConstraint("ck_incentive_captain", "\"CaptainId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
        assignment.HasKey(x => new { x.CampaignId, x.CaptainId });
        assignment.Property(x => x.Tier).HasMaxLength(128);
        assignment.HasOne<IncentiveCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        assignment.HasIndex(x => new { x.CaptainId, x.CampaignId });

        var settlement = model.Entity<IncentiveSettlement>();
        settlement.ToTable("incentive_settlements", schema, t =>
        {
            t.HasCheckConstraint("ck_incentive_settlement_amount", "\"AmountMinor\" > 0");
            t.HasCheckConstraint("ck_incentive_ledger_entry", "\"LedgerEntryId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
        });
        settlement.HasKey(x => new { x.CampaignId, x.CaptainId });
        settlement.HasIndex(x => x.LedgerEntryId).IsUnique();
        settlement.HasOne<IncentiveAssignment>().WithMany().HasForeignKey(x => new { x.CampaignId, x.CaptainId }).OnDelete(DeleteBehavior.Restrict);
    }
}
