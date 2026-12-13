using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

/// <summary>Must resolve exact authorized active account IDs using durable actor,
/// city and audience scope, and current operation permission. Null means denied.
/// Never infer global/city scope from the operation permission alone.</summary>
public interface INoticeAudienceAuthority
{
    Task<IReadOnlyCollection<Guid>?> ResolveAsync(AuthenticatedActor actor, string operation,
        string audience, Guid? cityId, CancellationToken ct);
}

public interface INoticeBroadcastStore
{
    void Add(NoticeDraft draft);
    Task<NoticeDraft?> FindAsync(Guid id, bool forUpdate, CancellationToken ct);
    // Stage a durable publication request bound to the exact confirmed recipients.
    // The eventual dispatcher must recheck current account eligibility and scope,
    // honor scheduling and preferences, and deduplicate publication+recipient.
    void StagePublication(NoticeDraft draft, IReadOnlyCollection<Guid> recipients, DateTimeOffset now);
}

public sealed class NoticeBroadcastService(INoticeBroadcastStore store, INoticeAudienceAuthority authority,
    IUnitOfWork work, IIdempotentCommand commands, TimeProvider clock)
{
    public async Task<NoticePreview> PreviewAsync(AuthenticatedActor actor, NoticeInput input, CancellationToken ct)
    {
        Require(actor, "previewNotification");
        if (input.Audience is not ("riders" or "captains" or "staff" or "all"))
            throw AppFault.Invalid("الجمهور غير صالح");
        var ids = await Resolve(actor, "previewNotification", input.Audience, input.CityId, ct);
        NoticeDraft draft;
        try
        {
            draft = new NoticeDraft(actor.Id, input.Title, input.Body, input.Audience,
                ids, clock.GetUtcNow(), input.CityId, input.ScheduledAt);
        }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات المعاينة غير صالحة"); }
        await using var tx = await work.BeginAsync("notice-preview:" + actor.Id, ct);
        store.Add(draft);
        await tx.CommitAsync(ct);
        return new NoticePreview(draft.RecipientCount, draft.Audience, draft.Id,
            draft.ExpiresAt, draft.CityId, draft.ScheduledAt);
    }

    public async Task<Notice> ConfirmAsync(AuthenticatedActor actor, NoticeConfirmation request,
        string key, CancellationToken ct)
    {
        Require(actor, "sendNotification");
        var prior = await Owned(actor, request.PreviewId, false, ct);
        // Recheck current scope even before an idempotency replay.
        await Resolve(actor, "sendNotification", prior.Audience, prior.CityId, ct);
        return await commands.ExecuteAsync(actor.Id, "sendNotification", key, request,
            "notice-publication:" + request.PreviewId, async () =>
        {
            var draft = await Owned(actor, request.PreviewId, true, ct);
            var ids = await Resolve(actor, "sendNotification", draft.Audience, draft.CityId, ct);
            var now = clock.GetUtcNow();
            try { draft.Confirm(actor.Id, ids, now); }
            catch (InvalidOperationException) { throw new AppFault(409, "state_conflict", "انتهت المعاينة أو تغير الجمهور"); }
            catch (ArgumentException) { throw AppFault.Invalid("الجمهور غير صالح"); }
            store.StagePublication(draft, ids, now);
            // This is the publication receipt, not a recipient inbox row or proof of delivery.
            return new Notice(draft.Id, draft.Title, draft.Body, "broadcast", now);
        }, ct);
    }

    private async Task<NoticeDraft> Owned(AuthenticatedActor actor, Guid id, bool forUpdate, CancellationToken ct)
    {
        var draft = await store.FindAsync(id, forUpdate, ct);
        if (draft is null || draft.CreatorId != actor.Id) throw AppFault.Missing();
        return draft;
    }

    private async Task<Guid[]> Resolve(AuthenticatedActor actor, string operation, string audience,
        Guid? cityId, CancellationToken ct)
    {
        var ids = await authority.ResolveAsync(actor, operation, audience, cityId, ct);
        if (ids is null) throw AppFault.Forbidden();
        try { return NoticeDraft.CanonicalRecipients(ids); }
        catch (ArgumentException) { throw AppFault.Invalid("الجمهور غير صالح أو يتجاوز الحد المسموح"); }
    }

    private static void Require(AuthenticatedActor actor, string operation)
    {
        if (actor.Id == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal))
            throw AppFault.Forbidden();
    }
}
