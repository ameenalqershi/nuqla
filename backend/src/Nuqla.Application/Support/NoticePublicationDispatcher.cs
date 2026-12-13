using Nuqla.Application.Common;
using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

public enum PublicationDispatchResult { Missing, NotDue, ScopeBlocked, AlreadyProcessed, Processed }

public sealed record PublicationRequest(Guid Id, IReadOnlyCollection<Guid> Recipients,
    DateTimeOffset NotBefore, bool Processed);

public sealed record PublicationEligibility(IReadOnlyCollection<Guid> RecipientIds, bool IsMarketing);

/// <summary>Durable ID-02 publication authority, not a fabricated session.
/// Revalidate the original creator's current authority, content classification
/// and current eligible scope at execution time. Null means hold for review.</summary>
public interface INoticePublicationAuthority
{
    Task<PublicationEligibility?> ReauthorizeAsync(NoticeDraft draft,
        IReadOnlyCollection<Guid> confirmedRecipients, CancellationToken ct);
}

public sealed record PublicationRecipient(Guid Id, bool PushEnabled, bool MarketingEnabled);

public interface INoticePublicationQueue
{
    Task<IReadOnlyList<Guid>> ReadDueAsync(DateTimeOffset now, Guid? after, int take, CancellationToken ct);
}

public interface INoticePublicationStore
{
    Task<PublicationRequest?> ReadAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<PublicationRecipient>> ReadEligibleAccountsAsync(string audience,
        IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task CompleteAsync(Guid id, DateTimeOffset now, CancellationToken ct);
}

/// <summary>Consumes a confirmed publication into private inbox rows and optional
/// push requests atomically. Does not send external push or claim delivery.</summary>
public sealed class NoticePublicationDispatcher(INoticePublicationStore publications,
    INoticeBroadcastStore drafts, INoticePublicationAuthority authority, ISupportNoticeStore notices,
    IUnitOfWork work, TimeProvider clock)
{
    public async Task<PublicationDispatchResult> DispatchAsync(Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty) throw new ArgumentException("Publication ID required.");
        await using var tx = await work.BeginAsync("notice-publication:" + id, ct);
        var request = await publications.ReadAsync(id, ct);
        if (request is null) return PublicationDispatchResult.Missing;
        if (request.Processed) return PublicationDispatchResult.AlreadyProcessed;
        var draft = await drafts.FindAsync(id, false, ct);
        if (draft?.ConfirmedAt is not { } confirmed || request.Id != draft.Id ||
            !draft.MatchesRecipients(request.Recipients) || request.NotBefore < confirmed ||
            (draft.ScheduledAt is { } scheduled && scheduled != request.NotBefore))
            throw new InvalidOperationException("Publication integrity mismatch.");
        var now = clock.GetUtcNow();
        if (now < request.NotBefore) return PublicationDispatchResult.NotDue;
        var scope = await authority.ReauthorizeAsync(draft, request.Recipients, ct);
        if (scope is null) return PublicationDispatchResult.ScopeBlocked;
        var approved = NoticeDraft.CanonicalRecipients(scope.RecipientIds);
        if (!approved.ToHashSet().IsSubsetOf(request.Recipients))
            throw new InvalidOperationException("Publication scope cannot expand after confirmation.");
        var rows = await publications.ReadEligibleAccountsAsync(draft.Audience, approved, ct);
        if (rows.Select(r => r.Id).Distinct().Count() != rows.Count ||
            rows.Any(r => !approved.Contains(r.Id)))
            throw new InvalidOperationException("Publication account scope mismatch.");
        now = clock.GetUtcNow();
        if (now < request.NotBefore) return PublicationDispatchResult.NotDue;
        foreach (var account in rows)
        {
            // Opt-out applies to both inbox and push for marketing content.
            if (scope.IsMarketing && !account.MarketingEnabled) continue;
            var notice = new RecipientNotice(account.Id, draft.Title, draft.Body,
                "broadcast", now, draft.Id, "publication");
            notices.Stage(notice, account.PushEnabled);
        }
        // One transaction commits both the materialized notices and consumption
        // marker. The publication-specific lock serializes competing consumers.
        await publications.CompleteAsync(id, now, ct);
        await tx.CommitAsync(ct);
        return PublicationDispatchResult.Processed;
    }
}
