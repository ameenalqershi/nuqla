using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

public sealed class FleetCatalogService(IFleetCatalogStore catalog, IFleetDutyStore duties, IUnitOfWork work)
{
    public async Task<VehicleCategoryPage> ListCategoriesAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role is not ("rider" or "captain" or "control") ||
            (actor.Role == "control" && !actor.Permissions.Contains("cap-02.listCategories")))
            throw AppFault.Forbidden();
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صالح");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id) || id == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            after = id;
        }
        var items = await catalog.CategoriesAsync(after, limit + 1, actor.Role != "control", ct);
        return new VehicleCategoryPage(items.Take(limit).Select(MapCategory).ToArray(),
            items.Count > limit ? items[limit - 1].Id.ToString("N") : null);
    }

    public async Task<VehicleCategory> UpdateCategoryAsync(AuthenticatedActor actor, Guid id,
        VehicleCategoryInput request, long version, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role != "control" || !actor.Permissions.Contains("cap-02.updateCategory"))
            throw AppFault.Forbidden();
        if (id == Guid.Empty || version < 1) throw AppFault.Invalid("بيانات الفئة غير صالحة");
        await using var tx = await work.BeginAsync("fleet-category:" + id.ToString("N"), ct);
        var category = await catalog.CategoryAsync(id, ct) ?? throw AppFault.Missing();
        if (category.Version != version) throw AppFault.Version();
        try { category.Update(version, request.Name, request.Seats, request.Enabled, request.VehicleRequirements); }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات الفئة غير صالحة"); }
        await tx.CommitAsync(ct);
        return MapCategory(category);
    }

    public async Task<Vehicle> UpdateOwnVehicleAsync(AuthenticatedActor actor,
        VehicleInput request, long version, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role != "captain") throw AppFault.Forbidden();
        if (version < 1 || request.CategoryId == Guid.Empty) throw AppFault.Invalid("بيانات المركبة غير صالحة");
        await using var tx = await work.BeginAsync("fleet:" + actor.Id.ToString("N"), ct);
        var duty = await duties.LoadAsync(actor.Id, ct);
        if (duty.Snapshot.State != DutyState.Offline)
            throw new AppFault(409, "state_conflict", "يجب إيقاف التوفر قبل تعديل المركبة");
        var category = await catalog.CategoryAsync(request.CategoryId, ct) ?? throw AppFault.Missing();
        var vehicle = await catalog.VehicleForCaptainAsync(actor.Id, ct);
        if (vehicle is not null && vehicle.CaptainId != actor.Id) throw AppFault.Forbidden();
        if ((vehicle?.Version ?? 1) != version) throw AppFault.Version();
        try
        {
            if (vehicle is null)
            {
                vehicle = new RegisteredVehicle(Guid.NewGuid(), actor.Id, category, request.Make,
                    request.Model, request.Plate, request.Color, request.Seats, request.ManufactureYear);
                catalog.Add(vehicle);
            }
            else
                vehicle.Update(version, category, request.Make, request.Model, request.Plate,
                    request.Color, request.Seats, request.ManufactureYear);
        }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات المركبة غير صالحة"); }
        catch (InvalidOperationException) { throw new AppFault(409, "state_conflict", "لا يمكن تعديل المركبة في حالتها الحالية"); }
        await tx.CommitAsync(ct);
        return MapVehicle(vehicle);
    }

    private static VehicleCategory MapCategory(FleetCategory c) =>
        new(c.Id, c.Name, c.Seats, c.Enabled, c.Version, c.Requirements);
    private static Vehicle MapVehicle(RegisteredVehicle v) =>
        new(v.Id, v.CaptainId, v.CategoryId, v.Make, v.Model, v.Plate, v.Color, v.Seats,
            v.Approval.ToString().ToLowerInvariant(), v.Version, v.ManufactureYear);
}
