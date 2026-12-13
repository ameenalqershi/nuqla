namespace Nuqla.Application.Promotions;

/// <summary>Authoritative trip facts. The implementation must participate in the caller's
/// transaction and coordinate all bookings affecting first-trip eligibility. No default counts.</summary>
public sealed record RiderCouponTripFacts(Guid RiderId, int CompletedTrips, bool FirstTripUnavailable);
public interface IRiderCouponTripFactsSource
{
    Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct);
}

/// <summary>Read-only pricing source for non-binding preview. Return null for missing, foreign
/// or consumed quotes; use gross fare and do not acquire a pricing write lock.</summary>
public interface ICouponQuoteFactsSource
{
    Task<CouponQuoteFacts?> ReadOwnedAsync(Guid riderId, Guid quoteId, CancellationToken ct);
}
