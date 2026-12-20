using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Payments;

namespace Nuqla.Domain.Trips;

public enum TripLifecycleStatus { Searching, Assigned, Arriving, Arrived, InProgress, Completed, Cancelled, NoShow }

/// <summary>Persistable trip aggregate. The caller must consume the owned quote
/// and stage this record in the same transaction. This is not booking authority:
/// payment, coupon, live actor, offer and fleet evidence must be verified by the
/// respective application participants. Quote amounts are estimates, not settlement.</summary>
public sealed class TripLifecycle
{
    private TripLifecycle() { }
    public Guid Id { get; private set; }
    public Guid RiderId { get; private set; }
    public Guid QuoteId { get; private set; }
    public Guid PaymentMethodId { get; private set; }
    public Guid PickupId { get; private set; }
    public Guid DestinationId { get; private set; }
    public double PickupLatitude { get; private set; }
    public double PickupLongitude { get; private set; }
    public double DestinationLatitude { get; private set; }
    public double DestinationLongitude { get; private set; }
    public Guid ZoneId { get; private set; }
    public Guid CategoryId { get; private set; }
    public long CategoryVersion { get; private set; }
    public int Passengers { get; private set; }
    public Guid TariffId { get; private set; }
    public long TariffVersion { get; private set; }
    public long QuotedFareMinor { get; private set; }
    public long QuotedCommissionMinor { get; private set; }
    /// <summary>The coupon discount promised when the trip was booked. The company bears it,
    /// so the fare and the commission stay whole and only what the rider pays goes down.</summary>
    public long DiscountMinor { get; private set; }
    public string Currency => FareTariff.Currency;
    public DateTimeOffset BookedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public TripLifecycleStatus Status { get; private set; }
    public long Version { get; private set; }
    public Guid? CaptainId { get; private set; }
    public Guid? OfferId { get; private set; }
    public DateTimeOffset? AssignedAt { get; private set; }
    public DateTimeOffset? ArrivedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public Guid? CompletionEvidenceId { get; private set; }
    public Guid? CompletionPolicyId { get; private set; }
    public long? ActualDistanceMeters { get; private set; }
    public int? ActualDurationSeconds { get; private set; }
    public bool? FinalPeakApplies { get; private set; }
    public long? FinalFareMinor { get; private set; }
    public long? FinalCommissionMinor { get; private set; }
    /// <summary>Set at completion: metered, or the booked estimate when the meter could not be trusted.</summary>
    public TripFareBasis? FareBasis { get; private set; }
    public DateTimeOffset? CashConfirmedAt { get; private set; }
    public string? CashConfirmationKeyHash { get; private set; }
    public long? CashConfirmationRequestVersion { get; private set; }
    public Guid? CancellationQuoteId { get; private set; }
    public string? CancellationReasonCode { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public Guid? NoShowPolicyId { get; private set; }
    public long? NoShowPolicyVersion { get; private set; }
    public int? NoShowWaitSeconds { get; private set; }
    public double? NoShowRadiusMeters { get; private set; }
    public DateTimeOffset? NoShowObservedAt { get; private set; }
    public long? NoShowSequence { get; private set; }
    public double? NoShowLatitude { get; private set; }
    public double? NoShowLongitude { get; private set; }
    public double? NoShowAccuracyMeters { get; private set; }
    public bool CanCancelBeforeStart => PaymentMethodId == InitialCashPolicy.MethodId &&
        Status is TripLifecycleStatus.Searching or TripLifecycleStatus.Assigned or
            TripLifecycleStatus.Arriving or TripLifecycleStatus.Arrived;




    /// <summary>A shorter trip can cost less than the promised discount; nobody pays a negative fare.</summary>
    public long AppliedDiscountMinor => FinalFareMinor is { } fare ? Math.Min(DiscountMinor, fare) : DiscountMinor;
    public long? AmountDueMinor => FinalFareMinor - AppliedDiscountMinor;
    public GeoCoordinate PickupPoint => new(PickupLatitude, PickupLongitude);
    public GeoCoordinate DestinationPoint => new(DestinationLatitude, DestinationLongitude);

    public static TripLifecycle CreateSearching(Guid id, Guid riderId, Guid paymentMethodId, FareQuote quote,
        long discountMinor = 0)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (id == Guid.Empty || riderId == Guid.Empty || paymentMethodId == Guid.Empty ||
            quote.Id == Guid.Empty || quote.RiderId != riderId || quote.ConsumedBookingId != id ||
            quote.ConsumedAt is not { } booked || booked < quote.IssuedAt || booked >= quote.ExpiresAt ||
            quote.RouteEvidence is not { } route || !route.HasSupportedZonePolicy ||
            route.PickupZoneId != quote.ZoneId || route.CalculatedAt > booked ||
            quote.PickupId == quote.DestinationId || quote.Seats < 1 || quote.DistanceMeters < 1 ||
            quote.DurationSeconds < 1 || quote.AmountMinorUnits < 0 ||
            quote.CommissionMinorUnits < 0 || quote.CommissionMinorUnits > quote.AmountMinorUnits ||
            discountMinor < 0 || discountMinor > quote.AmountMinorUnits)
            throw new InvalidOperationException("A consumed, verified, owned quote for this trip is required.");
        var pickup = new GeoCoordinate(route.PickupLatitude, route.PickupLongitude);
        var destination = new GeoCoordinate(route.DestinationLatitude, route.DestinationLongitude);
        if (pickup == destination) throw new InvalidOperationException("Distinct canonical endpoints are required.");
        return new TripLifecycle
        {
            Id = id, RiderId = riderId, QuoteId = quote.Id, PaymentMethodId = paymentMethodId,
            PickupId = quote.PickupId, DestinationId = quote.DestinationId,
            PickupLatitude = pickup.Latitude, PickupLongitude = pickup.Longitude,
            DestinationLatitude = destination.Latitude, DestinationLongitude = destination.Longitude,
            ZoneId = quote.ZoneId, CategoryId = quote.CategoryId, CategoryVersion = route.CategoryVersion,
            Passengers = quote.Seats, TariffId = quote.TariffId, TariffVersion = quote.TariffVersion,
            QuotedFareMinor = quote.AmountMinorUnits, QuotedCommissionMinor = quote.CommissionMinorUnits,
            DiscountMinor = discountMinor,
            BookedAt = Persisted(booked), UpdatedAt = Persisted(booked),
            Status = TripLifecycleStatus.Searching, Version = 1
        };
    }

