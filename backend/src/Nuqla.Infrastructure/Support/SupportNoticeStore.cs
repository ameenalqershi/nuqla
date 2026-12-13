using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Support;

/// <summary>Shares the support command's DbContext. Outbox requests are not proof of delivery.</summary>
public sealed class SupportNoticeStore(DbContext db) : ISupportNoticeStore
{
    public Task<SupportNoticePreferences?> GetActivePreferencesAsync(Guid recipientId, CancellationToken ct) =>
        db.Set<UserAccount>().AsNoTracking()
            .Where(a => a.Id == recipientId && a.Status == "active")
            .Select(a => new SupportNoticePreferences(a.Language, a.PushEnabled))
            .SingleOrDefaultAsync(ct);

    public void Stage(RecipientNotice notice, bool requestPush)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Support notice requires the caller transaction.");
        db.Set<RecipientNotice>().Add(notice);
        if (!requestPush) return;
        var payload = JsonSerializer.Serialize(new
        {
            noticeId = notice.Id,
            recipientId = notice.RecipientId
        });
        db.Set<OutboxMessage>().Add(new OutboxMessage(notice.Id,
            "support.notice.push.requested", payload, notice.CreatedAt));
    }
}
