using Nuqla.Application.Common;
using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

public sealed record NoticePushRequest(Guid EventId, Guid NoticeId, Guid RecipientId, bool Processed);
public sealed record NoticePushEligibility(bool PushEnabled, bool MarketingEnabled);
public enum PushProviderOutcome { Retry, ConfirmedDelivery, PermanentFailure, Accepted }
public enum PushConsumptionResult { Missing, AlreadyProcessed, StateBlocked, Suppressed, Retry, Processed }

/// <summary>Trusted external adapter. Must enforce current recipient/device ownership
/// and consent immediately before delivery, use EventId as a durable idempotency key
/// or collapse key across retries/restarts, and expose confirmed delivery only on
/// authenticated delivery evidence. Acceptance by the push service finishes the
/// request but is never recorded as delivery. Only opaque IDs,
/// never ticket contents, broadcast text, credentials or private resource details.</summary>
public interface ISupportPushProvider
{
    Task<PushProviderOutcome> DeliverAsync(Guid eventId, Guid recipientId, Guid noticeId, CancellationToken ct);
}

public interface INoticePushQueue
{
    Task<IReadOnlyList<Guid>> ReadPendingAsync(Guid? after, int take, CancellationToken ct);
}

public interface INoticePushStore
{
    Task<NoticePushRequest?> ReadAsync(Guid eventId, CancellationToken ct);
    Task<RecipientNotice?> FindNoticeAsync(Guid noticeId, Guid recipientId, CancellationToken ct);
    Task<NoticePushEligibility?> ReadEligibilityAsync(Guid recipientId, CancellationToken ct);
    Task CompleteAsync(Guid eventId, DateTimeOffset now, CancellationToken ct);
}

/// <summary>Only consumes the support push event; external provider must deduplicate
/// by event ID because an external effect cannot share the database transaction.
/// Provider timeouts or unconfirmed acceptance leave the event pending.</summary>
public sealed class NoticePushConsumer(INoticePushStore store, ISupportPushProvider provider,
    IUnitOfWork work, TimeProvider clock)
{
    public async Task<PushConsumptionResult> ConsumeAsync(Guid eventId, CancellationToken ct)
    {
        if (eventId == Guid.Empty) throw new ArgumentException("Push event ID required.");
        await using var tx = await work.BeginAsync("support-push:" + eventId, ct);
        var request = await store.ReadAsync(eventId, ct);
        if (request is null) return PushConsumptionResult.Missing;
        if (request.Processed) return PushConsumptionResult.AlreadyProcessed;
        if (request.EventId != eventId || request.NoticeId != eventId || request.RecipientId == Guid.Empty)
            throw new InvalidOperationException("Push request integrity mismatch.");
        var notice = await store.FindNoticeAsync(request.NoticeId, request.RecipientId, ct);
        if (notice is null) return PushConsumptionResult.StateBlocked;
        if (notice.DeliveryStatus is NoticeDeliveryStatus.Delivered)
        {
            await store.CompleteAsync(eventId, clock.GetUtcNow(), ct);
            await tx.CommitAsync(ct);
            return PushConsumptionResult.AlreadyProcessed;
        }
        var eligibility = await store.ReadEligibilityAsync(request.RecipientId, ct);
        // Classification is not persisted on the notice. Fail closed for every
        // broadcast push when marketing consent is absent; inbox remains private.
        // A push delayed by an outage is stale; the inbox still has the notice.
        if (eligibility is null || !eligibility.PushEnabled || clock.GetUtcNow() - notice.CreatedAt > TimeSpan.FromDays(1) ||
            (notice.Kind == "broadcast" && !eligibility.MarketingEnabled))
        {
            await store.CompleteAsync(eventId, clock.GetUtcNow(), ct);
            await tx.CommitAsync(ct);
            return PushConsumptionResult.Suppressed;
        }
        var result = await provider.DeliverAsync(eventId, request.RecipientId, notice.Id, ct);
        if (result == PushProviderOutcome.Retry) return PushConsumptionResult.Retry;
        if (result == PushProviderOutcome.Accepted)
        {
            await store.CompleteAsync(eventId, clock.GetUtcNow(), ct);
            await tx.CommitAsync(ct);
            return PushConsumptionResult.Processed;
        }
        if (result is not (PushProviderOutcome.ConfirmedDelivery or PushProviderOutcome.PermanentFailure))
            throw new InvalidOperationException("Unknown push evidence.");
        var now = clock.GetUtcNow();
        notice.RecordDeliveryResult(result == PushProviderOutcome.ConfirmedDelivery
            ? NoticeDeliveryStatus.Delivered : NoticeDeliveryStatus.Failed, now);
        await store.CompleteAsync(eventId, now, ct);
        await tx.CommitAsync(ct);
        return PushConsumptionResult.Processed;
    }
}
