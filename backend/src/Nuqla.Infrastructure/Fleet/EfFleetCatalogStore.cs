using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Fleet;
using Nuqla.Domain.Fleet;

namespace Nuqla.Infrastructure.Fleet;

public sealed class EfFleetCatalogStore(DbContext db) : IFleetCatalogStore
{
    public Task<FleetCategory?> ReadCategoryAsync(Guid id, CancellationToken ct) =>
        db.Set<FleetCategory>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
    public Task<RegisteredVehicle?> ReadVehicleForCaptainAsync(Guid captainId, CancellationToken ct) =>
        db.Set<RegisteredVehicle>().AsNoTracking().SingleOrDefaultAsync(v => v.CaptainId == captainId, ct);
    public async Task FenceCategoriesAsync(CancellationToken ct)
    {
        await new EfFleetDutyStore(db).RequireDispatchTransactionAsync(ct);
        if (db.ChangeTracker.Entries<FleetCategory>().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Category writes cannot be staged in a dependent evidence transaction.");
        var entity = db.Model.FindEntityType(typeof(FleetCategory)) ??
            throw new InvalidOperationException("Fleet category mapping is missing.");
        var table = entity.GetTableName() ?? throw new InvalidOperationException("Fleet category table is missing.");
        var name = db.GetService<ISqlGenerationHelper>().DelimitIdentifier(table, entity.GetSchema());
        // Identifier comes exclusively from the trusted EF model, not request input.
        // SHARE prevents INSERT/UPDATE/DELETE by non-cooperating writers as well.
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = "LOCK TABLE " + name + " IN SHARE MODE";
        if (db.Database.GetCommandTimeout() is { } timeout) command.CommandTimeout = timeout;
        await command.ExecuteNonQueryAsync(ct);
    }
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
