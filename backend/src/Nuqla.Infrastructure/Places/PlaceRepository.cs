using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Places;
using Nuqla.Domain.Places;
using Nuqla.Infrastructure.Persistence;
namespace Nuqla.Infrastructure.Places;

public sealed class PlaceRepository(NuqlaDbContext db) : IPlaceRepository
{
    public async Task<IReadOnlyList<SavedLocation>> ListAsync(Guid actor, Guid? after, int take, CancellationToken ct) =>
        await db.Set<SavedLocation>().AsNoTracking().Where(p => p.ActorId == actor && (after == null || p.Id.CompareTo(after.Value) > 0))
            .OrderBy(p => p.Id).Take(take).ToListAsync(ct);
    public Task<SavedLocation?> GetAsync(Guid actor, Guid id, CancellationToken ct) =>
        db.Set<SavedLocation>().SingleOrDefaultAsync(p => p.ActorId == actor && p.Id == id, ct);
    public Task<int> CountAsync(Guid actor, CancellationToken ct) => db.Set<SavedLocation>().CountAsync(p => p.ActorId == actor, ct);
    public void Add(SavedLocation place) => db.Add(place);
    public void Remove(SavedLocation place) => db.Remove(place);
}
