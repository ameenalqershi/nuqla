using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;

namespace Nuqla.Application.Dispatch;

/// <summary>Checks the actual current account/session, including on replay.
/// No cached caller grants, provider I/O, or write authority implied.</summary>
public interface IDispatchCommandSession
{
    Task RequireLiveAsync(AuthenticatedActor actor, CancellationToken ct);
}

/// <summary>Internal command receipt only, not the public acceptOffer Trip DTO.
/// An upstream preparation step obtains MAP evidence outside all locks after
/// eligibility checks. Replay can be executed with no estimate, and an absent
/// estimate on a new request fails closed without storing a replay.
/// Uses the shared atomic idempotency service and its transaction; no nested
/// transaction, no price/coupon reconsumption, no public endpoint.</summary>
public sealed class DispatchAcceptanceCommand(IDispatchOfferStore offers,
    IDispatchCommandSession sessions, IIdempotentCommand idempotency,
    DispatchAcceptanceParticipant participant)
{
    // Separate internal response namespace. The future public command must
    // store its actual canonical Trip response, not deserialize this receipt as Trip.
    public const string Operation = "dispatch.accept.internal.v1";

    public async Task<DispatchAcceptance> ExecuteAsync(AuthenticatedActor actor,
        Guid offerId, long expectedVersion, string key, PickupEstimate? preparedEstimate,
        TimeSpan presenceLimit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
        if (offerId == Guid.Empty || expectedVersion < 1 || presenceLimit <= TimeSpan.Zero ||
            key is null || key.Length is < 16 or > 128 || key.Any(c => c is < '!' or > '~'))
            throw AppFault.Invalid("بيانات قبول العرض غير صالحة");

        await sessions.RequireLiveAsync(actor, ct);
        var offer = await offers.ReadOwnedAsync(actor.Id, offerId, ct) ?? throw AppFault.Missing();
        var receipt = await idempotency.ExecuteAsync(actor.Id, Operation, key,
            new AcceptancePayload(offerId, expectedVersion), TripTransaction.LockKey(offer.TripId),
            async () =>
            {
                if (preparedEstimate is null)
                    throw new AppFault(409, "state_conflict", "يلزم التحقق من موقع الكابتن قبل قبول العرض");
                return await participant.StageAcceptAsync(actor, offer.TripId, offerId,
                    expectedVersion, preparedEstimate, presenceLimit, ct);
            }, ct);
        // A replay may have waited behind another command. Recheck the session
        // before disclosing the receipt. Writes independently fence the session
        // inside StageAcceptAsync. No additional state changes on replay.
        await sessions.RequireLiveAsync(actor, ct);
        return receipt;
    }

    private sealed record AcceptancePayload(Guid OfferId, long ExpectedVersion);
}
