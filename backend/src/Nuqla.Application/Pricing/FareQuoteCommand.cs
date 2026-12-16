using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Pricing;

/// <summary>Trusted MAP/CAP facts, never deserialized from a rider's request.</summary>
public sealed record VerifiedQuoteInput(ResolvedFareContext Fare, string CategoryName,
    int PickupEtaMinSeconds, int PickupEtaMaxSeconds);

/// <summary>Internal quoteFare command. The existing idempotency store commits the
/// quote and exact response together. Replays do not re-call maps or fleet.
/// No public registration until authoritative providers and policy are qualified.</summary>
public sealed class FareQuoteCommand(PricingService pricing, IIdempotentCommand commands)
{
    public Task<FareQuote> ExecuteAsync(AuthenticatedActor actor, string key, FareRequest request,
        Func<CancellationToken, Task<VerifiedQuoteInput>> resolve, TimeSpan lifetime,
        TimeSpan maximumRouteAge, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        if (request.Pickup is null || request.Destination is null ||
            request.Pickup.Id == Guid.Empty || request.Destination.Id == Guid.Empty ||
            request.Pickup.Id == request.Destination.Id ||
            request.CategoryId is not { } category || category == Guid.Empty ||
            lifetime <= TimeSpan.Zero || maximumRouteAge <= TimeSpan.Zero)
            throw AppFault.Invalid("بيانات تقدير الأجرة غير صحيحة");
        // Coupon issuance needs persisted binding and approved funding rules.
        if (request.CouponCode is not null)
            throw new AppFault(409, "state_conflict", "تقدير القسيمة غير متاح");
        return commands.ExecuteAsync(actor.Id, "quoteFare", key, request,
            "pricing:quote-request:" + actor.Id, async () =>
            {
                // Resolve under the per-rider request lock, not the global tariff lock.
                // Only a fresh command calls the providers; replay reads the stored response.
                var input = await resolve(ct);
                if (input.Fare.PickupId != request.Pickup.Id ||
                    input.Fare.DestinationId != request.Destination.Id ||
                    input.Fare.CategoryId != category || input.Fare.AvailabilityValidUntil is null ||
                    string.IsNullOrWhiteSpace(input.CategoryName) ||
                    input.PickupEtaMinSeconds <= 0 ||
                    input.PickupEtaMaxSeconds < input.PickupEtaMinSeconds ||
                    (input.Fare.Presentation is { } p && (p.CategoryName != input.CategoryName ||
                        p.PickupEtaMinSeconds != input.PickupEtaMinSeconds || p.PickupEtaMaxSeconds != input.PickupEtaMaxSeconds)))
                    throw new AppFault(409, "state_conflict", "تعذر التحقق من بيانات العرض");
                var quote = await pricing.StageVerifiedIssueAsync(actor, input.Fare, lifetime, maximumRouteAge, ct);
                return new FareQuote(quote.Id, quote.CategoryId, input.CategoryName, quote.Seats,
                    new Money(quote.AmountMinorUnits, quote.Currency), quote.DistanceMeters, quote.DurationSeconds,
                    input.PickupEtaMinSeconds, input.PickupEtaMaxSeconds, true, quote.ExpiresAt, quote.TariffVersion);
            }, ct);
    }
}