    /// <summary>Only DSP's verified caller-owned transaction may stage this change.
    /// The domain checks the trip revision/state; persisted offer and fleet proofs
    /// are independent prerequisites, not implied by these identifiers.</summary>
    public void Assign(long expectedVersion, Guid captainId, Guid offerId, DateTimeOffset at)
    {
        if (Status != TripLifecycleStatus.Searching || CaptainId is not null ||
            captainId == Guid.Empty || captainId == RiderId || offerId == Guid.Empty)
            throw new InvalidOperationException("Trip is not dispatchable.");
        var (version, timestamp) = Next(expectedVersion, at);
        CaptainId = captainId; OfferId = offerId; AssignedAt = timestamp;
        Apply(TripLifecycleStatus.Assigned, version, timestamp);
    }

    /// <summary>Only a verified release transaction may return a pre-arrival
    /// cash assignment to dispatch. Accepted offer/snapshot history lives separately.</summary>
    public void ReleaseForReassignment(long expectedVersion,Guid oldCaptain,Guid oldOffer,DateTimeOffset at)
    {
        RequireCaptain(oldCaptain);
        if(PaymentMethodId!=InitialCashPolicy.MethodId||OfferId!=oldOffer||
            Status is not (TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving)||
            ArrivedAt!=null||StartedAt!=null||AssignedAt==null)
            throw new InvalidOperationException("Only a pre-arrival cash assignment can be released.");
        var (version,timestamp)=Next(expectedVersion,at);
        CaptainId=null;OfferId=null;AssignedAt=null;
        Apply(TripLifecycleStatus.Searching,version,timestamp);
    }

    public void MarkArriving(long expectedVersion, Guid captainId, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        if (Status != TripLifecycleStatus.Assigned)
            throw new InvalidOperationException("Trip must be assigned.");
        var (version, timestamp) = Next(expectedVersion, at);
        Apply(TripLifecycleStatus.Arriving, version, timestamp);
    }

    public void MarkArrived(long expectedVersion, Guid captainId, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        if (Status is not (TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving))
            throw new InvalidOperationException("Trip is not awaiting pickup.");
        var (version, timestamp) = Next(expectedVersion, at);
        ArrivedAt = timestamp;
        Apply(TripLifecycleStatus.Arrived, version, timestamp);
    }

