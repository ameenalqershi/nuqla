using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

/// <summary>Integration candidate: consumes MAP-01/CAP-02 authoritative ports without
/// registering any public route. Timing/scan limits must come from approved policy.
/// Advisory availability is not a booking reservation; booking must revalidate under
/// coordinated module locks. Coupons and non-neutral/cross-zone pricing remain gated.</summary>
public sealed record CoordinatedFareContext(ResolvedFareContext Fare, string CategoryName,
    int PickupEtaMinSeconds, int PickupEtaMaxSeconds);

public sealed class CoordinatedFareContextResolver(IFareGeography geography,
    FleetDispatchService fleet, IFleetGeography pickupEstimates, TimeProvider clock)
{
    public async Task<CoordinatedFareContext> ResolveAsync(AuthenticatedActor actor, FareRequest request,
        int passengers, bool peakApplies, TimeSpan maximumRouteAge, TimeSpan presenceLimit,
        int scanLimit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role != "rider") throw AppFault.Forbidden();
        if (request.CategoryId is not { } categoryId || categoryId == Guid.Empty || passengers <= 0 ||
            maximumRouteAge <= TimeSpan.Zero || presenceLimit <= TimeSpan.Zero || scanLimit is < 1 or > 100)
            throw AppFault.Invalid("بيانات تقدير الأجرة غير صحيحة");
        if (request.CouponCode is not null)
            throw Conflict("تقدير القسيمة غير متاح قبل اعتماد سياسة الخصم");
        var category = await fleet.ResolveCategoryAsync(categoryId, passengers, ct);
        var route = await geography.ResolveAsync(request.Pickup, request.Destination, ct);
        return await ResolveMeasuredAsync(category, route, passengers, peakApplies, maximumRouteAge,
            presenceLimit, scanLimit, ct) ?? throw Conflict("لم يتم التحقق من توفر مركبة في نطاق البحث");
    }

    /// <summary>Bounded category discovery from the actual fleet catalog, with a single
    /// canonical route measurement. No assumption that the bounded candidate scan
    /// is exhaustive. All available options retain the same route evidence.</summary>
    public async Task<IReadOnlyList<VerifiedQuoteInput>> ResolveOptionsAsync(AuthenticatedActor actor,
        FareRequest request, IFleetCatalogStore catalog, int passengers, bool peakApplies,
        int maximumCategories, TimeSpan maximumRouteAge, TimeSpan presenceLimit, int scanLimit,
        CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role != "rider") throw AppFault.Forbidden();
        if (request.CategoryId == Guid.Empty || passengers <= 0 || maximumCategories is < 1 or > 100 ||
            maximumRouteAge <= TimeSpan.Zero || presenceLimit <= TimeSpan.Zero || scanLimit is < 1 or > 100)
            throw AppFault.Invalid("بيانات تقدير الأجرة غير صحيحة");
        if (request.CouponCode is not null)
            throw Conflict("تقدير القسيمة غير متاح قبل اعتماد سياسة الخصم");
        var categories = new List<FleetCategoryCapacity>();
        if (request.CategoryId is Guid selected)
            categories.Add(await fleet.ResolveCategoryAsync(selected, passengers, ct));
        else
        {
            var page = await catalog.CategoriesAsync(null, maximumCategories + 1, true, ct);
            if (page.Count > maximumCategories || page.Any(c => !c.Enabled || c.Id == Guid.Empty) ||
                page.Select(c => c.Id).Distinct().Count() != page.Count)
                throw Conflict("تجاوز نطاق الفئات المعتمد أو تغير الفهرس");
            foreach (var item in page.Where(c => c.Seats >= passengers))
                categories.Add(await fleet.ResolveCategoryAsync(item.Id, passengers, ct));
        }
        if (categories.Count == 0) return [];
        var route = await geography.ResolveAsync(request.Pickup, request.Destination, ct);
        var results = new List<VerifiedQuoteInput>();
        foreach (var category in categories)
        {
            var result = await ResolveMeasuredAsync(category, route, passengers, peakApplies,
                maximumRouteAge, presenceLimit, scanLimit, ct);
            if (result is not null)
                results.Add(new(result.Fare, result.CategoryName, result.PickupEtaMinSeconds, result.PickupEtaMaxSeconds));
        }
        // A later category lookup must not leave an earlier option stale.
        foreach (var category in categories)
            if (await fleet.ResolveCategoryAsync(category.Id, passengers, ct) != category)
                throw Conflict("تغيرت الفئة أثناء التقدير");
        if (results.Any(r => !r.Fare.Evidence!.IsFresh(clock.GetUtcNow(), maximumRouteAge)))
            throw Conflict("انتهت صلاحية قياس المسار");
        return results;
    }

    private async Task<CoordinatedFareContext?> ResolveMeasuredAsync(FleetCategoryCapacity category,
        ResolvedFareGeography route, int passengers, bool peakApplies, TimeSpan maximumRouteAge,
        TimeSpan presenceLimit, int scanLimit, CancellationToken ct)
    {
        var categoryId = category.Id;
        var evidence = new FareRouteEvidence(route.PickupZoneId, route.PickupZoneVersion, route.PickupZoneMultiplierBasisPoints,
            route.DestinationZoneId, route.DestinationZoneVersion, route.DestinationZoneMultiplierBasisPoints,
            category.Version, route.Pickup.Point.Latitude, route.Pickup.Point.Longitude,
            route.Destination.Point.Latitude, route.Destination.Point.Longitude, route.CalculatedAt);
        if (!evidence.HasSupportedZonePolicy || !evidence.IsFresh(clock.GetUtcNow(), maximumRouteAge) ||
            route.DistanceMeters <= 0 || route.DurationSeconds <= 0)
            throw Conflict("المسار غير صالح أو سياسة المنطقة غير معتمدة");

        // A bounded scan intentionally makes no claim about unscanned candidates.
        var page = await fleet.FindCandidatesAsync(categoryId, passengers, null, scanLimit, presenceLimit, ct);
        var estimates = new List<PickupEstimate>();
        var point = new GeoCoordinate(route.Pickup.Point.Latitude, route.Pickup.Point.Longitude);
        foreach (var candidate in page.Candidates)
        {
            var estimate = await pickupEstimates.GetPickupEstimateAsync(candidate.CaptainId, point, ct);
            if (estimate is not null && estimate.CaptainId == candidate.CaptainId &&
                estimate.ZoneId == route.PickupZoneId && estimate.ZoneVersion == route.PickupZoneVersion &&
                estimate.DistanceMeters > 0 && estimate.DurationSeconds > 0)
                estimates.Add(estimate);
        }

        var confirmedCategory = await fleet.ResolveCategoryAsync(categoryId, passengers, ct);
        var now = clock.GetUtcNow();
        if (confirmedCategory != category || !evidence.IsFresh(now, maximumRouteAge))
            throw Conflict("تغيرت الفئة أو انتهت صلاحية قياس المسار");
        var eligibleEtas = estimates.Where(e => e.CalculatedAt <= now &&
            now - e.CalculatedAt <= maximumRouteAge && e.LocationRecordedAt <= now &&
            now - e.LocationRecordedAt <= presenceLimit).Select(e => e.DurationSeconds).ToArray();
        if (eligibleEtas.Length == 0) return null;
        return new(new ResolvedFareContext(route.Pickup.Id, route.Destination.Id, route.PickupZoneId,
            category.Id, category.Seats, route.DistanceMeters, route.DurationSeconds, peakApplies, evidence),
            category.Name, eligibleEtas.Min(), eligibleEtas.Max());
    }

    private static AppFault Conflict(string message) => new(409, "state_conflict", message);
}
