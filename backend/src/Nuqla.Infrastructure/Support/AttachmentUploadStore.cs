using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Support;

public sealed class AttachmentUploadStore(DbContext db) : IAttachmentUploadStore
{
    public Task<SupportAttachment?> FindAsync(Guid id, bool forUpdate, CancellationToken ct) =>
        (forUpdate ? db.Set<SupportAttachment>().AsTracking() : db.Set<SupportAttachment>().AsNoTracking())
            .SingleOrDefaultAsync(a => a.Id == id, ct);

    public void Add(SupportAttachment attachment) => db.Set<SupportAttachment>().Add(attachment);

    public void StageVerification(SupportAttachment attachment, DateTimeOffset now)
    {
        if (db.Database.CurrentTransaction is null ||
            attachment.Status != AttachmentUploadStatus.Verifying)
            throw new InvalidOperationException("Verification event requires a verifying upload in a transaction.");
        db.Set<OutboxMessage>().Add(new OutboxMessage(Guid.NewGuid(),
            "support.attachment.verify.requested", JsonSerializer.Serialize(new { uploadId = attachment.Id }), now));
    }
}
