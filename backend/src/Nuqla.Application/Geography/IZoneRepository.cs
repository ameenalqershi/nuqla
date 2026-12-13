using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public interface IZoneRepository
{
    Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId, Guid? after, int take, CancellationToken ct);
    Task<ServiceZone?> GetAsync(Guid id, CancellationToken ct);
    void Add(ServiceZone zone);
    void Replace(ServiceZone zone);
}
