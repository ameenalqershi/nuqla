using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Support;

public sealed class SupportAttachmentAuthority(DbContext db) : ISupportAttachmentAuthority
{
    public async Task<IReadOnlyList<Attachment>> GetOwnedReadyAsync(Guid actorId,
        IReadOnlyList<Guid> ids, CancellationToken ct) =>
        (await db.Set<SupportAttachment>().AsNoTracking()
            .Where(a => ids.Contains(a.Id) && a.OwnerId == actorId &&
                a.Purpose == SupportAttachment.TicketPurpose &&
                a.Status == AttachmentUploadStatus.Ready && a.ObjectVersion != null)
            .ToListAsync(ct)).Select(Map).ToArray();

    public async Task<IReadOnlyList<Attachment>> GetTicketLinkedReadyAsync(Guid ticketId,
        IReadOnlyList<Guid> ids, CancellationToken ct) =>
        (await db.Set<SupportAttachment>().AsNoTracking()
            .Where(a => ids.Contains(a.Id) && a.TicketId == ticketId &&
                a.Status == AttachmentUploadStatus.Ready && a.ObjectVersion != null)
            .ToListAsync(ct)).Select(Map).ToArray();

    public async Task LinkOwnedReadyAsync(Guid actorId, Guid ticketId,
        IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return;
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Attachment link requires the ticket transaction.");
        var rows = await db.Set<SupportAttachment>()
            .Where(a => ids.Contains(a.Id) && a.OwnerId == actorId &&
                a.Purpose == SupportAttachment.TicketPurpose &&
                a.Status == AttachmentUploadStatus.Ready && a.ObjectVersion != null)
            .OrderBy(a => a.Id).ToListAsync(ct);
        if (rows.Count != ids.Count) throw AppFault.Missing();
        if (rows.Any(a => a.TicketId != null && a.TicketId != ticketId))
            throw new AppFault(409, "state_conflict", "المرفق مرتبط بتذكرة أخرى");
        foreach (var row in rows) row.Link(actorId, ticketId);
    }

    private static Attachment Map(SupportAttachment a) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes);
}
