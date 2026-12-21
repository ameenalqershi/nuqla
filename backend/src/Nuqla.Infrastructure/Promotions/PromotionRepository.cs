using System.Data;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.Infrastructure.Promotions;

/// <summary>Use the same scoped DbContext as pricing, booking, IUnitOfWork and trip facts.
/// The explicit configuration must be activated by the shared integration owner.</summary>
public sealed class PromotionRepository(DbContext db, IRiderCouponTripFactsSource trips,
    ICouponQuoteFactsSource quotes, IServiceZoneCitySource? zones = null) : PromotionCatalogRepository(db), ICouponBookingRepository, ICouponCheckReader
{
    private readonly IServiceZoneCitySource zones = zones ?? new ServiceZoneCitySource(db);

    private IQueryable<CouponRedemption> Redemptions => Context.Set<CouponRedemption>().AsNoTracking();

    public async Task<CouponBookingSnapshot?> LockAndReadAsync(Guid riderId, Guid quoteId, string code,
        Guid pickupZoneId, CancellationToken ct)
    {
        await LockAsync(ct);
        return await ReadFactsAsync(riderId, quoteId, code, pickupZoneId, ct);
    }

    public async Task StageRedemptionAsync(CouponRedemption redemption, CancellationToken ct)
    {
        await LockAsync(ct);
        var pending = Pending();
        if (await Redemptions.AnyAsync(x => x.QuoteId == redemption.QuoteId || x.BookingId == redemption.BookingId ||
                (redemption.ClaimsFirstTrip && x.ClaimsFirstTrip && x.RiderId == redemption.RiderId), ct) ||
            pending.Any(x => x.QuoteId == redemption.QuoteId || x.BookingId == redemption.BookingId ||
                (redemption.ClaimsFirstTrip && x.ClaimsFirstTrip && x.RiderId == redemption.RiderId)))
            throw new AppFault(409, "state_conflict", "القسيمة مستخدمة بالفعل");
        Context.Add(redemption);
    }

    public async Task<CouponCheckSnapshot?> ReadAsync(Guid riderId, string code, Guid? quoteId, CancellationToken ct)
    {
        // Preview is nonbinding: read pricing before taking the promotions lock.
        var quote = quoteId is Guid id ? await quotes.ReadOwnedAsync(riderId, id, ct) : null;
        await using var tx = await Context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await LockAsync(ct);
        var facts = await ReadFactsAsync(riderId, quoteId, code, quote?.ZoneId, ct);
        await tx.CommitAsync(ct);
        if (facts is null) return null;
        if (quote is not null && facts.QuoteAlreadyRedeemed) quote = quote with { AlreadyRedeemed = true };
        return new CouponCheckSnapshot(facts.Promotion.Terms, facts.Account, quote, facts.FirstTripAlreadyClaimed, facts.TripCityId);
    }

    private async Task<CouponBookingSnapshot?> ReadFactsAsync(Guid riderId, Guid? quoteId, string code, Guid? pickupZoneId, CancellationToken ct)
    {
        var promotion = await Catalog.SingleOrDefaultAsync(x => x.Code == code && (x.OwnerId == null || x.OwnerId == riderId), ct);
        if (promotion is null) return null;
        var trip = await trips.ReadAsync(riderId, ct);
        if (trip.RiderId != riderId || trip.CompletedTrips < 0)
            throw new AppFault(503, "storage_unavailable", "تعذر التحقق من أهلية القسيمة");
        var pending = Pending();
        var applied = Redemptions.Where(x => x.PromotionId == promotion.Id);
        var total = checked(await applied.CountAsync(ct) + pending.Count(x => x.PromotionId == promotion.Id));
        var owned = checked(await applied.CountAsync(x => x.RiderId == riderId, ct) +
            pending.Count(x => x.PromotionId == promotion.Id && x.RiderId == riderId));
        var claimed = trip.FirstTripUnavailable ||
            await Redemptions.AnyAsync(x => x.RiderId == riderId && x.ClaimsFirstTrip, ct) ||
            pending.Any(x => x.RiderId == riderId && x.ClaimsFirstTrip);
        var redeemed = quoteId is Guid id && (await Redemptions.AnyAsync(x => x.QuoteId == id, ct) ||
            pending.Any(x => x.QuoteId == id));
        // The trip's city is the city of its pickup zone.
        var city = pickupZoneId is Guid zone ? await zones.CityOfAsync(zone, ct) : null;
        return new CouponBookingSnapshot(promotion, new CouponAccountFacts(riderId, trip.CompletedTrips, total, owned),
            redeemed, claimed, city);
    }

    private CouponRedemption[] Pending() => Context.ChangeTracker.Entries<CouponRedemption>()
        .Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();

}

/// <summary>Service zone to city from the shared geography storage; unknown without it.</summary>
public sealed class ServiceZoneCitySource(DbContext db) : IServiceZoneCitySource
{
    public async Task<Guid?> CityOfAsync(Guid zoneId, CancellationToken ct) =>
        db.Model.FindEntityType(typeof(ServiceZoneRow)) is null ? null :
            await db.Set<ServiceZoneRow>().AsNoTracking().Where(z => z.Id == zoneId).Select(z => (Guid?)z.CityId).SingleOrDefaultAsync(ct);
}
