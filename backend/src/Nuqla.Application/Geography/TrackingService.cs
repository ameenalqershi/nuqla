using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public static class TrackingTransaction
{
    public static string LockKey(Guid captainId) => "captain-location:" + captainId;
}

public sealed class TrackingService(ITrackingRepository repository, IUnitOfWork work,
    TimeProvider clock, LocationAcceptancePolicy policy)
{
    public async Task UpdateOwnLocationAsync(AuthenticatedActor actor, LocationUpdate request, CancellationToken ct)
    {
        var observation = Validate(actor, request);
        await using var transaction = await work.BeginAsync(TrackingTransaction.LockKey(actor.Id), ct);
        await StageAsync(actor.Id, observation, ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>Caller-owned transaction participant. The caller must acquire fleet:eligibility
    /// first when combining with fleet presence, then the captain location lock. The repository
    /// checks the held location lock; this method never begins or commits a transaction.
    /// Returned observation alone is eligible to stage fleet heartbeat; it is not durable until commit.</summary>
    public Task<LocationObservation> StageOwnLocationAsync(AuthenticatedActor actor, LocationUpdate request,
        CancellationToken ct)
    {
        var observation = Validate(actor, request);
        // The shared fleet participant rejects future timestamps even if the
        // isolated GPS ingestion policy tolerates bounded device clock skew.
        if (observation.RecordedAt > clock.GetUtcNow())
            throw AppFault.Invalid("وقت الموقع المستقبلي غير مقبول للحضور");
        return StageAsync(actor.Id, observation, ct);
    }

    private static LocationObservation Validate(AuthenticatedActor actor, LocationUpdate request)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain") throw AppFault.Forbidden();
        if (request.Point is null) throw AppFault.Invalid("إحداثيات الموقع مطلوبة");
        try
        {
            return new(new(request.Point.Latitude, request.Point.Longitude), request.RecordedAt,
                request.AccuracyMeters, request.Sequence, request.HeadingDegrees, request.SpeedMetersPerSecond);
        }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات الموقع غير صحيحة"); }
    }

    private async Task<LocationObservation> StageAsync(Guid captainId, LocationObservation observation, CancellationToken ct)
    {
        await repository.RequireWriteTransactionAsync(captainId, ct);
        var previous = await repository.GetLatestAsync(captainId, ct);
        var decision = policy.Evaluate(observation, clock.GetUtcNow(), previous);
        switch (decision)
        {
            case LocationDecision.Accepted:
                await repository.StoreLatestAsync(captainId, observation, ct);
                return observation;
            case LocationDecision.NonIncreasingSequence:
            case LocationDecision.OutOfOrderTimestamp:
                throw new AppFault(409, "state_conflict", "تحديث الموقع قديم أو مكرر");
            default:
                throw AppFault.Invalid("وقت الموقع أو دقته غير مقبول");
        }
    }
}
