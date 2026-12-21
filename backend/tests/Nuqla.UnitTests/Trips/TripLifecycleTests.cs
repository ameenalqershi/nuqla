using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;

namespace Nuqla.UnitTests.Trips;

public sealed class TripLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026,12,14,1,0,0,TimeSpan.Zero);
    private static readonly Guid Rider = Guid.NewGuid(), TripId = Guid.NewGuid(),
        Payment = Guid.NewGuid(), Captain = Guid.NewGuid(), Offer = Guid.NewGuid();

    private static FareQuote Quote(bool verified = true, bool consumed = true)
    {
        var zone = Guid.NewGuid();
        var category = Guid.NewGuid();
        var tariff = new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,Now,true);
        var quote = FareCalculator.Issue(Rider,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,
            false,tariff,Now,TimeSpan.FromMinutes(5));
        if (verified) quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,2,15.35,44.2,15.4,44.3,Now));
        if (consumed) quote.MarkConsumed(TripId,Now.AddSeconds(1));
        return quote;
    }

    private static TripLifecycle Trip() => TripLifecycle.CreateSearching(TripId,Rider,Payment,Quote());

    [Fact]
    public void Booking_copies_only_consumed_server_quote_and_canonical_route()
    {
        var quote=Quote();
        var trip=TripLifecycle.CreateSearching(TripId,Rider,Payment,quote);
        Assert.Equal(quote.Id,trip.QuoteId);
        Assert.Equal(quote.AmountMinorUnits,trip.QuotedFareMinor);
        Assert.Equal(quote.CommissionMinorUnits,trip.QuotedCommissionMinor);
        Assert.Equal(quote.Seats,trip.Passengers);
        Assert.Equal(quote.CategoryId,trip.CategoryId);
        Assert.Equal(2,trip.CategoryVersion);
        Assert.Equal(new GeoCoordinate(15.35,44.2),trip.PickupPoint);
        Assert.Equal(new GeoCoordinate(15.4,44.3),trip.DestinationPoint);
        Assert.Equal(quote.ConsumedAt,trip.BookedAt);
        Assert.Equal(TripLifecycleStatus.Searching,trip.Status);
        Assert.Equal(1,trip.Version);
        Assert.Null(trip.CaptainId);
    }

    [Fact]
    public void Cannot_book_unconsumed_unverified_foreign_or_differently_consumed_quote()
    {
        Assert.Throws<InvalidOperationException>(()=>TripLifecycle.CreateSearching(TripId,Rider,Payment,Quote(consumed:false)));
        Assert.Throws<InvalidOperationException>(()=>TripLifecycle.CreateSearching(TripId,Rider,Payment,Quote(verified:false)));
        Assert.Throws<InvalidOperationException>(()=>TripLifecycle.CreateSearching(TripId,Guid.NewGuid(),Payment,Quote()));
        Assert.Throws<InvalidOperationException>(()=>TripLifecycle.CreateSearching(Guid.NewGuid(),Rider,Payment,Quote()));
    }

    [Fact]
    public void Assignment_and_arrival_advance_version_and_retain_actual_participants()
    {
        var trip=Trip();
        trip.Assign(1,Captain,Offer,Now.AddSeconds(2));
        Assert.Equal(Captain,trip.CaptainId);
        Assert.Equal(Offer,trip.OfferId);
        Assert.Equal(Now.AddSeconds(2),trip.AssignedAt);
        Assert.Equal(2,trip.Version);
        trip.MarkArriving(2,Captain,Now.AddSeconds(3));
        Assert.Equal(TripLifecycleStatus.Arriving,trip.Status);
        trip.MarkArrived(3,Captain,Now.AddSeconds(4));
        Assert.Equal(TripLifecycleStatus.Arrived,trip.Status);
        Assert.Equal(4,trip.Version);
        Assert.Equal(Now.AddSeconds(4),trip.ArrivedAt);
    }

    [Fact]
    public void Rejected_assignment_and_transition_leave_state_unchanged()
    {
        var trip=Trip();
        Assert.Throws<InvalidOperationException>(()=>trip.MarkArrived(1,Captain,Now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(()=>trip.Assign(2,Captain,Offer,Now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(()=>trip.Assign(1,Captain,Offer,Now));
        Assert.Equal(1,trip.Version);
        Assert.Null(trip.CaptainId);
        trip.Assign(1,Captain,Offer,Now.AddSeconds(2));
        Assert.Throws<InvalidOperationException>(()=>trip.Assign(2,Guid.NewGuid(),Guid.NewGuid(),Now.AddSeconds(3)));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkArrived(2,Guid.NewGuid(),Now.AddSeconds(3)));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkArrived(1,Captain,Now.AddSeconds(3)));
        Assert.Equal(2,trip.Version);
        Assert.Equal(TripLifecycleStatus.Assigned,trip.Status);
        Assert.Equal(Captain,trip.CaptainId);
        Assert.Null(trip.ArrivedAt);
    }

    [Fact]
    public void Start_requires_arrival_owner_current_version_and_monotonic_time()
    {
        var trip = Trip();
        trip.Assign(1, Captain, Offer, Now.AddSeconds(2));
        Assert.Throws<InvalidOperationException>(() => trip.MarkStarted(2, Captain, Now.AddSeconds(3)));
        trip.MarkArrived(2, Captain, Now.AddSeconds(4));
        Assert.Throws<InvalidOperationException>(() => trip.MarkStarted(3, Guid.NewGuid(), Now.AddSeconds(5)));
        Assert.Throws<InvalidOperationException>(() => trip.MarkStarted(2, Captain, Now.AddSeconds(5)));
        Assert.Throws<InvalidOperationException>(() => trip.MarkStarted(3, Captain, Now.AddSeconds(3)));
        Assert.Null(trip.StartedAt);
        Assert.Equal(3, trip.Version);
        trip.MarkStarted(3, Captain, Now.AddSeconds(5));
        Assert.Equal(TripLifecycleStatus.InProgress, trip.Status);
        Assert.Equal(4, trip.Version);
        Assert.Equal(Now.AddSeconds(5), trip.StartedAt);
        Assert.Throws<InvalidOperationException>(() => trip.MarkStarted(4, Captain, Now.AddSeconds(6)));
    }

    [Fact]
    public void Challenge_attempts_survive_expiry_and_renewal_and_consumption_is_single_use()
    {
        var lifetime = TimeSpan.FromMinutes(1);
        var challenge = new TripStartChallenge(TripId, 3, new byte[32], Now, lifetime, 3);
        challenge.Fail(3, Now.AddSeconds(1));
        Assert.False(challenge.IsUsable(3, Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(() => challenge.Renew(3, new byte[32], Now, lifetime));
        challenge.Renew(3, new byte[32], Now.AddMinutes(1), lifetime);
        Assert.Equal(1, challenge.FailedAttempts);
        Assert.False(challenge.IsUsable(4, Now.AddMinutes(1)));
        challenge.Fail(3, Now.AddMinutes(1));
        challenge.Consume(3, Now.AddMinutes(1));
        Assert.False(challenge.IsUsable(3, Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(() => challenge.Consume(3, Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(() => challenge.Renew(3, new byte[32], Now.AddMinutes(2), lifetime));
    }

    [Fact]
    public void Challenge_exhaustion_cannot_be_reset_by_reissue()
    {
        var challenge = new TripStartChallenge(TripId, 3, new byte[32], Now, TimeSpan.FromMinutes(1), 1);
        challenge.Fail(3, Now);
        Assert.True(challenge.Exhausted);
        Assert.Throws<InvalidOperationException>(() => challenge.Consume(3, Now));
        Assert.Throws<InvalidOperationException>(() => challenge.Renew(3, new byte[32], Now.AddMinutes(2), TimeSpan.FromMinutes(1)));
    }


    [Fact]
    public void Completion_uses_actual_measurements_and_booked_tariff_not_quote()
    {
        var quote = Quote();
        var trip = TripLifecycle.CreateSearching(TripId,Rider,Payment,quote);
        var tariff = new FareTariff(quote.TariffId,quote.ZoneId,quote.CategoryId,
            quote.TariffVersion,100,200,60,0,30,10000,1250,Now,true);
        trip.Assign(1,Captain,Offer,Now.AddSeconds(2));
        trip.MarkArrived(2,Captain,Now.AddSeconds(3));
        trip.MarkStarted(3,Captain,Now.AddSeconds(4));
        var end = Now.AddSeconds(94);
        var evidence = new MeteredCompletionEvidence(TripId,4,Guid.NewGuid(),Guid.NewGuid(),2500,60,false,end);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompleted(4,Guid.NewGuid(),evidence,tariff,end));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompleted(3,Captain,evidence,tariff,end));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompleted(4,Captain,evidence with { DurationSeconds=91 },tariff,end));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompleted(4,Captain,evidence with { PolicyId=Guid.Empty },tariff,end));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompleted(4,Captain,evidence with { MeasuredThrough=end.AddSeconds(1) },tariff,end));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompleted(4,Captain,evidence,
            new FareTariff(quote.TariffId,quote.ZoneId,quote.CategoryId,2,999,999,999,0,0,10000,1000,Now,true),end));
        Assert.Null(trip.FinalFareMinor);
        Assert.Equal(TripLifecycleStatus.InProgress,trip.Status);
        trip.MarkCompleted(4,Captain,evidence,tariff,end);
        Assert.Equal(TripLifecycleStatus.Completed,trip.Status);
        Assert.Equal(5,trip.Version);
        Assert.Equal(end,trip.CompletedAt);
        Assert.Equal(2500,trip.ActualDistanceMeters);
        Assert.Equal(60,trip.ActualDurationSeconds);
        Assert.Equal(660,trip.FinalFareMinor);
        Assert.Equal(83,trip.FinalCommissionMinor);
        Assert.NotEqual(quote.AmountMinorUnits,trip.FinalFareMinor);
        Assert.Equal(quote.AmountMinorUnits,trip.QuotedFareMinor);
        Assert.Equal(evidence.EvidenceId,trip.CompletionEvidenceId);
        Assert.Equal(TripFareBasis.Metered,trip.FareBasis);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompleted(5,Captain,evidence,tariff,end));
    }


    [Fact]
    public void Completion_at_the_estimate_bills_exactly_the_booked_quote_and_the_real_elapsed_time()
    {
        var quote = Quote();
        var trip = TripLifecycle.CreateSearching(TripId,Rider,Payment,quote);
        trip.Assign(1,Captain,Offer,Now.AddSeconds(2));
        trip.MarkArrived(2,Captain,Now.AddSeconds(3));
        var estimate = TripCompletionEvidence.AtEstimate(Guid.NewGuid(),275);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompletedAtEstimate(3,Captain,estimate,Now.AddSeconds(4)));
        trip.MarkStarted(3,Captain,Now.AddSeconds(4));
        var end = Now.AddSeconds(94);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompletedAtEstimate(4,Guid.NewGuid(),estimate,end));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompletedAtEstimate(3,Captain,estimate,end));
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompletedAtEstimate(4,Captain,TripCompletionEvidence.FromMeter(
            new MeteredCompletionEvidence(TripId,4,Guid.NewGuid(),Guid.NewGuid(),2500,60,false,end)),end));
        Assert.Throws<ArgumentException>(()=>TripCompletionEvidence.AtEstimate(Guid.Empty,1));
        // Staff completion passes no captain.
        trip.MarkCompletedAtEstimate(4,null,estimate,end);
        Assert.Equal((TripLifecycleStatus.Completed,5L,(TripFareBasis?)TripFareBasis.Estimated),(trip.Status,trip.Version,trip.FareBasis));
        Assert.Equal((quote.AmountMinorUnits,quote.CommissionMinorUnits),(trip.FinalFareMinor!.Value,trip.FinalCommissionMinor!.Value));
        Assert.Equal((275L,90),(trip.ActualDistanceMeters!.Value,trip.ActualDurationSeconds!.Value));
        Assert.Null(trip.CompletionEvidenceId);Assert.Null(trip.FinalPeakApplies);
        Assert.Equal(estimate.PolicyId,trip.CompletionPolicyId);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkCompletedAtEstimate(5,null,estimate,end));
    }

    [Fact]
    public void Rating_requires_completed_trip_and_actual_counterparty()
    {
        var quote=Quote();
        var trip=TripLifecycle.CreateSearching(TripId,Rider,Nuqla.Domain.Payments.InitialCashPolicy.MethodId,quote);
        var hash=new string('a',64);
        Assert.Throws<ArgumentException>(()=>new TripParticipantRating(trip,Rider,"rider",5,null,hash,Now));
        trip.Assign(1,Captain,Offer,Now.AddSeconds(2));
        trip.MarkArrived(2,Captain,Now.AddSeconds(3));
        trip.MarkStarted(3,Captain,Now.AddSeconds(4));
        var end=Now.AddSeconds(94);
        var tariff=new FareTariff(quote.TariffId,quote.ZoneId,quote.CategoryId,
            quote.TariffVersion,100,200,60,0,30,10000,1250,Now,true);
        trip.MarkCompleted(4,Captain,new MeteredCompletionEvidence(TripId,4,Guid.NewGuid(),
            Guid.NewGuid(),2500,60,false,end),tariff,end);
        var rider=new TripParticipantRating(trip,Rider,"rider",5,"جيدة",hash,end);
        var captain=new TripParticipantRating(trip,Captain,"captain",4,null,hash,end);
        Assert.Equal(Captain,rider.RecipientId);Assert.Equal(Rider,captain.RecipientId);
        Assert.Equal(5,rider.Score);Assert.Equal(TripId,rider.TripId);
        Assert.Throws<ArgumentException>(()=>new TripParticipantRating(trip,Guid.NewGuid(),"rider",5,null,hash,end));
        Assert.Throws<ArgumentException>(()=>new TripParticipantRating(trip,Captain,"rider",5,null,hash,end));
        Assert.Throws<ArgumentException>(()=>new TripParticipantRating(trip,Rider,"rider",0,null,hash,end));
        Assert.Throws<ArgumentException>(()=>new TripParticipantRating(trip,Rider,"rider",5,new string('x',1001),hash,end));
        Assert.Throws<ArgumentException>(()=>new TripParticipantRating(trip,Rider,"rider",5,null,hash,end.AddSeconds(-1)));
    }

    [Fact]
    public void Reported_no_show_requires_arrival_wait_and_pickup_fix_and_is_terminal()
    {
        var trip=TripLifecycle.CreateSearching(TripId,Rider,Nuqla.Domain.Payments.InitialCashPolicy.MethodId,Quote());
        var policy=Guid.NewGuid();
        var at=Now.AddSeconds(123);
        var fix=new LocationObservation(trip.PickupPoint,at,5,12);
        Assert.Throws<InvalidOperationException>(()=>trip.ReportNoShow(1,Captain,policy,1,120,100,fix,at));
        trip.Assign(1,Captain,Offer,Now.AddSeconds(2));
        trip.MarkArrived(2,Captain,Now.AddSeconds(3));
        Assert.Throws<InvalidOperationException>(()=>trip.ReportNoShow(3,Captain,policy,1,120,100,
            new(trip.PickupPoint,at.AddSeconds(-1),5,11),at));
        Assert.Throws<InvalidOperationException>(()=>trip.ReportNoShow(3,Captain,policy,1,120,100,
            new(trip.DestinationPoint,at,5,12),at));
        Assert.Throws<InvalidOperationException>(()=>trip.ReportNoShow(3,Captain,policy,1,120,100,
            new(trip.PickupPoint,at,101,12),at));
        trip.ReportNoShow(3,Captain,policy,1,120,100,fix,at);
        Assert.Equal(TripLifecycleStatus.NoShow,trip.Status);
        Assert.Equal(4,trip.Version);Assert.Equal(policy,trip.NoShowPolicyId);
        Assert.Equal(12,trip.NoShowSequence);Assert.Null(trip.FinalFareMinor);
        Assert.False(trip.CanCancelBeforeStart);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkStarted(4,Captain,at));
    }

    [Fact]
    public void Release_preserves_booking_and_requires_new_assignment_before_arrival()
    {
        var trip=TripLifecycle.CreateSearching(TripId,Rider,Nuqla.Domain.Payments.InitialCashPolicy.MethodId,Quote());
        trip.Assign(1,Captain,Offer,Now.AddSeconds(1));
        Assert.Throws<InvalidOperationException>(()=>trip.ReleaseForReassignment(1,Captain,Offer,Now.AddSeconds(2)));
        Assert.Throws<InvalidOperationException>(()=>trip.ReleaseForReassignment(2,Guid.NewGuid(),Offer,Now.AddSeconds(2)));
        var quote=trip.QuoteId;
        trip.ReleaseForReassignment(2,Captain,Offer,Now.AddSeconds(2));
        Assert.Equal(TripLifecycleStatus.Searching,trip.Status);Assert.Equal(3,trip.Version);
        Assert.Null(trip.CaptainId);Assert.Null(trip.OfferId);Assert.Null(trip.AssignedAt);Assert.Equal(quote,trip.QuoteId);
        Assert.Throws<InvalidOperationException>(()=>trip.MarkArrived(3,Captain,Now.AddSeconds(3)));
        var next=Guid.NewGuid();var nextOffer=Guid.NewGuid();
        trip.Assign(3,next,nextOffer,Now.AddSeconds(3));
        trip.MarkArrived(4,next,Now.AddSeconds(4));
        Assert.Throws<InvalidOperationException>(()=>trip.ReleaseForReassignment(5,next,nextOffer,Now.AddSeconds(5)));
        Assert.Equal(next,trip.CaptainId);
    }
}
