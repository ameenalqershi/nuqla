using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Administration;
using Nuqla.Application.Finance;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>A first-trip offer is for a rider with no trip that is running or completed.</summary>
public sealed class RiderCouponTripFactsSource(NuqlaDbContext db) : IRiderCouponTripFactsSource
{
    public async Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct)
    {
        var trips = db.Set<TripLifecycle>().AsNoTracking().Where(t => t.RiderId == riderId);
        return new(riderId, await trips.CountAsync(t => t.Status == TripLifecycleStatus.Completed, ct),
            await trips.AnyAsync(t => t.Status != TripLifecycleStatus.Cancelled && t.Status != TripLifecycleStatus.NoShow, ct));
    }
}

/// <summary>The weekly goal of the current settlement week, counted exactly as the
/// settlement counts it: cash trips whose payment the captain confirmed.</summary>
public sealed class WeeklyGoalReader(NuqlaDbContext db, TimeProvider clock, CashWeeklyGoal? configured = null,
    CashSettlementWeek? week = null, IServiceSettings? settings = null) : IIncentiveReader
{
    public async Task<IReadOnlyList<IncentiveSnapshot>> ListAsync(Guid captainId, Guid? after, int take, CancellationToken ct)
    {
        if (after is not null || take < 1) return [];
        var now = clock.GetUtcNow();
        if (await settings.GoalAsync(configured, week, week?.StartOf(now) ?? now, ct) is not { } goal) return [];
        var (from, to) = goal.Period(now);
        var trips = await db.Set<TripLifecycle>().AsNoTracking().Where(t => t.CaptainId == captainId &&
                t.Status == TripLifecycleStatus.Completed && t.PaymentMethodId == InitialCashPolicy.MethodId &&
                t.CashConfirmedAt >= from && t.CashConfirmedAt < to)
            .OrderBy(t => t.CashConfirmedAt).Take(goal.Trips)
            .Select(t => new CompletedTripFact(t.Id, captainId, t.CashConfirmedAt!.Value)).ToListAsync(ct);
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("weekly-goal:" + from.ToUnixTimeSeconds())).AsSpan(0, 16));
        return [new(captainId, new IncentiveCampaign(id, "هدف الأسبوع", from, to, goal.Trips, goal.RewardMinor), trips, null)];
    }
}

/// <summary>Creates the rider's permanent invitation code the first time it is opened.
/// The address is always the configured one, also after the domain changes.</summary>
public sealed class RiderInvitationReader(NuqlaDbContext db, ReferralProfileStore profiles,
    ReferralProvisioningParticipant provisioning, ReferralSharePolicy share) : IReferralReader
{
    public async Task<ReferralProfile?> ReadAsync(Guid riderId, CancellationToken ct)
    {
        var profile = await profiles.ReadAsync(riderId, ct);
        if (profile is null)
        {
            await using var tx = await new EfUnitOfWork(db).BeginAsync(EngagementRepository.LockKey, ct);
            profile = await provisioning.EnsureProfileAsync(riderId, ct);
            await tx.CommitAsync(ct);
        }
        return profile with { ShareUrl = share.Link(profile.Code) };
    }
}
