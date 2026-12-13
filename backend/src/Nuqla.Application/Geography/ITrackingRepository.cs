using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public interface ITrackingRepository
{
    /// <summary>Read latest accepted location; writers must read under the actor-scoped transaction lock.</summary>
    Task<LocationObservation?> GetLatestAsync(Guid captainId, CancellationToken ct);
    Task RequireWriteTransactionAsync(Guid captainId, CancellationToken ct);
    Task StoreLatestAsync(Guid captainId, LocationObservation observation, CancellationToken ct);
}
