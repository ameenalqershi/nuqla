using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Promotions;
using Nuqla.IntegrationTests.Coverage;

namespace Nuqla.IntegrationTests.Promotions;

public sealed class InvitationRewardTests
{
    /// <summary>Friends who travelled before an amount was set earn nothing, however many they are,
    /// and never keep later ones waiting. One pass issues at most a hundred rewards.</summary>
    [PostgresFact]
    public Task FriendsWhoEarnedNothingNeverHideThoseWhoDid() => A3World.Run(async w =>
    {
        const int before = 130, after = 101;
        var set = w.Clock.Now.AddMinutes(-30);
        await using (var db = w.Db())
        {
            var tariff = await db.Set<FareTariff>().AsNoTracking().SingleAsync();
            db.Add(new ReferralProfile(w.Rider.Id, "BACKLOG", "https://example.invalid/backlog"));
            db.Add(new SettingRevision("invitation.reward", 2, "50000", w.First.Id, set));
            for (var i = 0; i < before + after; i++)
            {
                var at = i < before ? set.AddMinutes(-10).AddSeconds(i) : set.AddMinutes(1).AddSeconds(i);
                var friend = new UserAccount(Guid.NewGuid(), $"+96779{i:0000000}", "rider", at.AddMinutes(-5));
                var quote = FareCalculator.Issue(friend.Id, Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
                quote.BindRouteEvidence(new(tariff.ZoneId, 1, 10000, tariff.ZoneId, 1, 10000, 1, 15.35, 44.2, 15.4, 44.3, at));
                var shown = new FareQuotePresentation(quote, new(new(quote.PickupId, "من", "من", 15.35, 44.2), new(quote.DestinationId, "إلى", "إلى", 15.4, 44.3), "اقتصادي", 35, 60));
                var id = Guid.NewGuid();
                quote.MarkConsumed(id, at.AddSeconds(1));
                var trip = TripLifecycle.CreateSearching(id, friend.Id, InitialCashPolicy.MethodId, quote);
                trip.Assign(1, w.Captain.Id, Guid.NewGuid(), at.AddSeconds(2));
                trip.MarkArrived(2, w.Captain.Id, at.AddSeconds(3));
                trip.MarkStarted(3, w.Captain.Id, at.AddSeconds(4));
                trip.MarkCompleted(4, w.Captain.Id, new(id, 4, Guid.NewGuid(), Guid.NewGuid(), 2500, 60, false, at.AddSeconds(94)), tariff, at.AddSeconds(94));
                db.AddRange(friend, ReferralAttribution.Create(w.Rider.Id, friend.Id, friend.CreatedAt, friend.CreatedAt, TimeSpan.FromDays(1)), quote, shown, trip);
            }
            await db.SaveChangesAsync();
        }
        async Task<int> Reward()
        {
            await using var scope = w.App.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<InvitationService>().RewardAsync(default);
        }
        Assert.Equal(100, await Reward());
        Assert.Equal(1, await Reward());
        Assert.Equal(0, await Reward());
        await using var check = w.Db();
        var gifts = await check.Set<VersionedPromotion>().Where(p => p.OwnerId == w.Rider.Id).ToListAsync();
        Assert.Equal(after, gifts.Count);
        Assert.All(gifts, g => Assert.Equal(50000L, g.FixedMinor));
        var friends = await check.Set<UserAccount>().Where(a => a.CreatedAt >= set.AddMinutes(-4)).Select(a => a.Id).ToListAsync();
        Assert.All(gifts, g => Assert.Contains(g.Id, friends));
    });
}