    /// <summary>Caller must verify and consume the current start-code challenge
    /// in the same transaction. Domain transition alone is not authorization.</summary>
    public void MarkStarted(long expectedVersion, Guid captainId, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        if (Status != TripLifecycleStatus.Arrived || ArrivedAt is null)
            throw new InvalidOperationException("Trip must be at pickup.");
        var (version, timestamp) = Next(expectedVersion, at);
        StartedAt = timestamp;
        Apply(TripLifecycleStatus.InProgress, version, timestamp);
    }

    /// <summary>Only an approved server-side metered policy, with verified
    /// actual measurements and the booked tariff revision. No payment posting,
    /// wait surcharge, coupon or fixed-fare assumption is made here.</summary>
    public void MarkCompleted(long expectedVersion, Guid captainId,
        MeteredCompletionEvidence evidence, FareTariff tariff, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(tariff);
        if (Status != TripLifecycleStatus.InProgress || StartedAt is not { } started ||
            evidence.TripId != Id || evidence.TripVersion != Version ||
            evidence.EvidenceId == Guid.Empty || evidence.PolicyId == Guid.Empty ||
            evidence.DistanceMeters <= 0 || evidence.DurationSeconds <= 0 ||
            evidence.MeasuredThrough <= started || evidence.MeasuredThrough > at ||
            TimeSpan.FromSeconds(evidence.DurationSeconds) > evidence.MeasuredThrough - started ||
            tariff.Id != TariffId || tariff.Version != TariffVersion ||
            tariff.ZoneId != ZoneId || tariff.CategoryId != CategoryId)
            throw new InvalidOperationException("Verified completion evidence and booked tariff required.");
        var (version, timestamp) = Next(expectedVersion, at);
        // Reuse the existing exact minor-unit fare arithmetic for this explicit
        // policy, not the estimated amount. This transient calculation is not
        // a new quote and is never persisted or offered to the rider.
        var measured = FareCalculator.Issue(RiderId, PickupId, DestinationId,
            ZoneId, CategoryId, Passengers, evidence.DistanceMeters,
            evidence.DurationSeconds, evidence.PeakApplies, tariff, BookedAt,
            TimeSpan.FromMinutes(1));
        CompletedAt = timestamp;
        CompletionEvidenceId = evidence.EvidenceId;
        CompletionPolicyId = evidence.PolicyId;
        ActualDistanceMeters = evidence.DistanceMeters;
        ActualDurationSeconds = evidence.DurationSeconds;
        FinalPeakApplies = evidence.PeakApplies;
        FinalFareMinor = measured.AmountMinorUnits;
        FinalCommissionMinor = measured.CommissionMinorUnits;
        FareBasis = TripFareBasis.Metered;
        Apply(TripLifecycleStatus.Completed, version, timestamp);
    }

    /// <summary>Completes at exactly the fare and commission quoted and booked, when the
    /// meter was invalidated or is unavailable. The assigned captain completes this way only
    /// after the server verified the destination; control staff (captainId null) only for a
    /// trip the server found stuck. Records the real elapsed time and the distance the meter
    /// did measure, never a client price.</summary>
    public void MarkCompletedAtEstimate(long expectedVersion, Guid? captainId,
        TripCompletionEvidence evidence, DateTimeOffset at)
    {
        if (captainId is { } captain) RequireCaptain(captain);
        ArgumentNullException.ThrowIfNull(evidence);
        if (Status != TripLifecycleStatus.InProgress || StartedAt is not { } started ||
            evidence.Basis != TripFareBasis.Estimated || evidence.MeasuredMeters < 0 ||
            QuotedFareMinor < 0 || QuotedCommissionMinor < 0 || QuotedCommissionMinor > QuotedFareMinor)
            throw new InvalidOperationException("An in-progress trip and estimated completion evidence required.");
        var (version, timestamp) = Next(expectedVersion, at);
        var seconds = Math.Floor((timestamp - started).TotalSeconds);
        if (seconds < 0 || seconds > int.MaxValue) throw new InvalidOperationException("Elapsed trip time invalid.");
        CompletedAt = timestamp;
        CompletionEvidenceId = null;
        CompletionPolicyId = evidence.PolicyId;
        ActualDistanceMeters = evidence.MeasuredMeters;
        ActualDurationSeconds = (int)seconds;
        FinalPeakApplies = null;
        FinalFareMinor = QuotedFareMinor;
        FinalCommissionMinor = QuotedCommissionMinor;
        FareBasis = TripFareBasis.Estimated;
        Apply(TripLifecycleStatus.Completed, version, timestamp);
    }

