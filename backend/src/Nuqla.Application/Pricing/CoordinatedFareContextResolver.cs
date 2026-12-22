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
    FleetDispatchService fleet, IFleetGeography pickupEstimates, TimeProvider clock, IFareCandidateDiscovery? discovery = null)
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
        var measured = await ResolveMeasuredAsync(category, route, passengers, peakApplies, maximumRouteAge,
            presenceLimit, scanLimit, ct) ?? throw Conflict("لم يتم التحقق من توفر مركبة في نطاق البحث");
        return Finalize(measured, clock.GetUtcNow(), maximumRouteAge, presenceLimit)
            ?? throw Conflict("انتهت صلاحية تقدير وقت الوصول");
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
        var measured = new List<MeasuredOption>();
        foreach (var category in categories)
        {
            var result = await ResolveMeasuredAsync(category, route, passengers, peakApplies,
                maximumRouteAge, presenceLimit, scanLimit, ct);
            if (result is not null)
                measured.Add(result);
        }
        // A later category lookup must not leave an earlier option stale.
        foreach (var category in categories)
            if (await fleet.ResolveCategoryAsync(category.Id, passengers, ct) != category)
                throw Conflict("تغيرت الفئة أثناء التقدير");
        var finalTime = clock.GetUtcNow();
        if (measured.Any(r => !r.Fare.Evidence!.IsFresh(finalTime, maximumRouteAge)))
            throw Conflict("انتهت صلاحية قياس المسار");
        // Earlier ETA observations may expire while later categories are scanned.
        // Recalculate bounds from only the still-fresh observations at one instant.
        var results = new List<VerifiedQuoteInput>();
        foreach (var option in measured)
        {
            var result = Finalize(option, finalTime, maximumRouteAge, presenceLimit);
            if (result is not null)
                results.Add(new(result.Fare, result.CategoryName, result.PickupEtaMinSeconds, result.PickupEtaMaxSeconds));
        }
        return results;
    }

    private sealed record MeasuredOption(ResolvedFareContext Fare, string CategoryName,
        IReadOnlyList<PickupEstimate> Estimates, Address Pickup, Address Destination);

    private static CoordinatedFareContext? Finalize(MeasuredOption option, DateTimeOffset now,
        TimeSpan maximumRouteAge, TimeSpan presenceLimit)
    {
        if (!option.Fare.Evidence!.IsFresh(now, maximumRouteAge))
            throw Conflict("انتهت صلاحية قياس المسار");
        var eligibleEtas = option.Estimates.Where(e => e.CalculatedAt <= now &&
            now - e.CalculatedAt < maximumRouteAge && e.LocationRecordedAt <= now &&
            now - e.LocationRecordedAt < presenceLimit).ToArray();
        if (eligibleEtas.Length == 0) return null;
        // Both bounds rely on the retained observations; use the earliest
        // expiry so waiting on persistence locks cannot publish stale ETA.
        var deadline = eligibleEtas.Min(e =>
        {
            var routeExpiry = e.CalculatedAt.Add(maximumRouteAge);
            var presenceExpiry = e.LocationRecordedAt.Add(presenceLimit);
            return routeExpiry < presenceExpiry ? routeExpiry : presenceExpiry;
        });
        var min = eligibleEtas.Min(e => e.DurationSeconds);
        var max = eligibleEtas.Max(e => e.DurationSeconds);
        static VerifiedFareAddress Canonical(Address a) =>
            new(a.Id,a.Label,a.FormattedAddress,a.Point.Latitude,a.Point.Longitude);
        var presentation = new VerifiedFarePresentation(Canonical(option.Pickup),Canonical(option.Destination),
            option.CategoryName,min,max);
        return new(option.Fare with { AvailabilityValidUntil = deadline, Presentation = presentation },
            option.CategoryName,min,max);
    }

    private async Task<MeasuredOption?> ResolveMeasuredAsync(FleetCategoryCapacity category,
        ResolvedFareGeography route, int passengers, bool peakApplies, TimeSpan maximumRouteAge,
        TimeSpan presenceLimit, int scanLimit, CancellationToken ct)
    {
        var categoryId = category.Id;
        var evidence = new FareRouteEvidence(route.PickupZoneId, route.PickupZoneVersion, route.PickupZoneMultiplierBasisPoints,
            route.DestinationZoneId, route.DestinationZoneVersion, route.DestinationZoneMultiplierBasisPoints,
            category.Version, route.Pickup.Point.Latitude, route.Pickup.Point.Longitude,
            route.Destination.Point.Latitude, route.Destination.Point.Longitude, route.CalculatedAt);
        if (!evidence.HasSupportedZonePolicy)
            throw Conflict("لا تتوفر رحلات بين هاتين النقطتين. اختر وجهة داخل منطقة الخدمة نفسها");
        if (!evidence.IsFresh(clock.GetUtcNow(), maximumRouteAge) ||
            route.DistanceMeters <= 0 || route.DurationSeconds <= 0)
            throw Conflict("تعذر قياس المسار إلى الوجهة. اختر نقطة أخرى أو أعد المحاولة");

        var point = new GeoCoordinate(route.Pickup.Point.Latitude, route.Pickup.Point.Longitude);
        // A bounded scan intentionally makes no claim about unscanned candidates.
        // Isolated in-memory qualification callers may use the direct port;
        // registered production composition always supplies scoped discovery.
        var page = discovery is null
            ? await fleet.FindCandidatesAsync(categoryId, passengers, null, scanLimit, presenceLimit, ct)
            : await discovery.ReadAsync(categoryId, passengers, point, scanLimit, presenceLimit, ct);
        var estimates = new List<PickupEstimate>();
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
        if (estimates.Count == 0) return null;
        return new(new ResolvedFareContext(route.Pickup.Id, route.Destination.Id, route.PickupZoneId,
            category.Id, category.Seats, route.DistanceMeters, route.DurationSeconds, peakApplies, evidence),
            category.Name, estimates, route.Pickup, route.Destination);
    }

    private static AppFault Conflict(string message) => new(409, "state_conflict", message);
}
