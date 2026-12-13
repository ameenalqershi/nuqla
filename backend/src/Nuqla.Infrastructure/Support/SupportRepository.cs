using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Support;

/// <summary>Uses the caller's shared transaction; production registration must bind
/// the very same NuqlaDbContext instance used by IIdempotentCommand and IUnitOfWork.</summary>
public sealed class SupportRepository(DbContext db) : ISupportRepository
{
    public Task<SupportTicket?> GetTicketAsync(Guid id, bool forUpdate, CancellationToken ct)
    {
        var query = forUpdate ? db.Set<SupportTicket>().AsTracking() :
            db.Set<SupportTicket>().AsNoTracking();
        return query.SingleOrDefaultAsync(t => t.Id == id, ct);
    }

    public void AddTicket(SupportTicket ticket) => db.Set<SupportTicket>().Add(ticket);

    public async Task<IReadOnlyList<SupportTicket>> ListTicketsAsync(Guid actorId,
        TicketRequesterRole? requesterRole, Guid? after, int take, CancellationToken ct)
    {
        var query = db.Set<SupportTicket>().AsNoTracking();
        query = requesterRole is { } role
            ? query.Where(t => t.RequesterId == actorId && t.RequesterRole == role)
            : query.Where(t => t.AssignedStaffId == actorId);
        return await query.Where(t => after == null || t.Id.CompareTo(after.Value) > 0)
            .OrderBy(t => t.Id).Take(take).ToListAsync(ct);
    }

    public Task<RecipientNotice?> GetNoticeAsync(Guid recipientId, Guid id, CancellationToken ct) =>
        db.Set<RecipientNotice>().SingleOrDefaultAsync(n => n.RecipientId == recipientId && n.Id == id, ct);

    public async Task<IReadOnlyList<RecipientNotice>> ListNoticesAsync(Guid recipientId,
        Guid? after, int take, CancellationToken ct) =>
        await db.Set<RecipientNotice>().AsNoTracking()
            .Where(n => n.RecipientId == recipientId && (after == null || n.Id.CompareTo(after.Value) > 0))
            .OrderBy(n => n.Id).Take(take).ToListAsync(ct);
}
