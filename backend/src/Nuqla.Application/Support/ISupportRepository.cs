using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

/// <summary>Implementations must enforce transactional writes, stable pagination and
/// authorization scope. No in-memory production fallback is permitted.</summary>
public interface ISupportRepository
{
    Task<SupportTicket?> GetTicketAsync(Guid id, bool forUpdate, CancellationToken ct);
    void AddTicket(SupportTicket ticket);
    Task<IReadOnlyList<SupportTicket>> ListTicketsAsync(Guid actorId, TicketRequesterRole? requesterRole,
        Guid? after, int take, CancellationToken ct, TicketStatus? status = null, Guid? requesterId = null);
    Task<RecipientNotice?> GetNoticeAsync(Guid recipientId, Guid id, CancellationToken ct);
    Task<IReadOnlyList<RecipientNotice>> ListNoticesAsync(Guid recipientId, Guid? after,
        int take, CancellationToken ct);
}

public sealed record SupportTicketFacts(string? RequesterName, string? StaffName, string? TripReference);

/// <summary>Display names for tickets the caller was already allowed to read.</summary>
public interface ISupportTicketFacts
{
    Task<SupportTicketFacts> ReadAsync(AuthenticatedActor actor, SupportTicket ticket, CancellationToken ct);
}

/// <summary>Resource checks must use trusted server data, not client assertions.
/// Attachment reads are metadata only; signed access URLs are a separate operation.</summary>
public interface ISupportResourcePolicy
{
    Task<bool> CanAccessTicketAsync(AuthenticatedActor actor, SupportTicket ticket,
        string operation, CancellationToken ct);
    Task<bool> CanChangeAssignmentAsync(AuthenticatedActor actor, SupportTicket ticket, Guid? targetStaffId, CancellationToken ct);
    Task<bool> CanLinkTripAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct);
    Task<IReadOnlyList<Attachment>> AuthorizeAttachmentsAsync(AuthenticatedActor actor,
        IReadOnlyList<Guid> ids, CancellationToken ct);
    Task LinkAttachmentsAsync(AuthenticatedActor actor, Guid ticketId, IReadOnlyList<Guid> ids, CancellationToken ct);
    Task<IReadOnlyList<Attachment>> ReadTicketAttachmentsAsync(AuthenticatedActor actor,
        SupportTicket ticket, IReadOnlyList<Guid> ids, string operation, CancellationToken ct);
}