    public void ConfirmCash(long expectedVersion, Guid captainId, string keyHash, DateTimeOffset at)
    {
        RequireCaptain(captainId);
        if (Status != TripLifecycleStatus.Completed || PaymentMethodId != InitialCashPolicy.MethodId ||
            FinalFareMinor is null || CashConfirmedAt is not null ||
            keyHash.Length != 64 || keyHash.Any(c => c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            throw new InvalidOperationException("Completed cash trip and unused confirmation required.");
        var (version, timestamp) = Next(expectedVersion, at);
        CashConfirmedAt = timestamp;
        CashConfirmationKeyHash = keyHash;
        CashConfirmationRequestVersion = expectedVersion;
        Apply(TripLifecycleStatus.Completed, version, timestamp);
    }

    public void CancelBeforeStart(long expectedVersion,TripCancellationQuote quote,Guid actor,string role,
        string reason,Guid policy,long policyVersion,DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if(!quote.Allows(this,actor,role,reason,policy,policyVersion,at) ||
            (role=="rider" && RiderId!=actor) || (role=="captain" && CaptainId!=actor))
            throw new InvalidOperationException("A current matching pre-start cancellation quote is required.");
        var (version,timestamp)=Next(expectedVersion,at);
        CancellationQuoteId=quote.Id;
        CancellationReasonCode=quote.ReasonCode;
        CancelledAt=timestamp;
        Apply(TripLifecycleStatus.Cancelled,version,timestamp);
    }

    /// <summary>Captain-reported nonattendance, not adjudicated rider fault.
    /// The transaction caller must also verify the live duty, zone and GPS freshness.</summary>
    public void ReportNoShow(long expectedVersion,Guid captainId,Guid policyId,long policyVersion,
        int waitSeconds,double radiusMeters,LocationObservation observation,DateTimeOffset at)
    {
        RequireCaptain(captainId);
        ArgumentNullException.ThrowIfNull(observation);
        if(!CanCancelBeforeStart||Status!=TripLifecycleStatus.Arrived||ArrivedAt is not {} arrived||
            policyId==Guid.Empty||policyVersion<1||waitSeconds is <120 or >1800||
            !double.IsFinite(radiusMeters)||radiusMeters is <=0 or >1000||
            observation.RecordedAt<arrived.AddSeconds(waitSeconds)||observation.RecordedAt>at||
            observation.Point.DistanceMetersTo(PickupPoint)+observation.AccuracyMeters>radiusMeters)
            throw new InvalidOperationException("Current pickup evidence after the configured waiting period required.");
        var (version,timestamp)=Next(expectedVersion,at);
        NoShowPolicyId=policyId;NoShowPolicyVersion=policyVersion;NoShowWaitSeconds=waitSeconds;
        NoShowRadiusMeters=radiusMeters;NoShowObservedAt=Persisted(observation.RecordedAt);
        NoShowSequence=observation.Sequence;NoShowLatitude=observation.Point.Latitude;
        NoShowLongitude=observation.Point.Longitude;NoShowAccuracyMeters=observation.AccuracyMeters;
        Apply(TripLifecycleStatus.NoShow,version,timestamp);
    }

    private void RequireCaptain(Guid captainId)
    {
        if (captainId == Guid.Empty || CaptainId != captainId)
            throw new InvalidOperationException("Only the assigned captain can advance pickup.");
    }

    private (long Version, DateTimeOffset At) Next(long expectedVersion, DateTimeOffset at)
    {
        if (expectedVersion != Version) throw new InvalidOperationException("Stale trip version.");
        at = Persisted(at);
        if (at < UpdatedAt) throw new InvalidOperationException("Trip time cannot regress.");
        return (checked(Version + 1), at);
    }

    private void Apply(TripLifecycleStatus status, long version, DateTimeOffset at)
    {
        Status = status; Version = version; UpdatedAt = at;
    }

    private static DateTimeOffset Persisted(DateTimeOffset at)
    {
        var ticks = at.UtcTicks;
        return new DateTimeOffset(ticks - ticks % 10, TimeSpan.Zero);
    }
}
