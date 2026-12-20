using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

// Controlled transaction port: verifies participant behavior, not actual database locking.
public sealed class CouponBookingServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Rider = Guid.NewGuid();
    private static readonly Guid City = Guid.NewGuid(), Zone = Guid.NewGuid();
    private static AuthenticatedActor Actor => new(Rider, Guid.NewGuid(), "rider", []);
    private static TrustedCouponQuote Quote => new(Guid.NewGuid(), Rider, 1001, "YER", Now.AddMinutes(10), Zone);
    private static VersionedPromotion Promotion(PromotionEligibility eligibility = PromotionEligibility.FirstTrip) =>
        new(new PromotionTerms(Guid.NewGuid(), "CODE", "Offer", Now.AddMinutes(-1), Now.AddMinutes(5),
            true, DiscountKind.Percentage, eligibility, 5000, null, null, 2, 1, City));
    private static CouponBookingSnapshot Snapshot => new(Promotion(), new CouponAccountFacts(Rider, 0, 0, 0), false, false, City);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset NowAt { get; set; } = Now;
        public override DateTimeOffset GetUtcNow() => NowAt;
    }
    private sealed class Repo(CouponBookingSnapshot? snapshot) : ICouponBookingRepository
    {
        public CouponBookingSnapshot? Snapshot { get; set; } = snapshot;
        public int Reads { get; private set; }
        public Action? AfterLockRead { get; set; }
        public List<CouponRedemption> Staged { get; } = [];
        public Task<CouponBookingSnapshot?> LockAndReadAsync(Guid riderId, Guid quoteId, string code, Guid pickupZoneId, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal(Rider, riderId);
            Assert.Equal(Zone, pickupZoneId);
            Assert.NotEqual(Guid.Empty, quoteId);
            Assert.Equal("CODE", code);
            Reads++;
            AfterLockRead?.Invoke();
            return Task.FromResult(Snapshot);
        }
        public Task StageRedemptionAsync(CouponRedemption redemption, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested(); Staged.Add(redemption); return Task.CompletedTask;
        }
    }
    private static CouponBookingService Service(Repo repo, Clock? clock = null) => new(repo, clock ?? new(), DiscountRounding.Down);

    [Fact]
    public async Task BindsExactGrossDiscountAndExpiryWithoutRedeeming()
    {
        var repo = new Repo(Snapshot);
        var quote = Quote;
        var result = await Service(repo).EvaluateForQuoteAsync(Actor, quote, " CODE ", default);
        Assert.Equal(quote.QuoteId, result.QuoteId);
        Assert.Equal(Rider, result.RiderId);
        Assert.Equal(repo.Snapshot!.Promotion.Id, result.PromotionId);
        Assert.Equal(1, result.PromotionVersion);
        Assert.Equal(1001, result.GrossFareMinor);
        Assert.Equal(500, result.DiscountMinor);
        Assert.Equal(501, result.NetFareMinor);
        Assert.Equal(Now.AddMinutes(5), result.ExpiresAt);
        Assert.Empty(repo.Staged);
    }

    [Fact]
    public async Task ATripStartingInAnotherCityGetsNeitherBindingNorRedemption()
    {
        var repo = new Repo(Snapshot); var quote = Quote; var service = Service(repo);
        var binding = await service.EvaluateForQuoteAsync(Actor, quote, "CODE", default);
        repo.Snapshot = Snapshot with { TripCityId = Guid.NewGuid() };
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => service.EvaluateForQuoteAsync(Actor, Quote, "CODE", default))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), binding, default))).Status);
        Assert.Empty(repo.Staged);
    }

    [Fact]
    public async Task BookingStagesExactRedemptionAfterFreshRead()
    {
        var repo = new Repo(Snapshot);
        var quote = Quote; var booking = Guid.NewGuid(); var service = Service(repo);
        var binding = await service.EvaluateForQuoteAsync(Actor, quote, "CODE", default);
        var redemption = await service.RedeemForBookingAsync(Actor, quote, booking, binding, default);
        Assert.Equal(2, repo.Reads);
        Assert.Equal(booking, redemption.BookingId);
        Assert.Equal(quote.QuoteId, redemption.QuoteId);
        Assert.Equal(binding.DiscountMinor, redemption.DiscountMinor);
        Assert.True(redemption.ClaimsFirstTrip);
        Assert.Same(redemption, Assert.Single(repo.Staged));
    }

    [Fact]
    public async Task ForeignRoleCurrencyOrAlteredBindingRejectedBeforeStorage()
    {
        var repo = new Repo(Snapshot); var service = Service(repo); var quote = Quote;
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.EvaluateForQuoteAsync(
            Actor with { Role = "captain" }, quote, "CODE", default))).Status);
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => service.EvaluateForQuoteAsync(
            Actor, quote with { RiderId = Guid.NewGuid() }, "CODE", default))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() => service.EvaluateForQuoteAsync(
            Actor, quote with { Currency = "USD" }, "CODE", default))).Status);
        Assert.Equal(0, repo.Reads);
        var binding = await service.EvaluateForQuoteAsync(Actor, quote, "CODE", default);
        foreach (var altered in new[] { binding with { QuoteId = Guid.NewGuid() },
            binding with { RiderId = Guid.NewGuid() }, binding with { GrossFareMinor = 2000 },
            binding with { DiscountMinor = 1002 }, binding with { DiscountMinor = -1 } })
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), altered, default))).Status);
        Assert.Equal(1, repo.Reads);
        Assert.Empty(repo.Staged);
    }

    [Fact]
    public async Task ExpiredChangedPromotionOrRepricedDiscountRequiresNewQuote()
    {
        var clock = new Clock(); var original = Snapshot; var repo = new Repo(original);
        var service = Service(repo, clock); var quote = Quote;
        var binding = await service.EvaluateForQuoteAsync(Actor, quote, "CODE", default);
        clock.NowAt = binding.ExpiresAt;
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), binding, default))).Status);
        clock.NowAt = Now;
        repo.Snapshot = original with { Promotion = new VersionedPromotion(original.Promotion.Terms, 2) };
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), binding, default))).Status);
        repo.Snapshot = original;
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), binding with { DiscountMinor = 499 }, default))).Status);
        Assert.Empty(repo.Staged);
    }

    [Fact]
    public async Task FreshQuotaReplayAndFirstTripClaimBlockBooking()
    {
        var original = Snapshot; var repo = new Repo(original); var service = Service(repo); var quote = Quote;
        var binding = await service.EvaluateForQuoteAsync(Actor, quote, "CODE", default);
        foreach (var snapshot in new[] {
            original with { QuoteAlreadyRedeemed = true },
            original with { FirstTripAlreadyClaimed = true },
            original with { Account = original.Account with { TotalRedemptions = 2 } },
            original with { Account = original.Account with { TotalRedemptions = 1, ActorRedemptions = 1 } },
            original with { Account = original.Account with { CompletedTrips = 1 } } })
        {
            repo.Snapshot = snapshot;
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), binding, default))).Status);
        }
        Assert.Empty(repo.Staged);
    }

    [Fact]
    public async Task MissingOrForeignStorageFactsFailClosed()
    {
        var repo = new Repo(null); var quote = Quote;
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            Service(repo).EvaluateForQuoteAsync(Actor, quote, "CODE", default))).Status);
        var snapshot = Snapshot;
        repo.Snapshot = snapshot with { Account = snapshot.Account with { ActorId = Guid.NewGuid() } };
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() =>
            Service(repo).EvaluateForQuoteAsync(Actor, quote, "CODE", default))).Status);
        Assert.Empty(repo.Staged);
    }
    [Fact]
    public async Task InvalidCountsAndOversizedCodeCannotStageRedemption()
    {
        var snapshot = Snapshot;
        var repo = new Repo(snapshot);
        var service = Service(repo);
        var quote = Quote;
        Assert.Equal(400, (await Assert.ThrowsAsync<AppFault>(() =>
            service.EvaluateForQuoteAsync(Actor, quote, new string('X', 129), default))).Status);
        Assert.Equal(0, repo.Reads);
        var binding = await service.EvaluateForQuoteAsync(Actor, quote, "CODE", default);
        foreach (var account in new[]
        {
            snapshot.Account with { CompletedTrips = -1 },
            snapshot.Account with { TotalRedemptions = -1 },
            snapshot.Account with { ActorRedemptions = -1 },
            snapshot.Account with { ActorRedemptions = 1 }
        })
        {
            repo.Snapshot = snapshot with { Account = account };
            Assert.Equal(503, (await Assert.ThrowsAsync<AppFault>(() =>
                service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), binding, default))).Status);
        }
        Assert.Empty(repo.Staged);
    }

    [Fact]
    public async Task ExpiryWhileWaitingForCatalogLockPreventsBindingAndRedemption()
    {
        var clock = new Clock();
        var repo = new Repo(Snapshot);
        var service = Service(repo, clock);
        var quote = Quote;
        var binding = await service.EvaluateForQuoteAsync(Actor, quote, "CODE", default);
        repo.AfterLockRead = () => clock.NowAt = binding.ExpiresAt;
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            service.RedeemForBookingAsync(Actor, quote, Guid.NewGuid(), binding, default))).Status);
        clock.NowAt = Now;
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
            service.EvaluateForQuoteAsync(Actor, quote, "CODE", default))).Status);
        Assert.Empty(repo.Staged);
    }
}
