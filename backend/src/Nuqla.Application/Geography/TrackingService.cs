using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public sealed class TrackingService(ITrackingRepository repository, IUnitOfWork work,
    TimeProvider clock, LocationAcceptancePolicy policy)
{
    public async Task UpdateOwnLocationAsync(AuthenticatedActor actor, LocationUpdate request, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role != "captain") throw AppFault.Forbidden();
        if (request.Point is null) throw AppFault.Invalid("إحداثيات الموقع مطلوبة");
        LocationObservation observation;
        try
        {
            observation = new(new(request.Point.Latitude, request.Point.Longitude), request.RecordedAt,
                request.AccuracyMeters, request.Sequence, request.HeadingDegrees, request.SpeedMetersPerSecond);
        }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات الموقع غير صحيحة"); }

        // All writers for the same authenticated captain must use this resource lock.
        await using var transaction = await work.BeginAsync("captain-location:" + actor.Id, ct);
        var previous = await repository.GetLatestAsync(actor.Id, ct);
        var decision = policy.Evaluate(observation, clock.GetUtcNow(), previous);
        switch (decision)
        {
            case LocationDecision.Accepted:
                await repository.StoreLatestAsync(actor.Id, observation, ct);
                await transaction.CommitAsync(ct);
                return;
            case LocationDecision.NonIncreasingSequence:
            case LocationDecision.OutOfOrderTimestamp:
                throw new AppFault(409, "state_conflict", "تحديث الموقع قديم أو مكرر");
            default:
                throw AppFault.Invalid("وقت الموقع أو دقته غير مقبول");
        }
    }
}
