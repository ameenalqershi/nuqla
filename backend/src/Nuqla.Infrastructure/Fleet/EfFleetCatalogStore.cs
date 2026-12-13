using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Fleet;
using Nuqla.Domain.Fleet;

namespace Nuqla.Infrastructure.Fleet;

public sealed class EfFleetCatalogStore(DbContext db) : IFleetCatalogStore
{
    public Task<FleetCategory?> ReadCategoryAsync(Guid id, CancellationToken ct) =>
        db.Set<FleetCategory>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
    public Task<RegisteredVehicle?> ReadVehicleForCaptainAsync(Guid captainId, CancellationToken ct) =>
        db.Set<RegisteredVehicle>().AsNoTracking().SingleOrDefaultAsync(v => v.CaptainId == captainId, ct);
    public Task<FleetCategory?> CategoryAsync(Guid id, CancellationToken ct) =>
        db.Set<FleetCategory>().SingleOrDefaultAsync(c => c.Id == id, ct);
    public Task<RegisteredVehicle?> ReadVehicleByIdAsync(Guid vehicleId, CancellationToken ct) =>
        db.Set<RegisteredVehicle>().AsNoTracking().SingleOrDefaultAsync(v => v.Id == vehicleId, ct);
    public Task<RegisteredVehicle?> VehicleByIdAsync(Guid vehicleId, CancellationToken ct) =>
        db.Set<RegisteredVehicle>().SingleOrDefaultAsync(v => v.Id == vehicleId, ct);
    public Task<RegisteredVehicle?> VehicleForCaptainAsync(Guid captainId, CancellationToken ct) =>
        db.Set<RegisteredVehicle>().SingleOrDefaultAsync(v => v.CaptainId == captainId, ct);
    public async Task<IReadOnlyList<FleetCategory>> CategoriesAsync(Guid? after, int take, bool enabledOnly, CancellationToken ct) =>
        await db.Set<FleetCategory>().AsNoTracking()
            .Where(c => (!enabledOnly || c.Enabled) && (after == null || c.Id.CompareTo(after.Value) > 0))
            .OrderBy(c => c.Id).Take(take).ToListAsync(ct);
    public void Add(RegisteredVehicle vehicle) => db.Add(vehicle);
}
