using Nuqla.Domain.Safety;

namespace Nuqla.Application.Safety;

/// <summary>Persistence participant only. A candidate is not authorization and
/// is never a public response. Before resolving, reread under the canonical trip
/// lock and verify current lifecycle and issuer/participant eligibility. Commands
/// must verify live actor and trip authority under that same lock. No independent
/// commit. Never pass a raw share token to a durable generic replay record.</summary>
public interface ITripShareGrantStore
{
    Task StageAsync(TripShareGrant grant, CancellationToken ct);
    Task<TripShareGrant?> FindCandidateAsync(string? token, CancellationToken ct);
    Task<TripShareGrant?> ReadUnderTripLockAsync(Guid tripId, string? token, CancellationToken ct);
    /// <summary>Stops only the links this person made: a captain must not end a rider's sharing.</summary>
    Task<int> RevokeUnderLockAsync(Guid tripId, Guid issuerId, DateTimeOffset now, CancellationToken ct);
}
