using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Safety;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Safety;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Safety;

/// <summary>Where shared links point and how long one may live.</summary>
public sealed record TripSharePolicy(Uri Page, TimeSpan Lifetime);

/// <summary>Temporary public links to one running trip. The link holds a random token
/// after the # sign, so it never reaches a web server log. Anyone with the link sees
/// the trip state and place only: no name, phone, plate, price or trip number.</summary>
public sealed class TripShareService(NuqlaDbContext db, ITrackingRepository tracking, LocationAcceptancePolicy freshness,
    TripSharePolicy policy, TimeProvider clock)
{
    private const int MaximumLinks = 5;
    private readonly EfTripShareGrantStore _store = new(db);

    public async Task<ShareLink> ShareAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct)
    {
        await using var tx = await BeginAsync(actor, tripId, ct);
        var trip = await OwnedAsync(actor, tripId, ct);
        if (!Running(trip.Status)) throw new AppFault(409, "state_conflict", "المشاركة متاحة بعد تعيين الكابتن وحتى نهاية الرحلة");
        var now = Now();
        // A repeated request makes another link, since the first one is never stored. The oldest make room, by the
        // order they were made in: two may share an instant, and a clock may go back.
        var live = db.Set<TripShareGrant>().Where(g => g.TripId == tripId && g.IssuerId == actor.Id && g.RevokedAt == null);
        var old = await live.OrderByDescending(g => EF.Property<long>(g, TripShareGrantMapping.Sequence)).Skip(MaximumLinks - 1).Select(g => g.Id).ToListAsync(ct);
        if (old.Count > 0) await live.Where(g => old.Contains(g.Id)).ExecuteUpdateAsync(s => s.SetProperty(g => g.RevokedAt, g => (DateTimeOffset?)(g.CreatedAt > now ? g.CreatedAt : now)), ct);
        var grant = TripShareGrant.Issue(tripId, actor.Id, now, now + policy.Lifetime, policy.Lifetime, out var token);
        await _store.StageAsync(grant, ct);
        await tx.CommitAsync(ct);
        return new(policy.Page.AbsoluteUri + "#" + token, grant.ExpiresAt);
    }

    public async Task RevokeAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct)
    {
        await using var tx = await BeginAsync(actor, tripId, ct);
        // No trip check: a captain who left the trip may still stop a link they made.
        await _store.RevokeUnderLockAsync(tripId, actor.Id, Now(), ct);
        await tx.CommitAsync(ct);
    }

    public async Task<SharedTripSnapshot> ResolveAsync(string? token, CancellationToken ct)
    {
        if (await _store.FindCandidateAsync(token, ct) is not { } candidate) throw Ended();
        await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(candidate.TripId), ct);
        var now = clock.GetUtcNow();
        var trip = await db.Set<TripLifecycle>().AsNoTracking().SingleAsync(t => t.Id == candidate.TripId, ct);
        var grant = await _store.ReadUnderTripLockAsync(candidate.TripId, token, ct);
        // A captain who lost the trip no longer shares it.
        if (grant is null || !grant.CanResolve(trip.Id, token, now, grant.IssuerId == trip.RiderId || grant.IssuerId == trip.CaptainId)) throw Ended();
        if (trip.Status == TripLifecycleStatus.Searching)
            throw new AppFault(409, "state_conflict", "يجري البحث عن كابتن آخر لهذه الرحلة");
        GeoPoint? place = null;
        if (Running(trip.Status) && trip.CaptainId is { } captain && await tracking.GetLatestAsync(captain, ct) is { } seen &&
            seen.RecordedAt >= trip.AssignedAt && freshness.Evaluate(seen, now) == LocationDecision.Accepted)
            place = new(seen.Point.Latitude, seen.Point.Longitude);
        // After the trip only its end is shown, so the family knows it finished.
        return new(Name(trip.Status), trip.UpdatedAt, grant.ExpiresAt, place,
            Running(trip.Status) ? new(trip.DestinationLatitude, trip.DestinationLongitude) : null);
    }

    private async Task<IWorkTransaction> BeginAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct)
    {
        if (actor.Role is not ("rider" or "captain")) throw AppFault.Forbidden();
        if (tripId == Guid.Empty) throw AppFault.Invalid("معرف الرحلة غير صحيح");
        var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId), ct);
        try { await SafetyActor.RequireAsync(db, clock, actor, ct); return tx; }
        catch { await tx.DisposeAsync(); throw; }
    }

    private async Task<TripLifecycle> OwnedAsync(AuthenticatedActor actor, Guid id, CancellationToken ct) =>
        await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t => t.Id == id &&
            (actor.Role == "rider" ? t.RiderId == actor.Id : t.CaptainId == actor.Id), ct) ?? throw AppFault.Missing();

    private DateTimeOffset Now() { var now = clock.GetUtcNow(); return now.AddTicks(-(now.UtcTicks % 10)); }

    private static bool Running(TripLifecycleStatus s) => s is TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving or
        TripLifecycleStatus.Arrived or TripLifecycleStatus.InProgress;

    private static string Name(TripLifecycleStatus s) => s switch
    {
        TripLifecycleStatus.Assigned => "assigned", TripLifecycleStatus.Arriving => "arriving", TripLifecycleStatus.Arrived => "arrived",
        TripLifecycleStatus.InProgress => "inProgress", TripLifecycleStatus.Completed => "completed",
        TripLifecycleStatus.Cancelled => "cancelled", TripLifecycleStatus.NoShow => "noShow", _ => throw new InvalidOperationException()
    };

    private static AppFault Ended() => new(410, "share_expired_or_revoked", "انتهت المشاركة أو أوقفها صاحبها");
}
