using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Pricing;

/// <summary>Internal quoteFareOptions participant. Only trusted MAP/CAP-resolved
/// available categories are supplied, never a client-authored list. No synthetic
/// fare, ETA or geometry. Bounded set is a caller-approved policy, not an
/// exhaustive fleet guarantee. Coupons remain gated. No production registration.</summary>
public sealed class FareOptionsService(PricingService pricing)
{
    public async Task<FareOptions> IssueAsync(AuthenticatedActor actor, FareRequest request,
        Func<CancellationToken, Task<IReadOnlyList<VerifiedQuoteInput>>> resolve,
        int maximumOptions, TimeSpan lifetime, TimeSpan maximumRouteAge, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        if (request.Pickup is null || request.Destination is null ||
            request.Pickup.Id == Guid.Empty || request.Destination.Id == Guid.Empty ||
            request.Pickup.Id == request.Destination.Id || request.CategoryId == Guid.Empty ||
            maximumOptions is < 1 or > 100 || lifetime <= TimeSpan.Zero || maximumRouteAge <= TimeSpan.Zero)
            throw AppFault.Invalid("بيانات تقدير الأجرة غير صحيحة");
        if (request.CouponCode is not null)
            throw new AppFault(409, "state_conflict", "تقدير القسيمة غير متاح");

        // The provider must return a bounded, coherent set of canonical route facts.
        // Resolve before taking the global tariff lock, not once per database write.
        var inputs = (await resolve(ct)).ToArray();
        if (inputs.Length > maximumOptions || inputs.Select(i => i.Fare.CategoryId).Distinct().Count() != inputs.Length ||
            inputs.Any(i => i.Fare.PickupId != request.Pickup.Id ||
                i.Fare.DestinationId != request.Destination.Id || i.Fare.CategoryId == Guid.Empty ||
                (request.CategoryId is Guid category && i.Fare.CategoryId != category) ||
                string.IsNullOrWhiteSpace(i.CategoryName) || i.PickupEtaMinSeconds <= 0 ||
                i.PickupEtaMaxSeconds < i.PickupEtaMinSeconds || i.Fare.Evidence is null || i.Fare.AvailabilityValidUntil is null ||
                (i.Fare.Presentation is { } p && (p.CategoryName != i.CategoryName ||
                    p.PickupEtaMinSeconds != i.PickupEtaMinSeconds || p.PickupEtaMaxSeconds != i.PickupEtaMaxSeconds))))
            throw new AppFault(409, "state_conflict", "تعذر التحقق من خيارات السعر");
        if (inputs.Length == 0) return new FareOptions([]);
        var first = inputs[0].Fare;
        var evidence = first.Evidence!;
        if (inputs.Any(i => i.Fare.ZoneId != first.ZoneId || i.Fare.DistanceMeters != first.DistanceMeters ||
            i.Fare.DurationSeconds != first.DurationSeconds || i.Fare.PeakApplies != first.PeakApplies ||
            i.Fare.Evidence!.PickupZoneId != evidence.PickupZoneId ||
            i.Fare.Evidence.PickupZoneVersion != evidence.PickupZoneVersion ||
            i.Fare.Evidence.PickupMultiplier != evidence.PickupMultiplier ||
            i.Fare.Evidence.DestinationMultiplier != evidence.DestinationMultiplier ||
            i.Fare.Evidence.CalculatedAt != evidence.CalculatedAt ||
            i.Fare.Evidence.DestinationZoneId != evidence.DestinationZoneId ||
            i.Fare.Evidence.DestinationZoneVersion != evidence.DestinationZoneVersion ||
            i.Fare.Evidence.PickupLatitude != evidence.PickupLatitude ||
            i.Fare.Evidence.PickupLongitude != evidence.PickupLongitude ||
            i.Fare.Evidence.DestinationLatitude != evidence.DestinationLatitude ||
            i.Fare.Evidence.DestinationLongitude != evidence.DestinationLongitude))
            throw new AppFault(409, "state_conflict", "خيارات السعر لا تشترك في مسار موثوق واحد");
        var quotes = await pricing.IssueVerifiedBatchAsync(actor, inputs.Select(i => i.Fare).ToArray(),
            lifetime, maximumRouteAge, ct);
        return new FareOptions(quotes.Select((quote, index) => new FareQuote(quote.Id, quote.CategoryId,
            inputs[index].CategoryName, quote.Seats, new Money(quote.AmountMinorUnits, quote.Currency),
            quote.DistanceMeters, quote.DurationSeconds, inputs[index].PickupEtaMinSeconds,
            inputs[index].PickupEtaMaxSeconds, true, quote.ExpiresAt, quote.TariffVersion)).ToArray());
    }
}
