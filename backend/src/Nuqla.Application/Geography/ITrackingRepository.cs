using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public interface ITrackingRepository
{
    /// <summary>Read and write inside the same actor-scoped IUnitOfWork transaction.</summary>
    Task<LocationObservation?> GetLatestAsync(Guid captainId, CancellationToken ct);
    Task StoreLatestAsync(Guid captainId, LocationObservation observation, CancellationToken ct);
}
