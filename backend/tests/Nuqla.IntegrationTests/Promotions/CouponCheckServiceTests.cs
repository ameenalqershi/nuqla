using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

// Application/domain contract tests with a controlled reader; not database or HTTP tests.
public sealed class CouponCheckServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Rider = Guid.NewGuid();
    private static readonly Guid Quote = Guid.NewGuid();
    private static readonly Guid City = Guid.NewGuid(), Zone = Guid.NewGuid();
    private static AuthenticatedActor Actor(string role = "rider") => new(Rider, Guid.NewGuid(), role, []);
    private static CouponCheckSnapshot Snapshot => new(
        new PromotionTerms(Guid.NewGuid(), "CODE", "Offer", Now.AddDays(-1), Now.AddDays(1),
            true, DiscountKind.Percentage, PromotionEligibility.All, 5000, null, 1000, 5, 1, City),
        new CouponAccountFacts(Rider, 0, 0, 0),
        new CouponQuoteFacts(Quote, Rider, Now.AddMinutes(1), 1001, "YER", false, Zone), false, City);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Reader(CouponCheckSnapshot? snapshot) : ICouponCheckReader
    {
        public int Calls { get; private set; }
        public Guid? ReadRider { get; private set; }
        public Guid? ReadQuote { get; private set; }
        public string? ReadCode { get; private set; }
        public Task<CouponCheckSnapshot?> ReadAsync(Guid riderId, string code, Guid? quoteId, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls++; ReadRider = riderId; ReadQuote = quoteId; ReadCode = code;
            return Task.FromResult(snapshot);
        }
    }
    private static CouponCheckService Service(Reader reader) => new(reader, new Clock(), DiscountRounding.Down);

    [Fact]
    public async Task MapsExactTrustedQuoteToExistingWireContract()
    {
        var reader = new Reader(Snapshot);
        var result = await Service(reader).CheckAsync(Actor(), new CouponCheck(" CODE ", Quote), default);
        Assert.True(result.Eligible);
        Assert.Equal(new Money(500, "YER"), result.Discount);
        Assert.Null(result.ReasonCode);
        Assert.Equal(Rider, reader.ReadRider);
        Assert.Equal(Quote, reader.ReadQuote);
        Assert.Equal("CODE", reader.ReadCode);
    }

    [Fact]
    public async Task AQuoteInAnotherCityIsIneligibleAndGetsNoDiscount()
    {
        foreach (var city in new Guid?[] { Guid.NewGuid(), null })
        {
            var result = await Service(new Reader(Snapshot with { TripCityId = city })).CheckAsync(Actor(), new CouponCheck("CODE", Quote), default);
            Assert.False(result.Eligible);
            Assert.Null(result.Discount);
            Assert.Equal("coupon_ineligible", result.ReasonCode);
        }
    }

    [Fact]
    public async Task QuoteLessPreviewReturnsNoMoney()
    {
        var reader = new Reader(Snapshot with { Quote = null });
        var result = await Service(reader).CheckAsync(Actor(), new CouponCheck("CODE"), default);
        Assert.True(result.Eligible);
        Assert.Null(result.Discount);
        Assert.Null(reader.ReadQuote);
    }

    [Theory]
    [InlineData("captain")]
    [InlineData("control")]
    [InlineData("unknown")]
    public async Task UnauthorizedRolesCannotRead(string role)
    {
        var reader = new Reader(Snapshot);
        var error = await Assert.ThrowsAsync<AppFault>(() => Service(reader).CheckAsync(Actor(role), new CouponCheck("CODE", Quote), default));
        Assert.Equal(403, error.Status);
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task ForeignMissingAndMismatchedQuoteAreIndistinguishable()
    {
        var snapshot = Snapshot;
        foreach (var quote in new CouponQuoteFacts?[] { null, snapshot.Quote! with { OwnerId = Guid.NewGuid() },
                     snapshot.Quote! with { QuoteId = Guid.NewGuid() } })
        {
            var result = await Service(new Reader(snapshot with { Quote = quote })).CheckAsync(Actor(), new CouponCheck("CODE", Quote), default);
            Assert.False(result.Eligible);
            Assert.Null(result.Discount);
            Assert.Equal("quote_not_found", result.ReasonCode);
        }
    }

    [Fact]
    public async Task MismatchedAccountRejectedEvenForQuoteLessPreview()
    {
        var snapshot = Snapshot;
        var reader = new Reader(snapshot with { Account = snapshot.Account with { ActorId = Guid.NewGuid() } });
        var error = await Assert.ThrowsAsync<AppFault>(() => Service(reader).CheckAsync(Actor(), new CouponCheck("CODE"), default));
        Assert.Equal(403, error.Status);
    }

    [Fact]
    public async Task ExpiredWrongCurrencyAndRedeemedQuotesCannotGrantDiscount()
    {
        var snapshot = Snapshot;
        foreach (var (quote, reason) in new[] {
            (snapshot.Quote! with { ExpiresAt = Now }, "quote_expired"),
            (snapshot.Quote! with { Currency = "USD" }, "currency_mismatch"),
            (snapshot.Quote! with { AlreadyRedeemed = true }, "coupon_already_redeemed") })
        {
            var result = await Service(new Reader(snapshot with { Quote = quote })).CheckAsync(Actor(), new CouponCheck("CODE", Quote), default);
            Assert.False(result.Eligible);
            Assert.Null(result.Discount);
            Assert.Equal(reason, result.ReasonCode);
        }
    }

    [Fact]
    public async Task UnknownCouponAndInvalidRequestAreHandled()
    {
        var reader = new Reader(null);
        var result = await Service(reader).CheckAsync(Actor(), new CouponCheck("CODE"), default);
        Assert.False(result.Eligible);
        Assert.Equal("coupon_not_found", result.ReasonCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            Service(reader).CheckAsync(Actor(), new CouponCheck(" ", Quote), default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            Service(reader).CheckAsync(Actor(), new CouponCheck("CODE", Guid.Empty), default))).Status);
        Assert.Equal(1, reader.Calls);
    }
    [Fact]
    public async Task PendingFirstTripClaimAcrossCampaignsBlocksBothPreviews()
    {
        var snapshot = Snapshot;
        var terms = new PromotionTerms(Guid.NewGuid(), "CODE", "First trip", Now.AddDays(-1), Now.AddDays(1),
            true, DiscountKind.Percentage, PromotionEligibility.FirstTrip, 5000, null, null, 5, 1, City);
        var reader = new Reader(snapshot with { Terms = terms, FirstTripAlreadyClaimed = true });
        foreach (var request in new[] { new CouponCheck("CODE"), new CouponCheck("CODE", Quote) })
        {
            var result = await Service(reader).CheckAsync(Actor(), request, default);
            Assert.False(result.Eligible);
            Assert.Null(result.Discount);
            Assert.Equal("coupon_ineligible", result.ReasonCode);
        }
    }
    [Fact]
    public async Task InvalidAuthorityFactsFailClosedAndOversizedCodeNeverReadsStorage()
    {
        var snapshot = Snapshot;
        var reader = new Reader(snapshot);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            Service(reader).CheckAsync(Actor(), new CouponCheck(new string('X', 129), Quote), default))).Status);
        Assert.Equal(0, reader.Calls);
        foreach (var account in new[]
        {
            snapshot.Account with { CompletedTrips = -1 },
            snapshot.Account with { TotalRedemptions = -1 },
            snapshot.Account with { ActorRedemptions = -1 },
            snapshot.Account with { ActorRedemptions = 1 }
        })
            Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
                Service(new Reader(snapshot with { Account = account }))
                    .CheckAsync(Actor(), new CouponCheck("CODE"), default))).Status);
        Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
            Service(new Reader(snapshot with { Quote = snapshot.Quote! with { FareMinor = -1 } }))
                .CheckAsync(Actor(), new CouponCheck("CODE", Quote), default))).Status);
    }

    [Fact]
    public async Task PreviewNeverExtendsSubMicrosecondQuoteDeadline()
    {
        var snapshot = Snapshot;
        var result = await Service(new Reader(snapshot with { Quote = snapshot.Quote! with { ExpiresAt = Now.AddTicks(9) } }))
            .CheckAsync(Actor(), new CouponCheck("CODE", Quote), default);
        Assert.False(result.Eligible);
        Assert.Equal("quote_expired", result.ReasonCode);
        Assert.Null(result.Discount);
    }
}
