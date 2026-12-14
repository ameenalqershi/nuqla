using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Support;

public sealed class NoticePushStore(DbContext db) : INoticePushStore, INoticePushQueue
{
    private const string EventType = "support.notice.push.requested";

    public async Task<IReadOnlyList<Guid>> ReadPendingAsync(Guid? after, int take, CancellationToken ct)
    {
        if (take is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(take));
        return await db.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.EventType == EventType && m.PublishedAt == null &&
                (after == null || m.Id.CompareTo(after.Value) > 0))
            .OrderBy(m => m.Id).Select(m => m.Id).Take(take).ToListAsync(ct);
    }

    public async Task<NoticePushRequest?> ReadAsync(Guid eventId, CancellationToken ct)
    {
        RequireTransaction();
        var row = await db.Set<OutboxMessage>().AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == eventId && m.EventType == EventType, ct);
        if (row is null) return null;
        using var payload = JsonDocument.Parse(row.Payload);
        return new NoticePushRequest(row.Id, payload.RootElement.GetProperty("noticeId").GetGuid(),
            payload.RootElement.GetProperty("recipientId").GetGuid(), row.PublishedAt is not null);
    }

    public Task<RecipientNotice?> FindNoticeAsync(Guid noticeId, Guid recipientId, CancellationToken ct)
    {
        RequireTransaction();
        return db.Set<RecipientNotice>().AsTracking()
            .SingleOrDefaultAsync(n => n.Id == noticeId && n.RecipientId == recipientId, ct);
    }

    public Task<NoticePushEligibility?> ReadEligibilityAsync(Guid recipientId, CancellationToken ct)
    {
        RequireTransaction();
        return db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == recipientId && a.Status == "active")
            .Select(a => new NoticePushEligibility(a.PushEnabled, a.MarketingEnabled)).SingleOrDefaultAsync(ct);
    }

    public async Task CompleteAsync(Guid eventId, DateTimeOffset now, CancellationToken ct)
    {
        RequireTransaction();
        var affected = await db.Set<OutboxMessage>()
            .Where(m => m.Id == eventId && m.EventType == EventType && m.PublishedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.PublishedAt, (DateTimeOffset?)now), ct);
        if (affected != 1) throw new InvalidOperationException("Push consumption conflict.");
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Push consumption requires the caller transaction.");
    }
}
