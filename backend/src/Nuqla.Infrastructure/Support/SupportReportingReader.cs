using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.Json;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.Support;

/// <summary>Candidate read-only projection for ADM-01. No global scan, no ticket
/// contents, no implicit ENG permission reuse, no unsupported alert mapping.
/// Bound complete ID scope is a proposed policy; larger scopes stay unavailable.</summary>
public sealed class SupportReportingReader(DbContext db, ISupportReportingScope authority, TimeProvider clock)
    : ISupportReportingReader
{
    private const int MaxTickets = 1000;

    public Task<SupportReportFacts?> ReadAsync(AuthenticatedActor actor, SupportReportRequest request, CancellationToken ct) =>
        ReadAtAsync(actor, request, clock.GetUtcNow(), ct);

    public async Task<bool> IsCurrentAsync(AuthenticatedActor actor, SupportReportRequest request, SupportReportFacts facts, CancellationToken ct)
    {
        if (facts.ObservedAt > clock.GetUtcNow()) return false;
        var current = await ReadAtAsync(actor, request, facts.ObservedAt, ct);
        return current == facts;
    }

    private async Task<SupportReportFacts?> ReadAtAsync(AuthenticatedActor actor, SupportReportRequest request,
        DateTimeOffset observedAt, CancellationToken ct)
    {
        var dashboard = request.Operation == "getDashboard";
        if ((!dashboard && request.Operation != "getRiderReport") || request.CityId == Guid.Empty ||
            request.ZoneId == Guid.Empty || request.CategoryId == Guid.Empty || request.PaymentMethodId == Guid.Empty ||
            (request.Status is not null && (string.IsNullOrWhiteSpace(request.Status) || request.Status.Any(char.IsControl))) ||
            (dashboard && (request.From != null || request.To != null || request.ZoneId != null ||
                request.CategoryId != null || request.PaymentMethodId != null || request.Status != null)) ||
            (!dashboard && (request.From is null || request.To is null || request.From >= request.To || request.To > observedAt)))
            return null;
        if (!await CurrentAsync(actor, request.Operation, ct)) return null;
        var scope = await authority.ResolveAsync(actor, request, observedAt, ct);
        var ids = ValidIds(scope);
        if (ids is null) return null;
        // Only project fields needed for the aggregate. Missing rows make the
        // authority snapshot incomplete; never report a misleading partial count.
        var rows = await ReadRowsAsync(ids, ct);
        if (rows.Length != ids.Length || rows.Any(t => t.CreatedAt > observedAt) ||
            (!dashboard && rows.Any(t => t.RequesterRole != TicketRequesterRole.Rider ||
                t.CreatedAt < request.From || t.CreatedAt >= request.To))) return null;
        var refreshed = await authority.ResolveAsync(actor, request, observedAt, ct);
        var currentIds = ValidIds(refreshed);
        if (currentIds is null || refreshed!.Revision != scope!.Revision ||
            !ids.SequenceEqual(currentIds)) return null;
        // The scope authority can await other modules while a ticket changes.
        // Re-read the exact bounded cohort after that await, not just its count.
        // This detects changes during the scope round-trip; it does not claim
        // a distributed lock or replace the consumer's final IsCurrentAsync.
        var confirmedRows = await ReadRowsAsync(ids, ct);
        if (!rows.SequenceEqual(confirmedRows) ||
            !await CurrentAsync(actor, request.Operation, ct)) return null;
        // Evidence binds the exact selection, actor, original observation and
        // authorized row revisions. Only a digest leaves this module.
        var evidence = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            actor.Id, actor.SessionId, request, observedAt, scope.Revision,
            rows
        })));
        return new(dashboard ? "openSupportTickets" : "riderComplaintTickets",
            dashboard ? rows.Count(t => t.Status is TicketStatus.Open or TicketStatus.InProgress) : rows.Length,
            observedAt, scope.Revision, evidence);
    }

    private sealed record TicketRevision(Guid Id, TicketStatus Status, TicketRequesterRole RequesterRole,
        DateTimeOffset CreatedAt, long Version);

    private async Task<TicketRevision[]> ReadRowsAsync(Guid[] ids, CancellationToken ct)
    {
        var rows = await db.Set<SupportTicket>().AsNoTracking().Where(t => ids.Contains(t.Id))
            .Select(t => new TicketRevision(t.Id, t.Status, t.RequesterRole, t.CreatedAt, t.Version)).ToListAsync(ct);
        return rows.OrderBy(t => t.Id).ToArray();
    }

    private static Guid[]? ValidIds(SupportReportTicketScope? scope)
    {
        if (scope is not { IsComplete: true } || string.IsNullOrWhiteSpace(scope.Revision) || scope.Revision.Length > 256 ||
            scope.TicketIds is null || scope.TicketIds.Count > MaxTickets) return null;
        var ids = scope.TicketIds.Take(MaxTickets + 1).Order().ToArray();
        return ids.Length <= MaxTickets && ids.All(x => x != Guid.Empty) &&
            ids.Distinct().Count() == ids.Length ? ids : null;
    }

    private async Task<bool> CurrentAsync(AuthenticatedActor actor, string operation, CancellationToken ct)
    {
        var permission = "adm-01." + operation;
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains(permission, StringComparer.Ordinal)) return false;
        var now = clock.GetUtcNow();
        var account = await (from session in db.Set<LoginSession>().AsNoTracking()
            join user in db.Set<UserAccount>().AsNoTracking() on session.ActorId equals user.Id
            where session.Id == actor.SessionId && session.ActorId == actor.Id &&
                session.RevokedAt == null && session.UsedAt == null && session.CreatedAt <= now &&
                session.AccessExpiresAt > now && user.Role == "control" && user.Status == "active"
            select user).SingleOrDefaultAsync(ct);
        return account is not null && account.Permissions.Contains(permission, StringComparer.Ordinal);
    }
}
