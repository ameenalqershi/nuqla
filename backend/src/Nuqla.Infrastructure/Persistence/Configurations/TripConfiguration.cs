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
        var ratings=model.Entity<TripParticipantRating>();
        ratings.ToTable("participant_ratings","trips",t=>t.HasCheckConstraint("ck_participant_rating_shape","""
            "ActorRole" IN ('rider','captain') AND "ActorId"<>"RecipientId"
            AND "Score" BETWEEN 1 AND 5 AND "KeyHash" ~ '^[0-9a-f]{64}$'
            AND ("Comment" IS NULL OR length(btrim("Comment"))>0)
            """));
        ratings.HasKey(r=>r.Id);
        ratings.Property(r=>r.Id).ValueGeneratedNever();
        ratings.Property(r=>r.ActorRole).HasMaxLength(16);
        ratings.Property(r=>r.KeyHash).HasMaxLength(64);
        ratings.Property(r=>r.Comment).HasMaxLength(1000);
        ratings.HasIndex(r=>new{r.TripId,r.ActorId}).IsUnique();
        ratings.HasIndex(r=>new{r.ActorId,r.KeyHash}).IsUnique();
        ratings.HasIndex(r=>new{r.RecipientId,r.CreatedAt,r.Id});
        ratings.HasOne<TripLifecycle>().WithMany().HasForeignKey(r=>r.TripId).OnDelete(DeleteBehavior.Restrict);
        ratings.HasOne<UserAccount>().WithMany().HasForeignKey(r=>r.ActorId).OnDelete(DeleteBehavior.Restrict);
        ratings.HasOne<UserAccount>().WithMany().HasForeignKey(r=>r.RecipientId).OnDelete(DeleteBehavior.Restrict);
        var assignment=model.Entity<TripAssignmentPresentation>();
        assignment.ToTable("assignment_presentation","trips",t=>t.HasCheckConstraint("ck_trip_assignment_presentation",
            """
            "VehicleVersion">0 AND "VehicleDetailsVersion">0 AND "VehicleDetailsVersion"<="VehicleVersion"
            AND "Seats">0 AND length(btrim("Make"))>0 AND length(btrim("Model"))>0
            AND length(btrim("Color"))>0 AND length(btrim("Plate"))>0 AND length(btrim("CategoryName"))>0
            """));
        assignment.HasKey(x=>x.OfferId);assignment.Property(x=>x.OfferId).ValueGeneratedNever();
        assignment.HasIndex(x=>x.TripId);
        assignment.Property(x=>x.Make).HasMaxLength(100);assignment.Property(x=>x.Model).HasMaxLength(100);
        assignment.Property(x=>x.Color).HasMaxLength(64);assignment.Property(x=>x.Plate).HasMaxLength(64);
        assignment.HasOne<TripLifecycle>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        assignment.HasOne<Nuqla.Domain.Dispatch.DispatchOffer>().WithOne().HasForeignKey<TripAssignmentPresentation>(x=>x.OfferId).OnDelete(DeleteBehavior.Restrict);
        assignment.HasOne<Nuqla.Domain.Fleet.RegisteredVehicle>().WithMany().HasForeignKey(x=>x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        var release=model.Entity<TripAssignmentRelease>();
        release.ToTable("assignment_releases","trips",t=>t.HasCheckConstraint("ck_assignment_release_shape","""
            "ReleasedVersion" > 1 AND "PreviousCaptainId" <> "TargetCaptainId"
            AND "PreviousOfferId" <> "TargetOfferId" AND "AssignedAt" <= "ReleasedAt"
            AND "TargetExpiresAt" > "ReleasedAt" AND "PolicyVersion" > 0
            AND length(btrim("ReasonCode")) > 0
            """));
        release.HasKey(x=>x.PreviousOfferId);
        release.Property(x=>x.PreviousOfferId).ValueGeneratedNever();
        release.HasIndex(x=>new{x.TripId,x.ReleasedVersion}).IsUnique();
        release.HasIndex(x=>x.TargetOfferId).IsUnique();
        release.Property(x=>x.ReasonCode).HasMaxLength(128);
        release.Property(x=>x.Notes).HasMaxLength(500);
        release.HasOne<TripLifecycle>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        release.HasOne<TripAssignmentPresentation>().WithOne().HasForeignKey<TripAssignmentRelease>(x=>x.PreviousOfferId).OnDelete(DeleteBehavior.Restrict);
        release.HasOne<Nuqla.Domain.Dispatch.DispatchOffer>().WithOne().HasForeignKey<TripAssignmentRelease>(x=>x.TargetOfferId).OnDelete(DeleteBehavior.Restrict);
        release.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.OperatorId).OnDelete(DeleteBehavior.Restrict);
        var b = model.Entity<TripLifecycle>();
        b.ToTable("trips", "trips", t =>
        {
            t.HasCheckConstraint("ck_trip_versions", """
                "Version" > 0 AND "CategoryVersion" > 0 AND "TariffVersion" > 0 AND "Passengers" > 0
                """);
            t.HasCheckConstraint("ck_trip_quote_amounts", """
                "QuotedFareMinor" >= 0 AND "QuotedCommissionMinor" BETWEEN 0 AND "QuotedFareMinor"
                AND "DiscountMinor" BETWEEN 0 AND "QuotedFareMinor"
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
                AND ("StartedAt" IS NULL OR ("ArrivedAt" IS NOT NULL AND
                "StartedAt" BETWEEN "ArrivedAt" AND "UpdatedAt"))
                AND ("CompletedAt" IS NULL OR ("StartedAt" IS NOT NULL AND
                "CompletedAt" BETWEEN "StartedAt" AND "UpdatedAt"))
                """);
            // Only implemented lifecycle states can be persisted for now.
            t.HasCheckConstraint("ck_trip_assignment_state", """
                ("Status" = 'Searching' AND "CaptainId" IS NULL AND "OfferId" IS NULL
                 AND "AssignedAt" IS NULL AND "ArrivedAt" IS NULL AND "StartedAt" IS NULL)
                OR ("Status" IN ('Assigned','Arriving','Arrived','InProgress','Completed','NoShow') AND "CaptainId" IS NOT NULL
                 AND "CaptainId" <> "RiderId" AND "OfferId" IS NOT NULL AND "AssignedAt" IS NOT NULL
                 AND (("Status" IN ('Arrived','InProgress','Completed','NoShow') AND "ArrivedAt" IS NOT NULL)
                   OR ("Status" IN ('Assigned','Arriving') AND "ArrivedAt" IS NULL))
                 AND (("Status" IN ('InProgress','Completed') AND "StartedAt" IS NOT NULL)
                   OR ("Status" NOT IN ('InProgress','Completed') AND "StartedAt" IS NULL)))
                OR ("Status" = 'Cancelled' AND "StartedAt" IS NULL AND
                    (("CaptainId" IS NULL AND "OfferId" IS NULL AND "AssignedAt" IS NULL AND "ArrivedAt" IS NULL)
                    OR ("CaptainId" IS NOT NULL AND "CaptainId" <> "RiderId" AND "OfferId" IS NOT NULL AND "AssignedAt" IS NOT NULL)))
                """);
            t.HasCheckConstraint("ck_trip_reported_no_show", """
                ("Status" <> 'NoShow' AND "NoShowPolicyId" IS NULL AND "NoShowPolicyVersion" IS NULL
                    AND "NoShowWaitSeconds" IS NULL AND "NoShowRadiusMeters" IS NULL AND "NoShowObservedAt" IS NULL
                    AND "NoShowSequence" IS NULL AND "NoShowLatitude" IS NULL AND "NoShowLongitude" IS NULL AND "NoShowAccuracyMeters" IS NULL)
                OR ("Status" = 'NoShow' AND "NoShowPolicyId" IS NOT NULL AND "NoShowPolicyId" <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND "NoShowPolicyVersion" IS NOT NULL AND "NoShowPolicyVersion" > 0
                    AND "NoShowWaitSeconds" IS NOT NULL AND "NoShowWaitSeconds" BETWEEN 120 AND 1800
                    AND "NoShowRadiusMeters" IS NOT NULL AND "NoShowRadiusMeters" > 0 AND "NoShowRadiusMeters" <= 1000
                    AND "NoShowObservedAt" IS NOT NULL AND "NoShowObservedAt" BETWEEN "ArrivedAt" + ("NoShowWaitSeconds" * interval '1 second') AND "UpdatedAt"
                    AND "NoShowSequence" IS NOT NULL AND "NoShowSequence" >= 0
                    AND "NoShowLatitude" IS NOT NULL AND "NoShowLatitude" BETWEEN -90 AND 90
                    AND "NoShowLongitude" IS NOT NULL AND "NoShowLongitude" BETWEEN -180 AND 180
                    AND "NoShowAccuracyMeters" IS NOT NULL AND "NoShowAccuracyMeters" BETWEEN 0 AND "NoShowRadiusMeters"
                    AND "PaymentMethodId" = '8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid)
                """);
            t.HasCheckConstraint("ck_trip_cancellation", """
                ("Status" <> 'Cancelled' AND "CancellationQuoteId" IS NULL AND "CancellationReasonCode" IS NULL AND "CancelledAt" IS NULL)
                OR ("Status" = 'Cancelled' AND "CancellationQuoteId" IS NOT NULL
                    AND "CancellationReasonCode" IS NOT NULL AND length(btrim("CancellationReasonCode")) > 0
                    AND "CancelledAt" IS NOT NULL AND "CancelledAt" = "UpdatedAt"
                    AND "PaymentMethodId" = '8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid)
                """);
            t.HasCheckConstraint("ck_trip_completion", """
                ("Status" = 'Completed' AND "CompletedAt" IS NOT NULL AND "FareBasis" = 'Metered'
                 AND "CompletionEvidenceId" IS NOT NULL AND "CompletionPolicyId" IS NOT NULL
                 AND "ActualDistanceMeters" IS NOT NULL AND "ActualDistanceMeters" > 0
                 AND "ActualDurationSeconds" IS NOT NULL AND "ActualDurationSeconds" > 0
                 AND "ActualDurationSeconds" <= EXTRACT(EPOCH FROM ("CompletedAt" - "StartedAt"))
                 AND "FinalPeakApplies" IS NOT NULL
                 AND "FinalFareMinor" IS NOT NULL AND "FinalFareMinor" >= 0
                 AND "FinalCommissionMinor" IS NOT NULL
                 AND "FinalCommissionMinor" BETWEEN 0 AND "FinalFareMinor")
                OR ("Status" = 'Completed' AND "CompletedAt" IS NOT NULL AND "FareBasis" = 'Estimated'
                 AND "CompletionEvidenceId" IS NULL
                 AND "ActualDistanceMeters" IS NOT NULL AND "ActualDistanceMeters" >= 0
                 AND "ActualDurationSeconds" IS NOT NULL AND "ActualDurationSeconds" >= 0
                 AND "ActualDurationSeconds" <= EXTRACT(EPOCH FROM ("CompletedAt" - "StartedAt"))
                 AND "FinalPeakApplies" IS NULL
                 AND "FinalFareMinor" IS NOT NULL AND "FinalFareMinor" = "QuotedFareMinor"
                 AND "FinalCommissionMinor" IS NOT NULL AND "FinalCommissionMinor" = "QuotedCommissionMinor")
                OR ("Status" <> 'Completed' AND "CompletedAt" IS NULL AND "FareBasis" IS NULL
                 AND "CompletionEvidenceId" IS NULL AND "CompletionPolicyId" IS NULL
                 AND "ActualDistanceMeters" IS NULL AND "ActualDurationSeconds" IS NULL
                 AND "FinalPeakApplies" IS NULL AND "FinalFareMinor" IS NULL AND "FinalCommissionMinor" IS NULL)
                """);
            t.HasCheckConstraint("ck_trip_cash_confirmation", """
                ("CashConfirmedAt" IS NULL AND "CashConfirmationKeyHash" IS NULL AND "CashConfirmationRequestVersion" IS NULL)
                OR ("CashConfirmedAt" IS NOT NULL AND "CashConfirmationKeyHash" IS NOT NULL
                 AND "CashConfirmationKeyHash" ~ '^[0-9a-f]{64}$'
                 AND "CashConfirmationRequestVersion" IS NOT NULL AND "CashConfirmationRequestVersion" > 0
                 AND "CashConfirmationRequestVersion" < "Version"
                 AND "Status" = 'Completed' AND "CompletedAt" IS NOT NULL
                 AND "CashConfirmedAt" BETWEEN "CompletedAt" AND "UpdatedAt"
                 AND "PaymentMethodId" = '8434293b-ae71-4edc-b9fa-1b9348ae078e'::uuid)
                """);
        });
        b.Property(x => x.CashConfirmationKeyHash).HasMaxLength(64);
        b.HasIndex(x => new { x.CaptainId, x.CashConfirmationKeyHash }).IsUnique()
            .HasFilter("\"CashConfirmationKeyHash\" IS NOT NULL");
        b.HasIndex(x => x.CompletionEvidenceId).IsUnique();
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.FareBasis).HasConversion<string>().HasMaxLength(16);
        b.Ignore(x => x.Currency);
        b.Ignore(x => x.CanCancelBeforeStart);
        b.Ignore(x => x.AppliedDiscountMinor);
        b.Ignore(x => x.AmountDueMinor);
        b.Property(x=>x.CancellationReasonCode).HasMaxLength(128);
        b.HasIndex(x=>x.CancellationQuoteId).IsUnique();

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
        var cancellation=model.Entity<TripCancellationQuote>();
        cancellation.ToTable("cancellation_quotes","trips",t=>t.HasCheckConstraint("ck_cancellation_quote_shape","""
            "TripVersion" > 0 AND "PolicyVersion" > 0 AND "ExpiresAt" > "IssuedAt"
            AND "ActorRole" IN ('rider','captain','control') AND length(btrim("ReasonCode")) > 0
            """));
        cancellation.HasKey(x=>x.Id);
        cancellation.Property(x=>x.Id).ValueGeneratedNever();
        cancellation.Property(x=>x.ActorRole).HasMaxLength(16);
        cancellation.Property(x=>x.ReasonCode).HasMaxLength(128);
        cancellation.HasOne<TripLifecycle>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        cancellation.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.ActorId).OnDelete(DeleteBehavior.Restrict);
        cancellation.HasAlternateKey(x=>new{x.Id,x.TripId,x.ReasonCode});
        b.HasOne<TripCancellationQuote>().WithOne()
            .HasForeignKey<TripLifecycle>(x=>new{x.CancellationQuoteId,TripId=x.Id,ReasonCode=x.CancellationReasonCode})
            .HasPrincipalKey<TripCancellationQuote>(x=>new{x.Id,x.TripId,x.ReasonCode})
            .OnDelete(DeleteBehavior.Restrict);
        var meter=model.Entity<TripMeter>();
        meter.ToTable("trip_meters","trips",t=>t.HasCheckConstraint("ck_trip_meter_shape","""
            "TripVersion" > 0 AND "PolicyVersion" > 0 AND "LastSequence" >= 0
            AND "DistanceMillimeters" >= 0 AND "Samples" BETWEEN 1 AND 20000
            AND "PolicyHash" ~ '^[0-9a-f]{64}$'
            AND ("SealedAt" IS NULL OR (NOT "Invalidated" AND "Samples" >= 2 AND "DistanceMillimeters" >= 1000
                AND "LastRecordedAt" > "StartedAt" AND "SealedAt" >= "LastRecordedAt"))
            AND ("LastFixDigest" IS NULL OR "LastFixDigest" ~ '^[0-9a-f]{64}$' AND "SealedAt" IS NULL AND NOT "Invalidated")
            """));
        meter.HasKey(x=>x.TripId);
        meter.Property(x=>x.TripId).ValueGeneratedNever();
        meter.Property(x=>x.PolicyHash).HasMaxLength(64);meter.Property(x=>x.LastFixDigest).HasMaxLength(64);
        meter.HasIndex(x=>x.EvidenceId).IsUnique();
        meter.HasOne<TripLifecycle>().WithOne().HasForeignKey<TripMeter>(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        var code = model.Entity<TripStartChallenge>();
        code.ToTable("start_challenges", "trips", t =>
        {
            t.HasCheckConstraint("ck_trip_start_challenge", """
                "TripVersion" > 0 AND "AttemptLimit" BETWEEN 1 AND 10
                AND "FailedAttempts" BETWEEN 0 AND "AttemptLimit"
                AND octet_length("Nonce") = 32 AND "ExpiresAt" > "IssuedAt"
                AND ("ConsumedAt" IS NULL OR "ConsumedAt" >= "IssuedAt" AND "ConsumedAt" < "ExpiresAt")
                """);
        });
        code.HasKey(x => x.TripId);
        code.Property(x => x.TripId).ValueGeneratedNever();
        code.HasOne<TripLifecycle>().WithOne().HasForeignKey<TripStartChallenge>(x => x.TripId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
