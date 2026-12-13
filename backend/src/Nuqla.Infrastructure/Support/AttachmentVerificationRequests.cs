using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Support;

public sealed class AttachmentVerificationRequests(DbContext db) : IAttachmentVerificationRequests, IAttachmentVerificationQueue
{
    private const string EventType = "support.attachment.verify.requested";

    public async Task<IReadOnlyList<Guid>> ReadPendingAsync(Guid? after, int take, CancellationToken ct)
    {
        if (take is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(take));
        return await db.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.EventType == EventType && m.PublishedAt == null &&
                (after == null || m.Id.CompareTo(after.Value) > 0))
            .OrderBy(m => m.Id).Select(m => m.Id).Take(take).ToListAsync(ct);
    }

    public async Task<AttachmentVerificationRequest?> ReadAsync(Guid eventId, CancellationToken ct)
    {
        var row = await db.Set<OutboxMessage>().AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == eventId && m.EventType == EventType, ct);
        if (row is null) return null;
        using var payload = JsonDocument.Parse(row.Payload);
        return new AttachmentVerificationRequest(row.Id,
            payload.RootElement.GetProperty("uploadId").GetGuid(), row.PublishedAt is not null);
    }

    public async Task CompleteAsync(Guid eventId, DateTimeOffset now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Verification consumption requires the attachment transaction.");
        var affected = await db.Set<OutboxMessage>()
            .Where(m => m.Id == eventId && m.EventType == EventType && m.PublishedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.PublishedAt, (DateTimeOffset?)now), ct);
        if (affected != 1) throw new InvalidOperationException("Verification consumption conflict.");
    }
}
