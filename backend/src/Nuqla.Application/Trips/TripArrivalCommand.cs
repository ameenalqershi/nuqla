using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Trips;

namespace Nuqla.Application.Trips;

// Internal receipt only. Do not replay it as the canonical public Trip DTO.
public sealed record TripArrivalReceipt(Guid TripId, long Version, DateTimeOffset AssignedAt);

public sealed class TripArrivalCommand(ITripParticipantReader reader, ITripArrivalParticipant participant,
    IIdempotentCommand idempotency)
{
    public const string Operation = "trip.arrive.internal.v1";

    public async Task<TripArrivalReceipt> ExecuteAsync(AuthenticatedActor actor, Guid tripId,
        long expectedVersion, string key, ITripArrivalAuthority authority, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(authority);
        if (actor.Role != "captain" || actor.Id == Guid.Empty || actor.SessionId == Guid.Empty)
            throw AppFault.Forbidden();
        if (tripId == Guid.Empty || expectedVersion < 1 || key is null ||
            key.Length is < 16 or > 128 || key.Any(c => c is < '!' or > '~'))
            throw AppFault.Invalid("بيانات الوصول غير صحيحة");

        // A replay is not a new authorization. Require current live participant
        // on both sides of idempotency; the write also holds account/session fences.
        var before = await reader.ReadAsync(actor,tripId,ct) ?? throw AppFault.Missing();
        if (before.AssignedAt is null) throw AppFault.Missing();
        var receipt = await idempotency.ExecuteAsync(actor.Id,Operation,key,
            new ArrivalPayload(tripId,expectedVersion),TripTransaction.LockKey(tripId),
            async () =>
            {
                var staged = await participant.StageArrivedAsync(actor,tripId,expectedVersion,authority,ct);
                if (staged.TripId != tripId || staged.CaptainId != actor.Id ||
                    staged.Status != TripLifecycleStatus.Arrived || staged.Version != checked(expectedVersion + 1) ||
                    staged.AssignedAt is not { } at)
                    throw new InvalidOperationException("Arrival participant returned inconsistent facts.");
                return new TripArrivalReceipt(staged.TripId,staged.Version,at);
            },ct);
        var after = await reader.ReadAsync(actor,tripId,ct) ?? throw AppFault.Missing();
        // Conservative internal replay: no historical disclosure after assignment
        // or phase changes until the owner approves the public replay policy.
        if (receipt.TripId != tripId || after.CaptainId != actor.Id ||
            after.Status != TripLifecycleStatus.Arrived || after.Version != receipt.Version ||
            after.AssignedAt != receipt.AssignedAt)
            throw new AppFault(409,"state_conflict","تغيرت حالة الرحلة؛ حدّث الصفحة");
        return receipt;
    }

    private sealed record ArrivalPayload(Guid TripId,long ExpectedVersion);
}
