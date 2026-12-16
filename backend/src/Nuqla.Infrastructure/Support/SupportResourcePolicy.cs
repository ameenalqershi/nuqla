using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Authorization;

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

/// <summary>Durable ID-02 authority; no permissive default. Includes triage, escalation,
/// eligible assignee and explicit return-to-queue authorization.</summary>
public interface ISupportAssignmentAuthority
{
    Task<bool> CanTriageAsync(AuthenticatedActor actor, SupportTicket ticket, CancellationToken ct);
    Task<bool> CanAssignAsync(AuthenticatedActor actor, SupportTicket ticket, Guid? targetStaffId, CancellationToken ct);
}

public sealed class SupportResourcePolicy(DbContext db, ISupportTripAuthority trips,
    ISupportAttachmentAuthority attachments, ISupportAssignmentAuthority assignment) : ISupportResourcePolicy
{
    public async Task<bool> CanAccessTicketAsync(AuthenticatedActor actor, SupportTicket ticket,
        string operation, CancellationToken ct)
    {
        if (actor.Role != "control") return false;
        var account = await db.Set<UserAccount>().AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == actor.Id && a.Status == "active" && a.Role == "control", ct);
        if (account is null || !actor.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal) ||
            !account.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal)) return false;
        return ticket.AssignedStaffId == actor.Id ||
            StaffScope.Tickets(db, actor.Id) is { } scope && await scope.ContainsAsync(ticket.Id, ct) ||
            (operation == "updateTicket" && await assignment.CanTriageAsync(actor, ticket, ct));
    }

    public async Task<bool> CanChangeAssignmentAsync(AuthenticatedActor actor, SupportTicket ticket,
        Guid? targetStaffId, CancellationToken ct)
    {
        if (!await CanAccessTicketAsync(actor, ticket, "updateTicket", ct)) return false;
        if (targetStaffId is { } id && !await db.Set<UserAccount>().AsNoTracking().AnyAsync(a =>
            a.Id == id && a.Role == "control" && a.Status == "active", ct)) return false;
        return await assignment.CanAssignAsync(actor, ticket, targetStaffId, ct);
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
        SupportTicket ticket, IReadOnlyList<Guid> ids, string operation, CancellationToken ct)
    {
        var owner = actor.Id == ticket.RequesterId &&
            ((actor.Role == "rider" && ticket.RequesterRole == TicketRequesterRole.Rider) ||
             (actor.Role == "captain" && ticket.RequesterRole == TicketRequesterRole.Captain));
        // The application already authorizes the exact operation; recheck resource scope.
        if (!owner && !await CanAccessTicketAsync(actor, ticket, operation, ct))
            return [];
        var linked = ticket.Messages.SelectMany(m => m.AttachmentIds).ToHashSet();
        if (ids.Any(id => !linked.Contains(id))) return [];
        return await attachments.GetTicketLinkedReadyAsync(ticket.Id, ids, ct);
    }
}
