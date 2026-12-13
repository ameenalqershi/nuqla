using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Fleet;

/// <summary>Idempotent administrative decision; scoped authority must also check
/// current session on replay. The participant consumes the sensitive approval
/// and stages audit only within the original mutation transaction.</summary>
public sealed class FleetVehicleReviewCommand(IIdempotentCommand commands,
    FleetVehicleReviewParticipant participant, IFleetVehicleDecisionAuthority authority)
{
    public async Task<Vehicle> ExecuteAsync(AuthenticatedActor actor, Guid id, long version,
        Decision request, string key, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("cap-02.reviewVehicle", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if (id == Guid.Empty || version < 1 || request.DecisionValue is not ("approve" or "reject"))
            throw AppFault.Invalid("بيانات قرار المركبة غير صالحة");
        if (!await authority.CanAccessAsync(actor, id, ct)) throw AppFault.Forbidden();
        var result = await commands.ExecuteAsync(actor.Id, "reviewVehicle", key,
            new { VehicleId = id, Version = version, Request = request }, FleetTransaction.LockKey,
            () => participant.StageAsync(actor, id, version, request, ct), ct);
        // The generic replay store returns a previously serialized response
        // without re-running the mutation. Recheck live scope before disclosure.
        if (!await authority.CanAccessAsync(actor, id, ct)) throw AppFault.Forbidden();
        return result;
    }
}
