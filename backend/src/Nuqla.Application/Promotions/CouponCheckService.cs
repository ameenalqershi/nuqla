using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;

namespace Nuqla.Application.Promotions;

/// <summary>ZoneId is the quoted trip's pickup zone.</summary>
public sealed record CouponQuoteFacts(Guid QuoteId, Guid OwnerId, DateTimeOffset ExpiresAt,
    long FareMinor, string Currency, bool AlreadyRedeemed, Guid ZoneId);
/// <summary>TripCityId is the city of the quote's pickup zone; null without a quote or for an unknown zone.</summary>
public sealed record CouponCheckSnapshot(PromotionTerms Terms, CouponAccountFacts Account, CouponQuoteFacts? Quote,
    bool FirstTripAlreadyClaimed, Guid? TripCityId);

/// <summary>Read consistent authoritative promotion, rider, trip and quote facts. Never use client prices.
/// Quote-less checks omit Quote; quote-specific reads must not disclose another rider's quote.
/// FareMinor is the gross, pre-discount amount. FirstTripAlreadyClaimed includes pending claims across campaigns.</summary>
public interface ICouponCheckReader
{
    Task<CouponCheckSnapshot?> ReadAsync(Guid riderId, string code, Guid? quoteId, CancellationToken ct);
}

/// <summary>Read-only eligibility. This service never reserves or settles a coupon.</summary>
public sealed class CouponCheckService(ICouponCheckReader reader, TimeProvider clock, DiscountRounding rounding)
{
    public async Task<CouponResult> CheckAsync(AuthenticatedActor actor, CouponCheck request, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Trim().Length > 128 || request.QuoteId == Guid.Empty)
            throw AppFault.Invalid("بيانات القسيمة غير صحيحة");
        var code = request.Code.Trim();
        var snapshot = await reader.ReadAsync(actor.Id, code, request.QuoteId, ct);
        if (snapshot is null) return new CouponResult(false, ReasonCode: "coupon_not_found");
        if (snapshot.Account.ActorId != actor.Id) throw AppFault.Forbidden();
        CouponFactsGuard.RequireConsistentCounts(snapshot.Account);
        var now = clock.GetUtcNow();
        CouponDecision decision;
        if (request.QuoteId is null)
            decision = CouponPolicy.EvaluateEligibility(snapshot.Terms, code, snapshot.Account, now);
        else
        {
            var quote = snapshot.Quote;
            // A missing or foreign quote produces the same response.
            if (quote is null || quote.QuoteId != request.QuoteId || quote.OwnerId != actor.Id)
                return new CouponResult(false, ReasonCode: "quote_not_found");
            if (quote.Currency != "YER")
                return new CouponResult(false, ReasonCode: "currency_mismatch");
            if (quote.FareMinor < 0) throw CouponFactsGuard.Unavailable();
            decision = CouponPolicy.Evaluate(snapshot.Terms, code,
                new CouponContext(actor.Id, quote.QuoteId, quote.OwnerId, PromotionTimestamp.Persisted(quote.ExpiresAt), quote.FareMinor,
                    snapshot.Account.CompletedTrips, snapshot.Account.TotalRedemptions,
                    snapshot.Account.ActorRedemptions, quote.AlreadyRedeemed, snapshot.TripCityId), now, rounding);
        }
        if (decision.Eligible && snapshot.Terms.Eligibility == PromotionEligibility.FirstTrip && snapshot.FirstTripAlreadyClaimed)
            return new CouponResult(false, ReasonCode: "coupon_ineligible");
        return new CouponResult(decision.Eligible,
            decision.DiscountMinor is long amount ? new Money(amount, "YER") : null, decision.ReasonCode);
    }
}
