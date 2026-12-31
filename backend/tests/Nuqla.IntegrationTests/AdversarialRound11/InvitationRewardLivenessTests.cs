using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Administration;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Promotions;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.AdversarialRound11;

public sealed class InvitationRewardLivenessTests
{
    // Historical setting boundary: old trips earned no reward, newer trips
    // earned a configured reward. No production settings or real users.
    private sealed class HistoricalSettings(DateTimeOffset starts) : IServiceSettings
    {
        public Task<string?> ReadAsync(string key, DateTimeOffset? at, CancellationToken ct) =>
            Task.FromResult<string?>(key == ServiceSettings.InvitationReward && at >= starts ? "50000" : null);
    }

    private static async Task Backlog(A3World w, int olderUnrewardable)
    {
        var start = w.Clock.Now.AddMinutes(-30);
        var old = start.AddMinutes(-10);
        var recent = start.AddMinutes(5);
        var inviter = new UserAccount(Guid.NewGuid(), "+967790000001", "rider", old.AddDays(-1));
        Guid eligible = Guid.Empty;
        await using (var db = w.Db())
        {
            var tariff = await db.Set<FareTariff>().AsNoTracking().SingleAsync();
            // Existing tariff is already effective before these synthetic trips.
            db.Add(inviter);
            db.Add(new ReferralProfile(inviter.Id, "R11TEST", "https://example.invalid/r11test"));
            for (var i = 0; i <= olderUnrewardable; i++)
            {
                var at = i == olderUnrewardable ? recent : old;
                var rider = new UserAccount(Guid.NewGuid(), "+9677" + (91000000 + i).ToString(), "rider", at.AddMinutes(-5));
                db.Add(rider);
                db.Add(ReferralAttribution.Create(inviter.Id, rider.Id, rider.CreatedAt, at.AddMinutes(-4), TimeSpan.FromDays(14)));
                var id = Guid.NewGuid();
                var quote = FareCalculator.Issue(rider.Id, Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId, tariff.CategoryId,
                    4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(tariff.ZoneId, 1, 10000, tariff.ZoneId, 1, 10000, 1, 15.35, 44.2, 15.4, 44.3, at));
                db.Add(new FareQuotePresentation(quote, new(new(quote.PickupId, "Pickup", "Pickup", 15.35, 44.2),
                    new(quote.DestinationId, "Destination", "Destination", 15.4, 44.3), "Economy", 35, 60)));
                quote.MarkConsumed(id, at.AddSeconds(1));
                var trip = TripLifecycle.CreateSearching(id, rider.Id, InitialCashPolicy.MethodId, quote);
                trip.Assign(1, w.Captain.Id, Guid.NewGuid(), at.AddSeconds(2));
                trip.MarkArrived(2, w.Captain.Id, at.AddSeconds(3));
                trip.MarkStarted(3, w.Captain.Id, at.AddSeconds(4));
                trip.MarkCompleted(4, w.Captain.Id, new(id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                db.AddRange(quote, trip);
                if (i == olderUnrewardable) eligible = rider.Id;
            }
            await db.SaveChangesAsync();
        }

        async Task<int> Reward()
        {
            await using var db = w.Db();
            // RewardAsync does not use signup/read ports. Real DB and worker,
            // historical settings are deterministic test data.
            return await new InvitationService(db, null!, null!, w.Clock, InvitationTerms.Initial, new HistoricalSettings(start)).RewardAsync(default);
        }
        var issued = 0;
        for (var pass = 0; pass < 3; pass++) issued += await Reward();
        await using var verify = w.Db();
        var gift = await verify.Set<VersionedPromotion>().SingleOrDefaultAsync(p => p.Id == eligible);
        Assert.NotNull(gift);
        Assert.Equal(inviter.Id, gift.OwnerId);
        Assert.Equal(50000L, gift.FixedMinor);
        Assert.Equal(1, issued);
        Assert.Equal(1, await verify.Set<VersionedPromotion>().CountAsync(p => p.OwnerId == inviter.Id));
    }

    [PostgresFact] public Task EligibleInvitationAfterNinetyNineOldNonRewardableTripsStillEarnsOnce() => A3World.Run(w => Backlog(w, 99));
    [PostgresFact] public Task EligibleInvitationAfterOneHundredOldNonRewardableTripsStillEarnsOnce() => A3World.Run(w => Backlog(w, 100));
}
