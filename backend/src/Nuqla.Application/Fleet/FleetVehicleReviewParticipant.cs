using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Fleet;

namespace Nuqla.Application.Fleet;

/// <summary>Exact sensitive action facts for ID-02; the authority must verify current
/// session, resource scope, distinct authorized reviewers, the immutable approved
/// decision payload and one-time consumption, then stage an audit in the same
/// caller transaction. No implicit permission from the control role.</summary>
public sealed record FleetVehicleReviewFacts(Guid VehicleId, Guid CaptainId, long VehicleVersion,
    long DetailsVersion, Guid CategoryId, long CategoryVersion, bool Approve, string? ReasonCode, string? Notes);

public interface IFleetVehicleDecisionAuthority
{
    Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid vehicleId, CancellationToken ct);
    Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor, FleetVehicleReviewFacts facts, CancellationToken ct);
}

/// <summary>Internal participant only. The caller must own the idempotent
/// command/transaction, acquire FleetTransaction.LockKey, and roll back on any
/// exception. ID-02 and CAP-01 must be real persisted authorities before activation.</summary>
public sealed class FleetVehicleReviewParticipant(IFleetCatalogStore catalog, IFleetDutyStore duties,
    IFleetApprovalAuthority evidence, IFleetVehicleDecisionAuthority authority)
{
    public async Task<Vehicle> StageAsync(AuthenticatedActor actor, Guid id, long version,
        Decision request, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("cap-02.reviewVehicle"))
            throw AppFault.Forbidden();
        if (id == Guid.Empty || version < 1 || request.DecisionValue is not ("approve" or "reject"))
            throw AppFault.Invalid("بيانات قرار المركبة غير صالحة");
        await duties.RequireDispatchTransactionAsync(ct);
        // Scope is checked before loading or disclosing resource existence/version.
        if (!await authority.CanAccessAsync(actor, id, ct)) throw AppFault.Forbidden();
        var vehicle = await catalog.VehicleByIdAsync(id, ct) ?? throw AppFault.Missing();
        if (vehicle.Version != version) throw AppFault.Version();
        var category = await catalog.ReadCategoryAsync(vehicle.CategoryId, ct) ?? throw AppFault.Missing();
        if (vehicle.Approval != VehicleApproval.Pending)
            throw new AppFault(409, "state_conflict", "المركبة ليست قيد المراجعة");
        var approve = request.DecisionValue == "approve";
        if (approve && (!category.Allows(vehicle.Seats) ||
            !await evidence.VehicleDocumentsVerifiedAsync(vehicle.CaptainId, vehicle.Id, vehicle.DetailsVersion, ct)))
            throw new AppFault(409, "state_conflict", "وثائق المركبة أو الفئة غير مؤهلة");
        var facts = new FleetVehicleReviewFacts(vehicle.Id, vehicle.CaptainId, vehicle.Version,
            vehicle.DetailsVersion, category.Id, category.Version, approve, request.ReasonCode, request.Notes);
        if (!await authority.AuthorizeAndStageAuditAsync(actor, facts, ct)) throw AppFault.Forbidden();
        vehicle.Review(version, approve, category, approve);
        return new Vehicle(vehicle.Id, vehicle.CaptainId, vehicle.CategoryId, vehicle.Make, vehicle.Model,
            vehicle.Plate, vehicle.Color, vehicle.Seats, vehicle.Approval.ToString().ToLowerInvariant(),
            vehicle.Version, vehicle.ManufactureYear);
    }
}
