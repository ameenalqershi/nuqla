using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Opt-in serial integration mapping. Do not automatically discover this
/// configuration until the shared migration owner integrates its schema.</summary>
public static class TripConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var b = model.Entity<TripLifecycle>();
        b.ToTable("trips", "trips", t =>
        {
            t.HasCheckConstraint("ck_trip_versions", """
                "Version" > 0 AND "CategoryVersion" > 0 AND "TariffVersion" > 0 AND "Passengers" > 0
                """);
            t.HasCheckConstraint("ck_trip_quote_amounts", """
                "QuotedFareMinor" >= 0 AND "QuotedCommissionMinor" BETWEEN 0 AND "QuotedFareMinor"
                """);
            t.HasCheckConstraint("ck_trip_points", """
                "PickupLatitude" BETWEEN -90 AND 90 AND "DestinationLatitude" BETWEEN -90 AND 90
                AND "PickupLongitude" BETWEEN -180 AND 180 AND "DestinationLongitude" BETWEEN -180 AND 180
                AND ("PickupLatitude" <> "DestinationLatitude" OR "PickupLongitude" <> "DestinationLongitude")
                AND "PickupId" <> "DestinationId"
                """);
            t.HasCheckConstraint("ck_trip_time", """
                "UpdatedAt" >= "BookedAt" AND ("AssignedAt" IS NULL OR
                "AssignedAt" BETWEEN "BookedAt" AND "UpdatedAt")
                AND ("ArrivedAt" IS NULL OR ("AssignedAt" IS NOT NULL AND
                "ArrivedAt" BETWEEN "AssignedAt" AND "UpdatedAt"))
                """);
            // Only implemented lifecycle states can be persisted for now.
            t.HasCheckConstraint("ck_trip_assignment_state", """
                ("Status" = 'Searching' AND "CaptainId" IS NULL AND "OfferId" IS NULL
                 AND "AssignedAt" IS NULL AND "ArrivedAt" IS NULL)
                OR ("Status" IN ('Assigned','Arriving','Arrived') AND "CaptainId" IS NOT NULL
                 AND "CaptainId" <> "RiderId" AND "OfferId" IS NOT NULL AND "AssignedAt" IS NOT NULL
                 AND (("Status" = 'Arrived' AND "ArrivedAt" IS NOT NULL)
                   OR ("Status" <> 'Arrived' AND "ArrivedAt" IS NULL)))
                """);
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        b.Ignore(x => x.Currency);
        b.Ignore(x => x.PickupPoint);
        b.Ignore(x => x.DestinationPoint);
        b.HasIndex(x => x.QuoteId).IsUnique();
        b.HasIndex(x => x.OfferId).IsUnique().HasFilter("\"OfferId\" IS NOT NULL");
        b.HasIndex(x => x.CaptainId).IsUnique().HasFilter(
            "\"CaptainId\" IS NOT NULL AND \"Status\" IN ('Assigned','Arriving','Arrived','InProgress')");
        b.HasIndex(x => new { x.Status, x.Id });
        b.HasIndex(x => new { x.RiderId, x.Id });
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FareQuote>().WithMany()
            .HasForeignKey(x => new { x.QuoteId, x.RiderId, x.QuotedFareMinor })
            .HasPrincipalKey(q => new { q.Id, q.RiderId, q.AmountMinorUnits })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
