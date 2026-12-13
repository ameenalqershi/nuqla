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
    }
}
