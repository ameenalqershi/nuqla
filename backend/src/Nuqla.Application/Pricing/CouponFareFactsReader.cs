using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

/// <summary>Immutable pre-discount facts for a nonbinding promotion preview.
/// Do not use this snapshot to reserve a discount or authorize booking.
/// No pricing write lock is acquired; booking revalidates separately under its caller transaction.</summary>
public sealed record CouponFareFacts(Guid QuoteId, Guid RiderId, long GrossFareMinor,
    string Currency, DateTimeOffset ExpiresAt, Guid ZoneId);

public sealed class CouponFareFactsReader(IPricingRepository repository, TimeProvider clock)
{
    public async Task<CouponFareFacts?> ReadOwnedAsync(Guid riderId, Guid quoteId, CancellationToken ct)
    {
        if (riderId == Guid.Empty || quoteId == Guid.Empty) return null;
        var quote = await repository.FindQuoteAsync(riderId, quoteId, ct);
        if (quote is null || quote.RiderId != riderId || quote.Id != quoteId ||
            quote.ConsumedBookingId.HasValue || quote.RouteEvidence is null)
            return null;
        var now = clock.GetUtcNow();
        if (now < quote.IssuedAt || now >= quote.ExpiresAt) return null;
        // A superseded or disabled tariff is no longer suitable even for a preview.
        var tariff = await repository.EffectiveAsync(quote.ZoneId, quote.CategoryId, now, ct);
        if (tariff is null || !quote.CanBook(riderId, quote.PickupId, quote.DestinationId,
            quote.ZoneId, quote.CategoryId, 1, quote.Seats, tariff, now))
            return null;
        return new(quote.Id, quote.RiderId, quote.AmountMinorUnits, FareTariff.Currency, quote.ExpiresAt, quote.ZoneId);
    }
}
