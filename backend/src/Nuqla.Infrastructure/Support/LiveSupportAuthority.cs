using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;

namespace Nuqla.Infrastructure.Support;

/// <summary>Real trips, staff and names behind support tickets.</summary>
public sealed class LiveSupportAuthority(DbContext db) : ISupportTripAuthority, ISupportAssignmentAuthority, ISupportTicketFacts
{
    public Task<bool> IsParticipantAsync(Guid actorId, string role, Guid tripId, CancellationToken ct) =>
        db.Set<TripLifecycle>().AsNoTracking().AnyAsync(t => t.Id == tripId &&
            (role == "rider" ? t.RiderId == actorId : role == "captain" && t.CaptainId == actorId), ct);

    // City scope is already part of the resource policy.
    public Task<bool> CanTriageAsync(AuthenticatedActor actor, SupportTicket ticket, CancellationToken ct) => Task.FromResult(false);

    /// <summary>A ticket goes back to the queue, or to someone who can both reach and answer it.</summary>
    public async Task<bool> CanAssignAsync(AuthenticatedActor actor, SupportTicket ticket, Guid? targetStaffId, CancellationToken ct) =>
        targetStaffId is not { } target || StaffScope.Tickets(db, target) is { } scope && await scope.ContainsAsync(ticket.Id, ct) &&
        await db.Set<UserAccount>().AsNoTracking().AnyAsync(a => a.Id == target && a.Role == "control" && a.Status == "active" &&
            a.Permissions.Contains("eng-02.getTicket") && a.Permissions.Contains("eng-02.addTicketMessage"), ct);

    public async Task<SupportTicketFacts> ReadAsync(AuthenticatedActor actor, SupportTicket ticket, CancellationToken ct)
    {
        Guid[] ids = [ticket.RequesterId, ticket.AssignedStaffId ?? Guid.Empty];
        var names = await db.Set<UserAccount>().AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName, ct);
        // A rider or captain is not told which employee handles the ticket.
        return new(names.GetValueOrDefault(ticket.RequesterId),
            actor.Role == "control" && ticket.AssignedStaffId is { } staff ? names.GetValueOrDefault(staff) : null,
            ticket.TripId is { } trip ? "NU-" + trip.ToString("N") : null);
    }
}
