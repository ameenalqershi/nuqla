using System.Numerics;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;

namespace Nuqla.UnitTests.AdversarialState;

public sealed class DomainInvariantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static Guid Id() => Guid.NewGuid();

    [Theory]
    [InlineData(long.MaxValue, 0L, long.MaxValue, 1L)]
    [InlineData(long.MaxValue, 0L, long.MaxValue, 2L)]
    [InlineData(long.MaxValue, 1L, long.MaxValue, long.MaxValue)]
    [InlineData(long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue)]
    [InlineData(100000L, 12500L, 20000L, 1000L)]
    public void SettlementDueAndRemittanceMustNotWrap(long gross, long commission, long discount, long bonus)
    {
        BigInteger expected = (BigInteger)commission - discount - bonus;
        // What the company owes is paid as a magnitude, which long.MinValue does not have.
        bool representable = BigInteger.Abs(expected) <= long.MaxValue;
        try
        {
            var draft = new CashSettlementDraft(Id(), Id(), 1, Now.AddDays(-7), Now, Now, gross, commission, 1, discount, bonus);
            var actual = draft.DueMinor;
            Assert.True(representable, $"Unrepresentable debt {expected} was accepted as {actual}; direction of payment may be reversed.");
            Assert.Equal((long)expected, actual);
            var remittance = new CashRemittance(draft, Id(), "office", "TEST-001", Now);
            Assert.Equal(actual, remittance.AmountMinor);
        }
        catch (Exception ex) when (!representable && ex is ArgumentException or OverflowException or InvalidOperationException) { }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("bad\0reason")]
    public void FailedIncidentDecisionMustLeaveOriginalState(string reason)
    {
        var report = new Incident(Incident.Sos, "Test SOS", Now, Id(), "rider", null, 15.3, 44.2);
        var prior = (report.Status, report.Version, report.UpdatedAt, report.AssignedStaffId, report.DecisionReason, report.DecisionNotes);
        Assert.ThrowsAny<ArgumentException>(() => report.Decide(Id(), true, reason, "valid note", Now.AddMinutes(1)));
        Assert.Equal(prior, (report.Status, report.Version, report.UpdatedAt, report.AssignedStaffId, report.DecisionReason, report.DecisionNotes));
    }

    [Fact]
    public void InvalidIncidentNotesMustNotPartiallyAssignOrWriteReason()
    {
        var report = new Incident(Incident.Accident, "Test", Now, Id(), "captain", null, 15.3, 44.2);
        var prior = (report.Status, report.Version, report.UpdatedAt, report.AssignedStaffId, report.DecisionReason);
        Assert.ThrowsAny<ArgumentException>(() => report.Decide(Id(), true, "handled", new string('x', 2001), Now.AddMinutes(1)));
        Assert.Equal(prior, (report.Status, report.Version, report.UpdatedAt, report.AssignedStaffId, report.DecisionReason));
    }

    [Theory]
    [InlineData(91d,44d)]
    [InlineData(15d,181d)]
    [InlineData(double.NaN,44d)]
    [InlineData(15d,double.PositiveInfinity)]
    public void RepeatIncidentCannotCorruptCoordinates(double lat, double lon)
    {
        var report = new Incident(Incident.Sos, "Test", Now, Id(), "rider", null, 15.3, 44.2);
        var prior = (report.Latitude, report.Longitude, report.Version, report.UpdatedAt);
        Assert.ThrowsAny<ArgumentException>(() => report.Repeat(lat, lon, Now.AddSeconds(1)));
        Assert.Equal(prior, (report.Latitude, report.Longitude, report.Version, report.UpdatedAt));
    }

    [Fact]
    public void IncidentCannotBeConstructedWithNonFiniteCoordinate()
    {
        Assert.ThrowsAny<ArgumentException>(() => new Incident(Incident.Sos, "Test", Now, Id(), "rider", null, double.NaN, 44.2));
    }

    [Fact]
    public void OtpDoesNotExistBeforeIssuance()
    {
        var challenge = new LoginChallenge(Id(), "+967700000000", "rider", "test-hash", Now);
        Assert.True(challenge.CanVerify(Now));
        Assert.False(challenge.CanVerify(Now.AddTicks(-1)));
        Assert.False(challenge.CanVerify(challenge.ExpiresAt));
    }

    [Fact]
    public void ConsumedAccountChallengeCannotBecomeVerifiableAgain()
    {
        var c = new AccountChallenge(Id(), Id(), AccountChallenge.Deletion, "+967700000000", "test-hash", Now);
        Assert.True(c.CanVerify(Now));
        c.Consume(); Assert.False(c.CanVerify(Now.AddSeconds(1)));
    }

    [Fact]
    public void TopUpCannotCompleteBeforeItWasSubmitted()
    {
        var payment = new TopUp(Id(), Id(), 100, Now, TimeSpan.FromMinutes(5));
        payment.Submit(Now.AddMinutes(1));
        var prior = (payment.Status, payment.UpdatedAt, payment.Version);
        Assert.ThrowsAny<InvalidOperationException>(() => payment.Finish(null, Now));
        Assert.Equal(prior, (payment.Status, payment.UpdatedAt, payment.Version));
    }

    [Fact]
    public void TransferCannotCompleteBeforeQuoteExists()
    {
        var transfer = new WalletTransfer(Id(), Id(), 100, null, Now, TimeSpan.FromMinutes(5));
        Assert.ThrowsAny<InvalidOperationException>(() => transfer.Complete(Now.AddSeconds(-1)));
        Assert.Null(transfer.CompletedAt);
    }

    [Fact]
    public void UnrepresentablyShortQuoteLifetimeMustBeRejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => new TopUp(Id(), Id(), 100, Now, TimeSpan.FromTicks(1)));
    }

    [Fact]
    public void PaymentTerminalStateCannotChangeOrRegress()
    {
        var p = PaymentOperation.Reserve(Id(), Id(), Id(), Id(), Id(), PaymentKind.Fare, null, 100, Now);
        Assert.Throws<InvalidOperationException>(() => p.Confirm(PaymentStatus.Succeeded, Now.AddTicks(-1)));
        Assert.Equal(PaymentStatus.Pending, p.Status);
        p.Confirm(PaymentStatus.Succeeded, Now.AddSeconds(1));
        var prior = (p.Status, p.Version, p.UpdatedAt, p.AmountMinor);
        Assert.Throws<InvalidOperationException>(() => p.Confirm(PaymentStatus.Failed, Now.AddSeconds(2)));
        Assert.Equal(prior, (p.Status, p.Version, p.UpdatedAt, p.AmountMinor));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public void LedgerRejectsNonPositiveAmounts(long amount)
        => Assert.ThrowsAny<ArgumentException>(() => WalletPosting.Create(WalletPostingKind.Funding, Id(), Id(), Id(), null, amount, Now));

    [Fact]
    public void WalletPostingDirectionsAndPartiesAreConserved()
    {
        var owner = Id(); var recipient = Id();
        foreach (var kind in Enum.GetValues<WalletPostingKind>())
        {
            var p = WalletPosting.Create(kind, Id(), Id(), owner, kind == WalletPostingKind.Transfer ? recipient : null, long.MaxValue, Now);
            Assert.Equal(long.MaxValue, p.AmountMinor);
            Assert.NotEqual((p.FromOwnerId,p.FromBucket), (p.ToOwnerId,p.ToBucket));
            Assert.Equal(p.FromBucket == WalletBucket.Clearing, p.FromOwnerId is null);
            Assert.Equal(p.ToBucket == WalletBucket.Clearing, p.ToOwnerId is null);
        }
        Assert.ThrowsAny<ArgumentException>(() => WalletPosting.Create(WalletPostingKind.Transfer, Id(), Id(), owner, owner, 1, Now));
    }

    [Fact]
    public void ExactFareOracleAcrossBoundaryAndDeterministicRandomCases()
    {
        var rnd = new Random(20261221);
        for (int i = 0; i < 500; i++)
        {
            var zone=Id(); var category=Id();
            long b = rnd.NextInt64(0,10000000), km = rnd.NextInt64(0,10000000), min = rnd.NextInt64(0,10000000), floor = rnd.NextInt64(0,10000000);
            var multiplier = rnd.Next(1,100001); var share = rnd.Next(0,10001);
            long distance = rnd.NextInt64(1,1000000); int duration = rnd.Next(1,86400); bool peak = i%2==0;
            var t = new FareTariff(Id(),zone,category,1,b,km,min,floor,0,multiplier,share,Now,true);
            var q = FareCalculator.Issue(Id(),Id(),Id(),zone,category,1,distance,duration,peak,t,Now,TimeSpan.FromMinutes(1));
            BigInteger numerator = ((BigInteger)b*60000 + (BigInteger)km*distance*60 + (BigInteger)min*duration*1000) * (peak?multiplier:10000);
            long expected = Math.Max(floor,(long)((numerator+300000000)/600000000));
            long commission = (long)(((BigInteger)expected*share+5000)/10000);
            Assert.Equal(expected,q.AmountMinorUnits); Assert.Equal(commission,q.CommissionMinorUnits);
            Assert.InRange(q.CommissionMinorUnits,0,q.AmountMinorUnits);
        }
    }

    [Fact]
    public void FareRejectsOverflowInsteadOfWrapping()
    {
        var zone=Id();var category=Id();
        var t = new FareTariff(Id(),zone,category,1,long.MaxValue,long.MaxValue,long.MaxValue,0,0,10000,2000,Now,true);
        Assert.Throws<OverflowException>(() => FareCalculator.Issue(Id(),Id(),Id(),zone,category,1,long.MaxValue,int.MaxValue,false,t,Now,TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void PromotionDiscountNeverExceedsFareOrCapAndNeverCrossesCityOrOwner()
    {
        var city=Id();var actor=Id();
        var terms = new PromotionTerms(Id(),"TEST","Test",Now,Now.AddDays(1),true,DiscountKind.Percentage,PromotionEligibility.All,9999,null,999,null,null,city);
        var context = new CouponContext(actor,Id(),actor,Now.AddMinutes(1),long.MaxValue,0,0,0,false,city);
        Assert.Equal(999L,CouponPolicy.Evaluate(terms,"TEST",context,Now,DiscountRounding.NearestTiesUp).DiscountMinor);
        foreach (var invalid in new[] {context with {TripCityId=Id()}, context with {QuoteOwnerId=Id()}, context with {AlreadyRedeemedForQuote=true}, context with {QuoteExpiresAt=Now}})
        {
            var result=CouponPolicy.Evaluate(terms,"TEST",invalid,Now,DiscountRounding.Down);
            Assert.False(result.Eligible);Assert.Null(result.DiscountMinor);
        }
    }

    [Fact]
    public void DispatchRejectedTransitionsDoNotAlterOffer()
    {
        var captain=Id();var offer=new DispatchOffer(Id(),Id(),Id(),captain,Id(),Id(),1,1,1,1,new(15,44),Now,Now.AddSeconds(5));
        var prior=(offer.State,offer.Version,offer.ResolvedAt,offer.AssignedTripVersion);
        Assert.Throws<InvalidOperationException>(()=>offer.Accept(Id(),1,2,Now));
        Assert.Throws<InvalidOperationException>(()=>offer.Accept(captain,2,2,Now));
        Assert.Throws<InvalidOperationException>(()=>offer.Accept(captain,1,2,offer.ExpiresAt));
        Assert.Throws<InvalidOperationException>(()=>offer.Expire(1,Now));
        Assert.Equal(prior,(offer.State,offer.Version,offer.ResolvedAt,offer.AssignedTripVersion));
        offer.Accept(captain,1,2,Now);
        Assert.Throws<InvalidOperationException>(()=>offer.Accept(captain,2,3,Now.AddSeconds(1)));
        Assert.Equal(2L,offer.AssignedTripVersion);
    }

    [Fact]
    public void BusyCaptainCannotBeReassignedOrGoOffline()
    {
        var captain=Id();var category=Id();
        var vehicle=new FleetVehicle(Id(),captain,category,4,VehicleApproval.Approved);
        var duty=new CaptainDuty(captain);
        duty.GoOnline(1,true,vehicle,Now);
        duty.Assign(2,Id(),true,vehicle,category,4,Now,TimeSpan.FromMinutes(1));
        var snapshot=duty.Snapshot;
        Assert.Throws<InvalidOperationException>(()=>duty.GoOffline(snapshot.Version));
        Assert.Throws<InvalidOperationException>(()=>duty.Assign(snapshot.Version,Id(),true,vehicle,category,1,Now,TimeSpan.FromMinutes(1)));
        Assert.Throws<InvalidOperationException>(()=>duty.CompleteAssignment(snapshot.Version,Id(),true,vehicle,Now,TimeSpan.FromMinutes(1)));
        Assert.Equal(snapshot,duty.Snapshot);
    }

    [Fact]
    public void TripStartChallengeRetainsFailuresAcrossRenewal()
    {
        var c=new TripStartChallenge(Id(),1,new byte[32],Now,TimeSpan.FromMinutes(1),2);
        c.Fail(1,Now);
        c.Renew(1,new byte[32],Now.AddMinutes(1),TimeSpan.FromMinutes(1));
        Assert.Equal(1,c.FailedAttempts);
        c.Fail(1,Now.AddMinutes(1));
        Assert.False(c.IsUsable(1,Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(()=>c.Consume(1,Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(()=>c.Renew(1,new byte[32],Now.AddMinutes(2),TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void DocumentReviewFailuresLeaveNoApprovalOrAudit()
    {
        var captain=Id();var review=new DocumentReview(Id(),captain,null,null,"identity",Id(),Now,Now.AddMinutes(1));
        var prior=(review.State,review.Version,review.ReviewerId,review.AuditId,review.DecidedAt);
        Assert.ThrowsAny<ArgumentException>(()=>review.Decide(1,true,captain,Id(),Now));
        Assert.Throws<InvalidOperationException>(()=>review.Decide(1,true,Id(),Id(),review.ExpiresAt));
        Assert.ThrowsAny<ArgumentException>(()=>review.Decide(1,false,Id(),Id(),Now,""));
        Assert.Equal(prior,(review.State,review.Version,review.ReviewerId,review.AuditId,review.DecidedAt));
    }

    [Fact]
    public void SupportRejectedChangesNeverAlterMessageOrVersion()
    {
        var actor=Id();var ticket=new SupportTicket(actor,TicketRequesterRole.Rider,"Test","safety","Original",Now);
        var prior=(ticket.Status,ticket.Version,ticket.Messages.Count,ticket.AssignedStaffId,ticket.ClosedAt);
        Assert.Throws<UnauthorizedAccessException>(()=>ticket.AddMessage(Id(),false,"Attempt",Now,1));
        Assert.ThrowsAny<ArgumentException>(()=>ticket.AddMessage(actor,false,"Attempt",Now,1,new[]{Guid.Empty}));
        Assert.Throws<InvalidOperationException>(()=>ticket.Update(Id(),true,TicketStatus.InProgress,Id(),"Attempt",Now,2));
        Assert.Equal(prior,(ticket.Status,ticket.Version,ticket.Messages.Count,ticket.AssignedStaffId,ticket.ClosedAt));
    }

    [Fact]
    public void NoticeSameRecipientCountCannotSubstituteDifferentPeople()
    {
        var actor=Id();var recipients=new[]{Id(),Id()};
        var draft=new NoticeDraft(actor,"Test","Test notice","riders",recipients,Now);
        Assert.Throws<InvalidOperationException>(()=>draft.Confirm(actor,new[]{recipients[0],Id()},Now));
        Assert.Null(draft.ConfirmedAt);
        draft.Confirm(actor,recipients.Reverse().ToArray(),Now);
        Assert.NotNull(draft.ConfirmedAt);
        Assert.Throws<InvalidOperationException>(()=>draft.Confirm(actor,recipients,Now));
    }

    [Fact]
    public void FutureProposalIsNotYetApprovable()
    {
        var proposal=new ChangeProposal("test",Id()); var digest=new string('a',64);
        proposal.Propose(Id(),1,digest,"{}",Now,Now.AddMinutes(1));
        var approver=Id();
        Assert.True(proposal.ApprovableBy(approver,1,digest,Now));
        Assert.False(proposal.ApprovableBy(approver,1,digest,Now.AddTicks(-1)));
    }

    [Fact]
    public void FinancialReportingShareDoesNotOverflowAtLongMax()
    {
        var result=OperationalMetrics.Revenue(new("YER",long.MaxValue,0,long.MaxValue,0,long.MaxValue,long.MaxValue));
        Assert.Equal((5000,5000),result);
    }

    [Theory]
    [InlineData(0d,0d,0d,180d)]
    [InlineData(90d,0d,-90d,180d)]
    [InlineData(15d,179.999d,15d,-179.999d)]
    public void GeographicDistanceIsFiniteSymmetricAndBounded(double lat1,double lon1,double lat2,double lon2)
    {
        var a=new GeoCoordinate(lat1,lon1);var b=new GeoCoordinate(lat2,lon2);
        var distance=a.DistanceMetersTo(b);
        Assert.True(double.IsFinite(distance));
        Assert.InRange(distance,0,20015115);
        Assert.InRange(Math.Abs(distance-b.DistanceMetersTo(a)),0,0.001);
    }
}
