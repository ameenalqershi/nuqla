using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Support;

public sealed class NoticePublicationStore(DbContext db) : INoticePublicationStore, INoticePublicationQueue
{
    private const string EventType = "support.notice.broadcast.requested";

    public async Task<IReadOnlyList<Guid>> ReadDueAsync(DateTimeOffset now, Guid? after, int take, CancellationToken ct)
    {
        if (take is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(take));
        // Use the immutable draft timestamp for candidate discovery; dispatcher
        // validates the exact outbox payload under the transaction before effects.
        var query = from message in db.Set<OutboxMessage>().AsNoTracking()
                    join draft in db.Set<NoticeDraft>().AsNoTracking() on message.Id equals draft.Id
                    where message.EventType == EventType && message.PublishedAt == null &&
                          draft.ConfirmedAt != null && (draft.ScheduledAt ?? message.OccurredAt) <= now &&
                          (after == null || message.Id.CompareTo(after.Value) > 0)
                    orderby message.Id
                    select message.Id;
        return await query.Take(take).ToListAsync(ct);
    }

    public async Task<PublicationRequest?> ReadAsync(Guid id, CancellationToken ct)
    {
        RequireTransaction();
        var message = await db.Set<OutboxMessage>().AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == id && m.EventType == EventType, ct);
        if (message is null) return null;
        using var document = JsonDocument.Parse(message.Payload);
        var root = document.RootElement;
        if (root.GetProperty("publicationId").GetGuid() != id)
            throw new InvalidOperationException("Publication identity mismatch.");
        return new PublicationRequest(id, root.GetProperty("recipientIds").EnumerateArray()
            .Select(x => x.GetGuid()).ToArray(), root.GetProperty("notBefore").GetDateTimeOffset(),
            message.PublishedAt is not null);
    }

    public async Task<IReadOnlyList<PublicationRecipient>> ReadEligibleAccountsAsync(string audience,
        IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        RequireTransaction();
        var query = db.Set<UserAccount>().AsNoTracking().Where(a => ids.Contains(a.Id) && a.Status == "active");
        query = audience switch
        {
            "riders" => query.Where(a => a.Role == "rider"),
            "captains" => query.Where(a => a.Role == "captain"),
            "staff" => query.Where(a => a.Role == "control"),
            "all" => query.Where(a => a.Role == "rider" || a.Role == "captain" || a.Role == "control"),
            _ => throw new InvalidOperationException("Unknown publication audience.")
        };
        return await query.OrderBy(a => a.Id).Select(a => new PublicationRecipient(
            a.Id, a.PushEnabled, a.MarketingEnabled)).ToListAsync(ct);
    }

    public async Task CompleteAsync(Guid id, DateTimeOffset now, CancellationToken ct)
    {
        RequireTransaction();
        var affected = await db.Set<OutboxMessage>()
            .Where(m => m.Id == id && m.EventType == EventType && m.PublishedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.PublishedAt, (DateTimeOffset?)now), ct);
        if (affected != 1) throw new InvalidOperationException("Publication consumption conflict.");
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Publication dispatch requires the caller transaction.");
    }
}
