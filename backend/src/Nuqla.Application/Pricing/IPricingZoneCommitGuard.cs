using Nuqla.Domain.Pricing;

namespace Nuqla.Application.Pricing;

/// <summary>Mandatory final zone evidence validation for verified quote writes.
/// Same caller-owned READ COMMITTED transaction; pricing lock is already held,
/// any promotion participant has already staged its work. Acquire zone catalog
/// lock/fence, check both canonical points and exact revisions; no provider I/O,
/// independent commit, or default approval. Hold fence until transaction ends.</summary>
public interface IPricingZoneCommitGuard
{
    Task RequireCurrentAsync(FareRouteEvidence evidence, CancellationToken ct);
}
