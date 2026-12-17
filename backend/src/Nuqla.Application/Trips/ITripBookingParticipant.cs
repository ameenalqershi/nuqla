using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Trips;

namespace Nuqla.Application.Trips;

/// <summary>Booking must acquire this rider resource after idempotency and before
/// pricing, promotion, fleet and geography locks. No external I/O inside locks.</summary>
public static class TripBookingTransaction
{
    public static string LockKey(Guid riderId) =>
        riderId != Guid.Empty ? "trip-booking:" + riderId : throw new ArgumentException("Rider ID required.", nameof(riderId));
}

/// <summary>Required actual payment-method authority; no permissive default.
/// Called under the existing booking transaction before pricing consumption.
/// Must revalidate the exact rider, live session, enabled cash payment method
/// and applicable operating policy without external provider I/O. No commit.</summary>
public interface ITripBookingPaymentAuthority
{
    Task<bool> IsCashMethodAllowedAsync(AuthenticatedActor actor, Guid paymentMethodId, CancellationToken ct);
}

/// <summary>Trusted server participant, not a public request handler. Caller
/// owns idempotency, pre-resolved route and current category/availability facts,
/// transaction and commit. Cash bookings only. No client prices or seats.</summary>
public interface ITripBookingParticipant
{
    Task<TripLifecycle> StagePlainBookingAsync(AuthenticatedActor actor, Guid tripId, Guid quoteId,
        Guid paymentMethodId, ResolvedFareContext current, TimeSpan maximumRouteAge, CancellationToken ct);
    /// <summary>The same booking with a coupon: the discount is calculated here, under the
    /// promotions lock, and must equal what the rider was shown.</summary>
    Task<TripLifecycle> StageCouponBookingAsync(AuthenticatedActor actor, Guid tripId, Guid quoteId,
        Guid paymentMethodId, ResolvedFareContext current, TimeSpan maximumRouteAge, string couponCode,
        long expectedDiscountMinor, CancellationToken ct);
}
