using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Support;

/// <summary>External resource authorities are implemented by their owning modules.
/// No permissive default is provided; application composition must explicitly supply them.</summary>
public interface ISupportTripAuthority
{
    Task<bool> IsParticipantAsync(Guid actorId, string role, Guid tripId, CancellationToken ct);
}
public interface ISupportAttachmentAuthority
{
    Task<IReadOnlyList<Attachment>> GetOwnedReadyAsync(Guid actorId, IReadOnlyList<Guid> ids, CancellationToken ct);
    Task LinkOwnedReadyAsync(Guid actorId, Guid ticketId, IReadOnlyList<Guid> ids, CancellationToken ct);
    Task<IReadOnlyList<Attachment>> GetTicketLinkedReadyAsync(Guid ticketId, IReadOnlyList<Guid> ids, CancellationToken ct);
}

public sealed class SupportResourcePolicy(DbContext db, ISupportTripAuthority trips,
    ISupportAttachmentAuthority attachments) : ISupportResourcePolicy
{
    public async Task<bool> CanAccessTicketAsync(AuthenticatedActor actor, SupportTicket ticket,
        string operation, CancellationToken ct)
    {
        // Conservative assigned-only scope. Unassigned queue/triage needs ID-02 policy.
        if (actor.Role != "control" || ticket.AssignedStaffId != actor.Id) return false;
        var account = await db.Set<UserAccount>().AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == actor.Id && a.Status == "active" && a.Role == "control", ct);
        return account is not null && actor.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal)
            && account.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal);
    }

    public Task<bool> CanLinkTripAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct) =>
        actor.Role is "rider" or "captain" && actor.Id != Guid.Empty && tripId != Guid.Empty
            ? trips.IsParticipantAsync(actor.Id, actor.Role, tripId, ct)
            : Task.FromResult(false);

    public Task<IReadOnlyList<Attachment>> AuthorizeAttachmentsAsync(AuthenticatedActor actor,
        IReadOnlyList<Guid> ids, CancellationToken ct) =>
        attachments.GetOwnedReadyAsync(actor.Id, ids, ct);

    public Task LinkAttachmentsAsync(AuthenticatedActor actor, Guid ticketId, IReadOnlyList<Guid> ids, CancellationToken ct) =>
        attachments.LinkOwnedReadyAsync(actor.Id, ticketId, ids, ct);

    public async Task<IReadOnlyList<Attachment>> ReadTicketAttachmentsAsync(AuthenticatedActor actor,
        SupportTicket ticket, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var owner = actor.Id == ticket.RequesterId &&
            ((actor.Role == "rider" && ticket.RequesterRole == TicketRequesterRole.Rider) ||
             (actor.Role == "captain" && ticket.RequesterRole == TicketRequesterRole.Captain));
        // The application already authorizes the exact operation; recheck resource scope.
        if (!owner && (actor.Role != "control" || ticket.AssignedStaffId != actor.Id))
            return [];
        var linked = ticket.Messages.SelectMany(m => m.AttachmentIds).ToHashSet();
        if (ids.Any(id => !linked.Contains(id))) return [];
        return await attachments.GetTicketLinkedReadyAsync(ticket.Id, ids, ct);
    }
}
