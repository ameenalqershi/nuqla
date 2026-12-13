using Nuqla.Domain.Places;
namespace Nuqla.Application.Places;

public interface IPlaceRepository
{
    Task<IReadOnlyList<SavedLocation>> ListAsync(Guid actor, Guid? after, int take, CancellationToken ct);
    Task<SavedLocation?> GetAsync(Guid actor, Guid id, CancellationToken ct);
    Task<int> CountAsync(Guid actor, CancellationToken ct);
    void Add(SavedLocation place);
    void Remove(SavedLocation place);
}
