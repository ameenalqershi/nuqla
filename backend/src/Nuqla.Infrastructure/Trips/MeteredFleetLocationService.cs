using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Opt-in replacement for isolated location updates: live session,
/// actual accepted GPS, heartbeat and meter advance all in one transaction.</summary>
public sealed class MeteredFleetLocationService(NuqlaDbContext db,TimeProvider clock,
    IDispatchAcceptanceFence fence,IFleetLocationTransaction locks,TrackingService tracking,
    ITrackingRepository repository,FleetDispatchService fleet,TripMeteringAuthority meter)
{
    public async Task UpdateAsync(AuthenticatedActor actor,LocationUpdate request,CancellationToken ct)
    {
        if(actor.Role!="captain"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var expires=await fence.LockLiveCaptainAsync(actor,ct);
        await locks.AcquireCaptainAsync(actor.Id,ct);
        var previous=await repository.GetLatestAsync(actor.Id,ct);
        var accepted=await tracking.StageOwnLocationAsync(actor,request,ct);
        await fleet.StageAcceptedLocationAsync(actor.Id,accepted.RecordedAt,ct);
        await meter.StageObservationAsync(actor,previous,accepted,ct);
        if(clock.GetUtcNow()>=expires)throw new AppFault(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
        await tx.CommitAsync(ct);
    }
}
