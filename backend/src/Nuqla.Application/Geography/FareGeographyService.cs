using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public sealed class FareGeographyService(ILocationProvider locations, IZoneRepository zones,
    IRoadRouteProvider routes) : IFareGeography
{
    // Provisional safety bounds, not commercial policy. Return provider coordinates,
    // never use the supplied location, label or distance as authoritative.
    private const double MaximumAddressDriftMeters = 25;

    public async Task<ResolvedFareGeography> ResolveAsync(Address pickup, Address destination, CancellationToken ct)
    {
        var from = await VerifyAsync(pickup, ct);
        var to = await VerifyAsync(destination, ct);
        var origin = Coordinate(from.Point);
        var target = Coordinate(to.Point);
        if (from.Id == to.Id || origin == target) throw AppFault.Invalid("نقطتا الانطلاق والوصول متطابقتان");
        var matches = await ServiceZoneResolver.FindUniqueAsync(zones, [origin, target], ct);
        var fromZone = matches[0];
        var toZone = matches[1];
        if (fromZone is null || toZone is null)
            throw new AppFault(409, "state_conflict", "الموقع خارج مناطق الخدمة المتاحة");
        var metrics = await routes.ComputeAsync(origin, target, ct);
        if (metrics.DistanceMeters <= 0 || metrics.DurationSeconds <= 0)
            throw Unavailable();
        // Provider I/O can outlive an operator's zone edit. Re-resolve both
        // endpoints, including overlaps introduced by another zone, not just IDs.
        // Booking must still revalidate durable evidence in its own transaction.
        var current = await ServiceZoneResolver.FindUniqueAsync(zones, [origin, target], ct);
        if (!ServiceZoneResolver.SameEvidence(fromZone, current[0]) ||
            !ServiceZoneResolver.SameEvidence(toZone, current[1]))
            throw new AppFault(409, "state_conflict", "تغيرت مناطق الخدمة؛ أعد طلب التسعير");
        return new(from, to, fromZone.Id, fromZone.Version, fromZone.PriceMultiplierBasisPoints, toZone.Id, toZone.Version, toZone.PriceMultiplierBasisPoints,
            metrics.DistanceMeters, metrics.DurationSeconds, metrics.CalculatedAt);
    }

    private async Task<Address> VerifyAsync(Address supplied, CancellationToken ct)
    {
        if (supplied is null || supplied.Id == Guid.Empty || supplied.Point is null ||
            string.IsNullOrWhiteSpace(supplied.FormattedAddress) || supplied.FormattedAddress.Length > 500)
            throw AppFault.Invalid("عنوان الرحلة غير صالح");
        var coordinate = Coordinate(supplied.Point);
        var reverse = await locations.ReverseAsync(supplied.Point, ct);
        if (Matches(reverse, supplied.Id, coordinate)) return reverse!;
        // A searched POI may not be the first reverse-geocoding result.
        // Only a matching provider ID AND nearby canonical point qualifies.
        // Do not accept the first search hit or arbitrary client coordinates.
        var page = await locations.SearchAsync(
            new PlaceQuery(supplied.FormattedAddress, supplied.Point), null, 20, ct);
        var candidates = page.Items.Where(p => Matches(p, supplied.Id, coordinate)).ToArray();
        if (candidates.Length != 1)
            throw new AppFault(409, "state_conflict", "تعذر التحقق من العنوان؛ اختر موقعًا مجددًا");
        return candidates[0];
    }

    private static bool Matches(Address? candidate, Guid id, GeoCoordinate point) =>
        candidate is not null && candidate.Id == id && candidate.Point is not null &&
        Coordinate(candidate.Point).DistanceMetersTo(point) <= MaximumAddressDriftMeters;

    private static GeoCoordinate Coordinate(GeoPoint point)
    {
        try { return new(point.Latitude, point.Longitude); }
        catch (ArgumentException) { throw AppFault.Invalid("إحداثيات الموقع غير صحيحة"); }
    }

    private static AppFault Unavailable() => new(503, "maps_unavailable", "خدمة تحديد المسار غير متاحة");
}
