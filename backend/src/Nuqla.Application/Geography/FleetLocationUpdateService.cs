using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Geography;

/// <summary>Acquire the captain lock only after verifying the caller's fleet transaction.</summary>
public interface IFleetLocationTransaction
{
    Task AcquireCaptainAsync(Guid captainId, CancellationToken ct);
}

/// <summary>One scoped transaction for accepted GPS and fleet heartbeat.
/// Caller must authenticate the live captain session before invoking.
/// This does not authorize going online or assignment and never publishes events.</summary>
public sealed class FleetLocationUpdateService(TrackingService tracking, FleetDispatchService fleet,
    IUnitOfWork work, IFleetLocationTransaction locks)
{
    public async Task UpdateAsync(AuthenticatedActor actor, LocationUpdate request, CancellationToken ct)
    {
        RequireCaptain(actor);
        await using var tx = await work.BeginAsync(FleetTransaction.LockKey, ct);
        await StageAsync(actor, request, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Caller owns the fleet transaction; no independent commit.</summary>
    public async Task<bool> StageAsync(AuthenticatedActor actor, LocationUpdate request, CancellationToken ct)
    {
        RequireCaptain(actor);
        await locks.AcquireCaptainAsync(actor.Id, ct);
        var accepted = await tracking.StageOwnLocationAsync(actor, request, ct);
        return await fleet.StageAcceptedLocationAsync(actor.Id, accepted.RecordedAt, ct);
    }

    private static void RequireCaptain(AuthenticatedActor actor)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
    }
}
