using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Dispatch;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Opt-in mapping; the shared model and migration owner must explicitly
/// register it. Accepted offers are immutable history, unique per trip revision.
/// A later authorized reassignment requires a distinct trip revision.</summary>
public static class DispatchConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var b = model.Entity<DispatchOffer>();
        b.ToTable("offers", "dispatch", t =>
        {
            t.HasCheckConstraint("ck_offer_evidence", """
                "Id" <> '00000000-0000-0000-0000-000000000000' AND
                "TripId" <> '00000000-0000-0000-0000-000000000000' AND
                "RiderId" <> '00000000-0000-0000-0000-000000000000' AND
                "CaptainId" <> '00000000-0000-0000-0000-000000000000' AND
                "VehicleId" <> '00000000-0000-0000-0000-000000000000' AND
                "CategoryId" <> '00000000-0000-0000-0000-000000000000' AND
                "RiderId" <> "CaptainId" AND "TripVersion" > 0 AND
                "CategoryVersion" > 0 AND "DutyVersion" > 0 AND "Passengers" > 0
                """);
            t.HasCheckConstraint("ck_offer_point", """
                "PickupLatitude" BETWEEN -90 AND 90 AND "PickupLongitude" BETWEEN -180 AND 180
                """);
            t.HasCheckConstraint("ck_offer_deadline", """
                "ExpiresAt" > "IssuedAt" AND ("ResolvedAt" IS NULL OR "ResolvedAt" >= "IssuedAt")
                """);
            t.HasCheckConstraint("ck_offer_pickup_metrics","""
                ("PickupDistanceMeters" IS NULL AND "PickupEtaSeconds" IS NULL AND "PickupCalculatedAt" IS NULL)
                OR ("PickupDistanceMeters" IS NOT NULL AND "PickupDistanceMeters" > 0
                    AND "PickupEtaSeconds" IS NOT NULL AND "PickupEtaSeconds" > 0
                    AND "PickupCalculatedAt" IS NOT NULL AND "PickupCalculatedAt" <= "IssuedAt")
                """);
            t.HasCheckConstraint("ck_offer_state", """
                ("State" = 'Pending' AND "Version" = 1 AND "ResolvedAt" IS NULL AND "AssignedTripVersion" IS NULL)
                OR ("State" = 'Accepted' AND "Version" = 2 AND "ResolvedAt" IS NOT NULL AND
                    "ResolvedAt" < "ExpiresAt" AND "AssignedTripVersion" IS NOT NULL AND "AssignedTripVersion" > "TripVersion")
                OR ("State" IN ('Rejected','Superseded') AND "Version" = 2 AND "ResolvedAt" IS NOT NULL AND
                    "ResolvedAt" < "ExpiresAt" AND "AssignedTripVersion" IS NULL)
                OR ("State" = 'Expired' AND "Version" = 2 AND "ResolvedAt" IS NOT NULL AND
                    "ResolvedAt" >= "ExpiresAt" AND "AssignedTripVersion" IS NULL)
                """);
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Ignore(x => x.Pickup);
        b.HasIndex(x => new { x.TripId, x.TripVersion }).IsUnique()
            .HasFilter("\"State\" = 'Accepted'");
        b.HasIndex(x => new { x.TripId, x.TripVersion, x.CaptainId }).IsUnique()
            .HasFilter("\"State\" = 'Pending'");
        b.HasIndex(x => new { x.CaptainId, x.State, x.ExpiresAt });
        b.HasIndex(x => new { x.TripId, x.State });

        var rules = model.Entity<DispatchRuleSet>();
        rules.ToTable("rules", "dispatch", t =>
        {
            t.HasCheckConstraint("ck_rules_single", $"\"Id\" = '{DispatchRuleSet.SingleId}' AND \"Version\" > 1");
            t.HasCheckConstraint("ck_rules_limits", """
                "RadiusMeters" BETWEEN 500 AND 50000 AND "OfferTimeoutSeconds" BETWEEN 10 AND 120 AND "MaxAttempts" BETWEEN 2 AND 20
                """);
            t.HasCheckConstraint("ck_rules_weights", """
                "EtaWeight" >= 0 AND "DistanceWeight" >= 0 AND "RatingWeight" >= 0 AND "FairnessWeight" >= 0 AND
                "EtaWeight" + "DistanceWeight" + "RatingWeight" + "FairnessWeight" = 10000
                """);
        });
        rules.HasKey(x => x.Id);
        rules.Property(x => x.Id).ValueGeneratedNever();
        rules.Property(x => x.Version).IsConcurrencyToken();
        rules.Ignore(x => x.Values);
    }
}
