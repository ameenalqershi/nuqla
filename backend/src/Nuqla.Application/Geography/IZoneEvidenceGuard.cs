using Nuqla.Application.Common;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public static class ZoneCatalogTransaction
{
    public const string LockKey = "geography:zones";
}

/// <summary>Trusted persisted quote/dispatch evidence, not a client DTO.</summary>
public sealed record ZonePointEvidence(GeoCoordinate Point, Guid ZoneId, long ZoneVersion,
    int MultiplierBasisPoints);

/// <summary>Final database-only revalidation, in the caller's READ COMMITTED
/// transaction, after acquiring geography:zones. No nested transaction, external
/// provider call or independent commit. The caller must not mutate zones after
/// validation and must commit/rollback the dependent booking/assignment itself.</summary>
public interface IZoneEvidenceGuard
{
    Task RequireCurrentAsync(IReadOnlyList<ZonePointEvidence> evidence, CancellationToken ct);
}

public interface IZoneCatalogReadFence
{
    /// <summary>Require caller lock and prevent any concurrent zone table writes
    /// until caller transaction ends, including writers outside ZoneService.</summary>
    Task RequireAsync(CancellationToken ct);
}

public sealed class ZoneEvidenceGuard(IZoneRepository zones, IZoneCatalogReadFence fence)
    : IZoneEvidenceGuard
{
    public async Task RequireCurrentAsync(IReadOnlyList<ZonePointEvidence> evidence, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Count is < 1 or > 16 || evidence.Any(e => e is null ||
            e.ZoneId == Guid.Empty || e.ZoneVersion < 1 ||
            e.MultiplierBasisPoints is < 1 or > 100000))
            throw new ArgumentException("Invalid trusted zone evidence.", nameof(evidence));

        var expected = evidence.ToArray();
        await fence.RequireAsync(ct);
        var matches = await ServiceZoneResolver.FindUniqueAsync(zones, expected.Select(e=>e.Point).ToArray(), ct);
        for (var i = 0; i < expected.Length; i++)
        {
            var prior = expected[i];
            if (matches[i] is not { } current || current.Id != prior.ZoneId ||
                current.Version != prior.ZoneVersion ||
                current.PriceMultiplierBasisPoints != prior.MultiplierBasisPoints)
                throw new AppFault(409, "state_conflict", "تغيرت مناطق الخدمة؛ أعد المحاولة");
        }
    }
}
