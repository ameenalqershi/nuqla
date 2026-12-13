using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

public sealed class NoticeInboxService(ISupportRepository repository, IUnitOfWork work,
    TimeProvider clock)
{
    public async Task<NoticePage> ListAsync(AuthenticatedActor actor, string? cursor,
        int limit, CancellationToken ct)
    {
        RequireAccess(actor, "listNotifications");
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id) || id == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = id;
        }
        var rows = await repository.ListNoticesAsync(actor.Id, after, limit + 1, ct);
        if (rows.Any(x => x.RecipientId != actor.Id)) throw AppFault.Forbidden();
        return new NoticePage(rows.Take(limit).Select(Map).ToArray(),
            rows.Count > limit ? rows[limit - 1].Id.ToString("N") : null);
    }

    public async Task MarkReadAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        RequireAccess(actor, "readNotification");
        await using var tx = await work.BeginAsync("notice:" + actor.Id + ":" + id, ct);
        var notice = await repository.GetNoticeAsync(actor.Id, id, ct);
        if (notice is null || notice.RecipientId != actor.Id) throw AppFault.Missing();
        notice.MarkRead(actor.Id, clock.GetUtcNow());
        await tx.CommitAsync(ct);
    }

    private static void RequireAccess(AuthenticatedActor actor, string operation)
    {
        if (actor.Id == Guid.Empty || actor.Role is not ("rider" or "captain" or "control") ||
            (actor.Role == "control" && !actor.Permissions.Contains("eng-02." + operation,
                StringComparer.Ordinal)))
            throw AppFault.Forbidden();
    }

    private static Notice Map(RecipientNotice n) => new(n.Id, n.Title, n.Body, n.Kind,
        n.CreatedAt, n.ReadAt, n.ResourceId, n.ResourceKind);
}
