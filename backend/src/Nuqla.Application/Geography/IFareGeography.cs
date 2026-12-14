using Nuqla.Contracts.V1;

namespace Nuqla.Application.Geography;

/// <summary>Authoritative geography only. Pricing must independently resolve fleet,
/// tariffs, peak policy, and revalidate geography before booking.</summary>
public interface IFareGeography
{
    Task<ResolvedFareGeography> ResolveAsync(Address pickup, Address destination, CancellationToken ct);
}

public sealed record ResolvedFareGeography(
    Address Pickup, Address Destination,
    Guid PickupZoneId, long PickupZoneVersion, int PickupZoneMultiplierBasisPoints,
    Guid DestinationZoneId, long DestinationZoneVersion, int DestinationZoneMultiplierBasisPoints,
    long DistanceMeters, int DurationSeconds, DateTimeOffset CalculatedAt);
