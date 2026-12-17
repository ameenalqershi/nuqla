using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Support;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Authorization;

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
        TicketRequesterRole? requesterRole, Guid? after, int take, CancellationToken ct, TicketStatus? status = null, Guid? requesterId = null)
    {
        var query = db.Set<SupportTicket>().AsNoTracking();
        if (requesterRole is { } role) query = query.Where(t => t.RequesterId == actorId && t.RequesterRole == role);
        else
        {
            // Staff see the shared queue of their city, not only what is already theirs.
            var scope = StaffScope.Tickets(db, actorId);
            query = scope is null ? query.Where(t => t.AssignedStaffId == actorId)
                : query.Where(t => t.AssignedStaffId == actorId || scope.Contains(t.Id));
        }
        if (status is { } wanted) query = query.Where(t => t.Status == wanted);
        if (requesterId is { } person) query = query.Where(t => t.RequesterId == person);
        // Rank: safety, waiting, in progress, closed. A requester simply sees the newest first.
        var ranked = query.Select(t => new { Ticket = t, Rank = requesterRole != null ? 0 : t.Status == TicketStatus.Closed ? 3 :
            t.Category == SupportTicket.SafetyCategory ? 0 : t.Status == TicketStatus.Open ? 1 : 2 });
        // Waiting work is served oldest first; history and personal lists newest first.
        var newest = requesterRole is not null || status == TicketStatus.Closed;
        if (after is { } id)
        {
            var last = await ranked.Where(x => x.Ticket.Id == id).Select(x => new { x.Rank, x.Ticket.CreatedAt }).SingleOrDefaultAsync(ct);
            if (last is null) return [];
            ranked = newest
                ? ranked.Where(x => x.Rank > last.Rank || x.Rank == last.Rank && (x.Ticket.CreatedAt < last.CreatedAt ||
                    x.Ticket.CreatedAt == last.CreatedAt && x.Ticket.Id.CompareTo(id) < 0))
                : ranked.Where(x => x.Rank > last.Rank || x.Rank == last.Rank && (x.Ticket.CreatedAt > last.CreatedAt ||
                    x.Ticket.CreatedAt == last.CreatedAt && x.Ticket.Id.CompareTo(id) > 0));
        }
        var ordered = ranked.OrderBy(x => x.Rank);
        ordered = newest ? ordered.ThenByDescending(x => x.Ticket.CreatedAt).ThenByDescending(x => x.Ticket.Id)
            : ordered.ThenBy(x => x.Ticket.CreatedAt).ThenBy(x => x.Ticket.Id);
        return await ordered.Take(take).Select(x => x.Ticket).ToListAsync(ct);
    }

    public Task<RecipientNotice?> GetNoticeAsync(Guid recipientId, Guid id, CancellationToken ct) =>
        db.Set<RecipientNotice>().SingleOrDefaultAsync(n => n.RecipientId == recipientId && n.Id == id, ct);

    public async Task<IReadOnlyList<RecipientNotice>> ListNoticesAsync(Guid recipientId,
        Guid? after, int take, CancellationToken ct) =>
        await db.Set<RecipientNotice>().AsNoTracking()
            .Where(n => n.RecipientId == recipientId && n.Kind != RecipientNotice.OfferKind)
            // Newest first; the cursor names the last notice already shown.
            .Where(n => after == null || db.Set<RecipientNotice>().Any(l => l.Id == after && l.RecipientId == recipientId &&
                (n.CreatedAt < l.CreatedAt || n.CreatedAt == l.CreatedAt && n.Id.CompareTo(l.Id) < 0)))
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(take).ToListAsync(ct);
}
