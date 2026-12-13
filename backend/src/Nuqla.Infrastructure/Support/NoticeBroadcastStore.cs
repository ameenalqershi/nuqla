using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Support;

public sealed class NoticeBroadcastStore(DbContext db) : INoticeBroadcastStore
{
    public void Add(NoticeDraft draft) => db.Set<NoticeDraft>().Add(draft);

    public Task<NoticeDraft?> FindAsync(Guid id, bool forUpdate, CancellationToken ct) =>
        (forUpdate ? db.Set<NoticeDraft>().AsTracking() : db.Set<NoticeDraft>().AsNoTracking())
            .SingleOrDefaultAsync(d => d.Id == id, ct);

    public void StagePublication(NoticeDraft draft, IReadOnlyCollection<Guid> recipients, DateTimeOffset now)
    {
        if (db.Database.CurrentTransaction is null || draft.ConfirmedAt is null)
            throw new InvalidOperationException("Confirmed publication requires the caller transaction.");
        var canonical = NoticeDraft.CanonicalRecipients(recipients);
        if (!draft.MatchesRecipients(canonical))
            throw new InvalidOperationException("Recipient set changed.");
        // Internal IDs only; dispatcher reads immutable content from the draft.
        var payload = JsonSerializer.Serialize(new
        {
            publicationId = draft.Id,
            recipientIds = canonical,
            notBefore = draft.ScheduledAt ?? now
        });
        // Publication ID uniquely identifies its outbox event.
        db.Set<OutboxMessage>().Add(new OutboxMessage(draft.Id,
            "support.notice.broadcast.requested", payload, now));
    }
}
