using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Geography;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Pricing;

/// <summary>Serial qualification adapter. Called after pricing and (when
/// applicable) promotion locks; no external route calls or independent commit.</summary>
public sealed class PricingZoneCommitGuard(NuqlaDbContext db, IZoneEvidenceGuard zones)
    : IPricingZoneCommitGuard
{
    public async Task RequireCurrentAsync(FareRouteEvidence evidence, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } transaction ||
            transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
            throw new InvalidOperationException("A caller-owned READ COMMITTED transaction is required.");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({ZoneCatalogTransaction.LockKey}, 0))", ct);
        await zones.RequireCurrentAsync([
            new(new GeoCoordinate(evidence.PickupLatitude, evidence.PickupLongitude),
                evidence.PickupZoneId, evidence.PickupZoneVersion, evidence.PickupMultiplier),
            new(new GeoCoordinate(evidence.DestinationLatitude, evidence.DestinationLongitude),
                evidence.DestinationZoneId, evidence.DestinationZoneVersion, evidence.DestinationMultiplier)
        ], ct);
    }
}
