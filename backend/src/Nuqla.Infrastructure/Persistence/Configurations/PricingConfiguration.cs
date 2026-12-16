using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Domain.Pricing;

namespace Nuqla.Infrastructure.Persistence.Configurations;

public sealed class FareTariffConfiguration : IEntityTypeConfiguration<FareTariff>
{
    public void Configure(EntityTypeBuilder<FareTariff> b)
    {
        b.ToTable("tariff_revisions", "pricing", t =>
        {
            t.HasCheckConstraint("ck_tariff_version", "\"Version\" > 0");
            t.HasCheckConstraint("ck_tariff_rates", "\"BaseFare\" >= 0 AND \"PerKilometer\" >= 0 AND \"PerMinute\" >= 0 AND \"MinimumFare\" >= 0 AND \"WaitingPerMinute\" >= 0");
            t.HasCheckConstraint("ck_tariff_bps", "\"PeakMultiplierBasisPoints\" BETWEEN 1 AND 100000 AND \"CommissionBasisPoints\" BETWEEN 0 AND 10000");
        });
        b.HasKey(x => new { x.Id, x.Version });
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Version).ValueGeneratedNever();
        b.HasIndex(x => new { x.ZoneId, x.CategoryId, x.EffectiveFrom });
    }
}

public sealed class FareQuoteConfiguration : IEntityTypeConfiguration<FareQuote>
{
    public void Configure(EntityTypeBuilder<FareQuote> b)
    {
        b.ToTable("fare_quotes", "pricing", t =>
        {
            t.HasCheckConstraint("ck_quote_amount", "\"AmountMinorUnits\" >= 0 AND \"CommissionMinorUnits\" BETWEEN 0 AND \"AmountMinorUnits\"");
            t.HasCheckConstraint("ck_quote_measurements", "\"Seats\" > 0 AND \"DistanceMeters\" >= 0 AND \"DurationSeconds\" >= 0");
            t.HasCheckConstraint("ck_quote_expiration", "\"ExpiresAt\" > \"IssuedAt\"");
            t.HasCheckConstraint("ck_quote_consumption", "(\"ConsumedBookingId\" IS NULL AND \"ConsumedAt\" IS NULL) OR (\"ConsumedBookingId\" IS NOT NULL AND \"ConsumedAt\" IS NOT NULL AND \"ConsumedAt\" >= \"IssuedAt\" AND \"ConsumedAt\" < \"ExpiresAt\")");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Ignore(x => x.Currency);
        b.Ignore(x => x.CaptainShareMinorUnits);
        b.HasOne<FareTariff>().WithMany().HasForeignKey(x => new { x.TariffId, x.TariffVersion }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.RiderId, x.Id });
        b.HasIndex(x => x.ExpiresAt);
        b.Property(x => x.ConsumedBookingId).IsConcurrencyToken();
        b.HasIndex(x => x.ConsumedBookingId).IsUnique().HasFilter("\"ConsumedBookingId\" IS NOT NULL");
        b.OwnsOne(x => x.RouteEvidence, evidence =>
        {
            evidence.ToTable("fare_quote_route_evidence", "pricing", t =>
            {
                t.HasCheckConstraint("ck_route_evidence_versions", "\"PickupZoneVersion\" > 0 AND \"DestinationZoneVersion\" > 0 AND \"CategoryVersion\" > 0");
                t.HasCheckConstraint("ck_route_evidence_policy", "\"PickupZoneId\" = \"DestinationZoneId\" AND \"PickupZoneVersion\" = \"DestinationZoneVersion\" AND \"PickupMultiplier\" = 10000 AND \"DestinationMultiplier\" = 10000");
                t.HasCheckConstraint("ck_route_evidence_points", "\"PickupLatitude\" BETWEEN -90 AND 90 AND \"DestinationLatitude\" BETWEEN -90 AND 90 AND \"PickupLongitude\" BETWEEN -180 AND 180 AND \"DestinationLongitude\" BETWEEN -180 AND 180");
            });
            evidence.Ignore(x => x.HasSupportedZonePolicy);
        });
    }
}

public sealed class FareQuotePresentationConfiguration : IEntityTypeConfiguration<FareQuotePresentation>
{
    public void Configure(EntityTypeBuilder<FareQuotePresentation> b)
    {
        b.ToTable("fare_quote_presentation","pricing",t=>t.HasCheckConstraint("ck_quote_presentation","""
            length(btrim("PickupLabel")) > 0 AND length(btrim("PickupAddress")) > 0
            AND length(btrim("DestinationLabel")) > 0 AND length(btrim("DestinationAddress")) > 0
            AND length(btrim("CategoryName")) > 0
            AND "PickupEtaMinSeconds" > 0 AND "PickupEtaMaxSeconds" >= "PickupEtaMinSeconds"
            """));
        b.HasKey(x=>x.QuoteId);b.Property(x=>x.QuoteId).ValueGeneratedNever();
        b.Property(x=>x.PickupLabel).HasMaxLength(500);
        b.Property(x=>x.PickupAddress).HasMaxLength(500);
        b.Property(x=>x.DestinationLabel).HasMaxLength(500);
        b.Property(x=>x.DestinationAddress).HasMaxLength(500);
        b.Property(x=>x.CategoryName).HasMaxLength(160);
        b.HasOne<FareQuote>().WithOne().HasForeignKey<FareQuotePresentation>(x=>x.QuoteId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
