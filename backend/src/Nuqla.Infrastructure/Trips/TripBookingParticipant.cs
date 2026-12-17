using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Trips;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Stages real PRC quote consumption and a durable searching trip in
/// the same scoped DbContext and caller-owned transaction. No activation,
/// payment settlement, independent commit or default payment authority.</summary>
public sealed class TripBookingParticipant(NuqlaDbContext db, PricingService pricing,
    ITripBookingPaymentAuthority payments, TimeProvider clock,
    CoordinatedCouponFareParticipant? coupons = null) : ITripBookingParticipant
{
    public Task<TripLifecycle> StagePlainBookingAsync(AuthenticatedActor actor, Guid tripId,
        Guid quoteId, Guid paymentMethodId, ResolvedFareContext current, TimeSpan maximumRouteAge,
        CancellationToken ct) => StageAsync(actor, tripId, quoteId, paymentMethodId, current, maximumRouteAge, null, 0, ct);

    public Task<TripLifecycle> StageCouponBookingAsync(AuthenticatedActor actor, Guid tripId,
        Guid quoteId, Guid paymentMethodId, ResolvedFareContext current, TimeSpan maximumRouteAge,
        string couponCode, long expectedDiscountMinor, CancellationToken ct) =>
        StageAsync(actor, tripId, quoteId, paymentMethodId, current, maximumRouteAge, couponCode, expectedDiscountMinor, ct);

    private async Task<TripLifecycle> StageAsync(AuthenticatedActor actor, Guid tripId,
        Guid quoteId, Guid paymentMethodId, ResolvedFareContext current, TimeSpan maximumRouteAge,
        string? couponCode, long expectedDiscountMinor, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty || actor.SessionId == Guid.Empty)
            throw AppFault.Forbidden();
        if (tripId == Guid.Empty || quoteId == Guid.Empty || paymentMethodId == Guid.Empty ||
            maximumRouteAge <= TimeSpan.Zero)
            throw AppFault.Invalid("بيانات الحجز غير صحيحة");

        await RequireBookingLockAsync(actor.Id, ct);
        await RequireLiveRiderAsync(actor, ct);
        if (!await payments.IsCashMethodAllowedAsync(actor,paymentMethodId,ct))
            throw AppFault.Forbidden();
        if (db.Set<TripLifecycle>().Local.Any(x => x.Id == tripId || x.QuoteId == quoteId) ||
            await db.Set<TripLifecycle>().AsNoTracking().AnyAsync(x => x.Id == tripId || x.QuoteId == quoteId,ct))
            throw new AppFault(409,"state_conflict","تم استخدام عرض السعر أو معرف الرحلة");

        if (db.Set<TripLifecycle>().Local.Any(x => x.RiderId == actor.Id &&
                x.Status is TripLifecycleStatus.Searching or TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving or TripLifecycleStatus.Arrived or TripLifecycleStatus.InProgress) ||
            await db.Set<TripLifecycle>().AsNoTracking().AnyAsync(x => x.RiderId == actor.Id &&
                (x.Status == TripLifecycleStatus.Searching || x.Status == TripLifecycleStatus.Assigned ||
                 x.Status == TripLifecycleStatus.Arriving || x.Status == TripLifecycleStatus.Arrived ||
                 x.Status == TripLifecycleStatus.InProgress),ct))
            throw new AppFault(409,"active_trip_exists","لديك رحلة نشطة بالفعل");
        var owned = await new PricingRepository(db).FindQuoteAsync(actor.Id,quoteId,ct) ?? throw AppFault.Missing();
        // Seats come from the persisted quote, not from the public booking DTO.
        FareQuote consumed;
        long discount = 0;
        if (couponCode is null)
            consumed = await pricing.ConsumeVerifiedForBookingAsync(actor,quoteId,tripId,
                current,owned.Seats,maximumRouteAge,ct);
        else
        {
            var used = await (coupons ?? throw new AppFault(409,"coupon_unavailable","القسائم غير متاحة حاليًا"))
                .StageNewCouponBookingAsync(actor,owned,tripId,couponCode,expectedDiscountMinor,current,owned.Seats,maximumRouteAge,ct);
            consumed = used.Quote;
            discount = used.Redemption.DiscountMinor;
        }
        db.ChangeTracker.DetectChanges();
        var entry = db.Entry(consumed);
        if (entry.State != EntityState.Modified ||
            entry.Property(x => x.ConsumedBookingId).OriginalValue is not null ||
            consumed.ConsumedBookingId != tripId || consumed.Id != quoteId ||
            consumed.RiderId != actor.Id || consumed.Seats != owned.Seats)
            throw new InvalidOperationException("Pricing must stage consumption in the same scoped context.");
        // Plain pricing consumption invokes the mandatory coupon guard, which refuses a
        // quote that already carries a coupon.
        await RequireLiveRiderAsync(actor,ct);
        var trip = TripLifecycle.CreateSearching(tripId,actor.Id,paymentMethodId,consumed,discount);
        db.Add(trip);
        return trip;
    }

    private async Task RequireLiveRiderAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var live = await (from session in db.Set<LoginSession>().AsNoTracking()
            join account in db.Set<UserAccount>().AsNoTracking() on session.ActorId equals account.Id
            where session.Id == actor.SessionId && session.ActorId == actor.Id &&
                session.RevokedAt == null && session.UsedAt == null &&
                session.CreatedAt <= now && session.AccessExpiresAt > now &&
                account.Role == "rider" && account.Status == "active"
            select session.Id).AnyAsync(ct);
        if (!live) throw AppFault.Forbidden();
    }

    private async Task RequireBookingLockAsync(Guid riderId,CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } tx ||
            tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("Booking requires a caller-owned READ COMMITTED transaction.");
        var key = TripBookingTransaction.LockKey(riderId);
        var held = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks WHERE locktype = 'advisory'
                AND pid = pg_backend_pid()
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND granted AND mode = 'ExclusiveLock' AND objsubid = 1
                AND classid::bigint = ((hashtextextended({key}, 0) >> 32) & 4294967295)
                AND objid::bigint = (hashtextextended({key}, 0) & 4294967295)
            ) AS "Value"
            """).SingleAsync(ct);
        if (!held) throw new InvalidOperationException("The rider booking lock must already be held.");
    }
}
