using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Support;

/// <summary>Assigned-ticket-only projection. A broader reporting scope requires
/// explicit authorization, not merely the summary operation permission.</summary>
public sealed class SupportSummaryReader(DbContext db) : ISupportSummaryReader
{
    public async Task<int?> CountAssignedClosedAsync(AuthenticatedActor actor, DateTimeOffset from,
        DateTimeOffset through, CancellationToken ct)
    {
        const string permission = "eng-02.getSupportSummary";
        if (actor.Id == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains(permission, StringComparer.Ordinal))
            return null;
        var account = await db.Set<UserAccount>().AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == actor.Id && a.Role == "control" && a.Status == "active", ct);
        if (account is null || !account.Permissions.Contains(permission, StringComparer.Ordinal))
            return null;
        return await db.Set<SupportTicket>().AsNoTracking().CountAsync(t =>
            t.AssignedStaffId == actor.Id && t.Status == TicketStatus.Closed &&
            t.ClosedAt >= from && t.ClosedAt <= through, ct);
    }
}
