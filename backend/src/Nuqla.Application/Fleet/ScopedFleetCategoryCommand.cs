using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

public sealed record FleetCategoryChange(Guid CategoryId, long ExpectedVersion,
    VehicleCategoryInput Before, VehicleCategoryInput After);

/// <summary>Durable ID-02 authority must verify live session, global catalog
/// scope and applicable sensitive approval policy, then stage audit in the
/// caller's transaction. Category changes affect all dependent vehicles.</summary>
public interface IFleetCategoryAdministrationAuthority
{
    Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid categoryId, CancellationToken ct);
    Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor, FleetCategoryChange change, CancellationToken ct);
}

/// <summary>Opt-in administrative command. No production authority is assumed.
/// The same fleet lock serializes updates with quote and assignment evidence.</summary>
public sealed class ScopedFleetCategoryCommand(IFleetCatalogStore catalog, IFleetDutyStore duties,
    IUnitOfWork work, IFleetCategoryAdministrationAuthority authority)
{
    public async Task<VehicleCategory> ExecuteAsync(AuthenticatedActor actor, Guid id,
        long version, VehicleCategoryInput request, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("cap-02.updateCategory", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if (id == Guid.Empty || version < 1) throw AppFault.Invalid("بيانات الفئة غير صالحة");
        await using var tx = await work.BeginAsync(FleetTransaction.LockKey, ct);
        await duties.RequireDispatchTransactionAsync(ct);
        if (!await authority.CanAccessAsync(actor, id, ct)) throw AppFault.Forbidden();
        var category = await catalog.CategoryAsync(id, ct) ?? throw AppFault.Missing();
        if (category.Version != version) throw AppFault.Version();
        FleetCategory proposed;
        try { proposed = new FleetCategory(id, request.Name, request.Seats, request.Enabled, request.VehicleRequirements); }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات الفئة غير صالحة"); }
        static VehicleCategoryInput Input(FleetCategory c) => new(c.Name, c.Seats, c.Enabled, c.Requirements);
        var change = new FleetCategoryChange(id, version, Input(category), Input(proposed));
        if (!await authority.AuthorizeAndStageAuditAsync(actor, change, ct)) throw AppFault.Forbidden();
        category.Update(version, proposed.Name, proposed.Seats, proposed.Enabled, proposed.Requirements);
        await tx.CommitAsync(ct);
        return new(category.Id, category.Name, category.Seats, category.Enabled, category.Version, category.Requirements);
    }
}
