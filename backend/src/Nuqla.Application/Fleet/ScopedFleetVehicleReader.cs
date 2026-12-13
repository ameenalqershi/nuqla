using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Fleet;

public sealed record FleetVehicleFilter(Guid? CityId, Guid? CategoryId, string? DocumentStatus);
public sealed record FleetVehicleScope(Guid VehicleId, Guid CaptainId, Guid CityId, Guid CategoryId,
    string DocumentStatus, long VehicleVersion, long DetailsVersion, long ScopeVersion);

/// <summary>Real ID-02/CAP-01 projection. Apply live authorization, city,
/// category and reviewed document status BEFORE paging by ascending vehicle ID.
/// Recheck the actual row and session after reading. Never return a global scan,
/// infer document status from vehicle approval, or treat a cursor as a grant.</summary>
public interface IFleetVehicleReadAuthority
{
    Task<IReadOnlyList<FleetVehicleScope>> ListAsync(AuthenticatedActor actor, FleetVehicleFilter filter,
        Guid? after, int take, CancellationToken ct);
    Task<FleetVehicleScope?> ResolveAsync(AuthenticatedActor actor, FleetVehicleFilter filter,
        Guid vehicleId, CancellationToken ct);
}

/// <summary>Internal listVehicles implementation; no production registration
/// until durable scope and document projections are available.</summary>
public sealed class ScopedFleetVehicleReader(IFleetCatalogStore catalog, IFleetVehicleReadAuthority authority)
{
    public async Task<VehiclePage> ListAsync(AuthenticatedActor actor, FleetVehicleFilter filter,
        string? cursor, int limit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("cap-02.listVehicles", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if (limit is < 1 or > 100 || filter.CityId == Guid.Empty || filter.CategoryId == Guid.Empty ||
            (filter.DocumentStatus is { } status && (string.IsNullOrWhiteSpace(status) || status.Length > 128 || status.Any(char.IsControl))))
            throw AppFault.Invalid("مرشحات المركبات غير صالحة");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id) || id == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            after = id;
        }
        var page = await authority.ListAsync(actor, filter, after, limit + 1, ct);
        if (page.Count > limit + 1) throw Conflict();
        var previous = after;
        foreach (var scope in page)
        {
            if (scope.VehicleId == Guid.Empty || scope.CaptainId == Guid.Empty || scope.CityId == Guid.Empty ||
                scope.CategoryId == Guid.Empty || scope.VehicleVersion < 1 || scope.DetailsVersion < 1 ||
                scope.DetailsVersion > scope.VehicleVersion || scope.ScopeVersion < 1 ||
                string.IsNullOrWhiteSpace(scope.DocumentStatus) ||
                (previous is { } last && scope.VehicleId.CompareTo(last) <= 0) ||
                (filter.CityId is { } city && scope.CityId != city) ||
                (filter.CategoryId is { } category && scope.CategoryId != category) ||
                (filter.DocumentStatus is { } document && !string.Equals(scope.DocumentStatus, document, StringComparison.Ordinal)))
                throw Conflict();
            previous = scope.VehicleId;
        }
        var items = new List<Vehicle>();
        foreach (var scope in page.Take(limit))
        {
            var vehicle = await catalog.ReadVehicleByIdAsync(scope.VehicleId, ct);
            if (vehicle is null || vehicle.CaptainId != scope.CaptainId || vehicle.CategoryId != scope.CategoryId ||
                vehicle.Version != scope.VehicleVersion || vehicle.DetailsVersion != scope.DetailsVersion ||
                await authority.ResolveAsync(actor, filter, scope.VehicleId, ct) != scope)
                throw Conflict();
            items.Add(new(vehicle.Id, vehicle.CaptainId, vehicle.CategoryId, vehicle.Make, vehicle.Model,
                vehicle.Plate, vehicle.Color, vehicle.Seats, vehicle.Approval.ToString().ToLowerInvariant(),
                vehicle.Version, vehicle.ManufactureYear));
        }
        return new(items, page.Count > limit ? page[limit - 1].VehicleId.ToString("N") : null);
    }
    private static AppFault Conflict() => new(409, "state_conflict", "تغير نطاق المركبات؛ أعد المحاولة");
}
