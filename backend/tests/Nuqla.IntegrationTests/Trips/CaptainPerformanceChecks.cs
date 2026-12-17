using Nuqla.Application.Administration;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.IntegrationTests.Trips;

/// <summary>What the captain reads about their own work, on the trips of the cash journey:
/// two finished cash trips, one finished trip paid otherwise and one still running.</summary>
internal static class CaptainPerformanceChecks
{
    public static async Task RunAsync(Func<NuqlaDbContext> open, TimeProvider clock, AuthenticatedActor captain, AuthenticatedActor staff, Guid paid, Guid waiting, Guid running)
    {
        async Task<T> Work<T>(Func<CaptainPerformanceService, Task<T>> act)
        {
            await using var db = open();
            return await act(new(db, clock, new CashEarningsPolicy(Guid.NewGuid(), 1, 7, TimeSpan.FromSeconds(20))));
        }
        async Task<TripFinancialSummary> Money(AuthenticatedActor who, Guid trip) { await using var db = open(); return await new TripReadService(db, clock).GetFinancialSummaryAsync(who, trip, default); }
        async Task Refused<T>(int status, Func<Task<T>> act) => Assert.Equal(status, (await Assert.ThrowsAsync<AppFault>(act)).Status);

        var money = await Money(captain, paid);
        Assert.Equal((660, 660), (money.Fare.MinorUnits, money.CashCollected.MinorUnits));
        Assert.Equal(money.Fare.MinorUnits, money.Commission.MinorUnits + money.NetEarnings.MinorUnits);
        Assert.Equal((2500, 60), (money.DistanceMeters, money.DurationSeconds));
        Assert.Equal(0, (await Money(captain, waiting)).CashCollected.MinorUnits);
        await Refused(409, () => Money(captain, running));
        await Refused(403, () => Money(staff, paid));
        await Refused(404, () => Money(captain, Guid.NewGuid()));

        var week = await Work(s => s.ReadAsync(captain, null, null, default));
        Assert.Equal(7, week.Daily.Count);
        Assert.Equal(3, week.Daily.Sum(d => d.Value));
        // The level counts the trips of 30 days together with the rating, and a new captain starts at bronze.
        Assert.Equal(("bronze", 50), (week.Tier, week.NextTierTrips)); Assert.InRange(week.TierTrips ?? -1, 0, 3);
        Assert.Equal(("bronze", (int?)50), CaptainLevels.Initial.Of(500, null)); Assert.Equal(("silver", (int?)120), CaptainLevels.Initial.Of(130, 4.5));
        Assert.Equal(("gold", (int?)200), CaptainLevels.Initial.Of(199, 4.9)); Assert.Equal(("platinum", (int?)null), CaptainLevels.Initial.Of(200, 4.8));
        Assert.Equal((10000, 0), (week.CompletionBasisPoints, week.CancellationBasisPoints));
        // No offer was ever sent and there is no earlier week: both are missing, not zero.
        Assert.Null(week.AcceptanceBasisPoints); Assert.Null(week.AcceptanceChangeBasisPoints); Assert.Null(week.CancellationChangeBasisPoints);
        Assert.Equal(week.TodayTrips * money.NetEarnings.MinorUnits, week.TodayNet.MinorUnits);
        Assert.InRange(week.TodayTrips, 0, 2);
        await Refused(403, () => Work(s => s.ReadAsync(staff, null, null, default)));
        await Refused(400, () => Work(s => s.ReadAsync(captain, clock.GetUtcNow(), null, default)));

        // Still on the first shift.
        await Refused(404, () => Work(s => s.LastShiftAsync(captain, default)));
        DutyObservation first;
        await using (var db = open())
        {
            first = await db.Set<DutyObservation>().AsNoTracking().Where(o => o.CaptainId == captain.Id).OrderByDescending(o => o.Version).FirstAsync();
            await using var tx = await db.Database.BeginTransactionAsync();
            // History is written only by the duty itself; this fixture adds later days to it.
            await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role=replica");
            foreach (var (step, state, after) in new[] { (1, "Offline", 60), (2, "Online", 70), (3, "Break", 80), (4, "Offline", 130), (5, "Offline", 140) })
            {
                var at = first.ObservedAt.AddSeconds(after); DateTimeOffset? beat = state == "Offline" ? null : at;
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO fleet.duty_observations (\"CaptainId\",\"Version\",\"State\",\"ObservedAt\",\"LastHeartbeat\",\"Baseline\") VALUES ({captain.Id},{first.Version + step},{state},{at},{beat},false)");
            }
            await tx.CommitAsync();
        }
        var shift = await Work(s => s.LastShiftAsync(captain, default));
        Assert.Equal((first.ObservedAt.AddSeconds(70), first.ObservedAt.AddSeconds(130)), (shift.From, shift.To));
        // Ten seconds of work and a break: less than a minute, and no trip inside it.
        Assert.Equal((0, 0, 0L), (shift.OnlineMinutes, shift.TripCount, shift.Earnings.MinorUnits));
        await Refused(403, () => Work(s => s.LastShiftAsync(staff, default)));
    }
}
