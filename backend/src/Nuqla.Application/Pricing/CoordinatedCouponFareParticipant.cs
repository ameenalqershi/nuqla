using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

/// <summary>Qualification candidate only. Caller owns a READ COMMITTED transaction.
/// Gross quote and immutable coupon binding are staged together in pricing -> promotions
/// lock order. This does not determine financial funding, register a public route, or
/// replace TRP-01 booking. All booking paths must enforce binding before activation.</summary>
public sealed class CoordinatedCouponFareParticipant(PricingService pricing,
    PersistedCouponBookingParticipant coupons)
{
    public async Task<(FareQuote Quote, QuotedCoupon Binding)> StageIssueAsync(AuthenticatedActor actor,
        ResolvedFareContext context, string code, TimeSpan lifetime, TimeSpan maximumRouteAge, CancellationToken ct)
    {
        return await pricing.StageVerifiedIssueWithCouponAsync(actor, context, lifetime, maximumRouteAge,
            quote => coupons.BindForIssueAsync(actor, Facts(quote), code, ct), ct);
    }

    public async Task<(FareQuote Quote, CouponConsumptionReceipt Redemption)> StageBookingAsync(AuthenticatedActor actor,
        Guid quoteId, Guid bookingId, ResolvedFareContext current, int passengers, TimeSpan maximumRouteAge,
        CancellationToken ct)
    {
        return await pricing.ConsumeVerifiedWithCouponAsync(actor, quoteId, bookingId, current,
            passengers, maximumRouteAge, ct);
    }

    // Application integration boundary, not a public HTTP operation.
    // Keeps the underlying pricing staging method internal.
    public async Task<(FareQuote Quote, CouponConsumptionReceipt Redemption)> StageAssignedBookingAsync(
        AuthenticatedActor actor, Guid quoteId, Guid bookingId, ResolvedFareContext current,
        int passengers, TimeSpan maximumRouteAge,
        Func<FareQuote, CancellationToken, Task> stageAssignment, CancellationToken ct)
    {
        var result = await pricing.StageVerifiedAssignmentAsync(actor, quoteId, bookingId, current,
            passengers, maximumRouteAge, true, stageAssignment, ct);
        return (result.Quote, result.Coupon!);
    }

    private static TrustedCouponQuote Facts(FareQuote quote) =>
        new(quote.Id, quote.RiderId, quote.AmountMinorUnits, quote.Currency, quote.ExpiresAt);
}
