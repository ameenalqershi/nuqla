using Nuqla.Application.Promotions;

namespace Nuqla.Application.Pricing;

/// <summary>Qualification-only adapter; registration awaits serial integration.</summary>
public sealed class CouponQuoteFactsAdapter(CouponFareFactsReader reader) : ICouponQuoteFactsSource
{
    public async Task<CouponQuoteFacts?> ReadOwnedAsync(Guid riderId, Guid quoteId, CancellationToken ct)
    {
        var facts = await reader.ReadOwnedAsync(riderId, quoteId, ct);
        return facts is null ? null : new CouponQuoteFacts(facts.QuoteId, facts.RiderId,
            facts.ExpiresAt, facts.GrossFareMinor, facts.Currency, false, facts.ZoneId);
    }
}
