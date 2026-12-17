using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.Infrastructure.Profiles;

public sealed record RiderFilter(Guid? CityId, string? Status, string? Query);

/// <summary>Riders as staff may see them. Counts cover only the trips and tickets this
/// staff member may open, so a number never promises a row that the next list hides.</summary>
public sealed class RiderDirectoryService(NuqlaDbContext db, TimeProvider clock)
{
    public async Task<RiderAdminSummaryPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, RiderFilter filter, CancellationToken ct)
    {
        const string permission = "cus-01.listRiders";
        if (limit is < 1 or > 100) throw AppFault.Invalid("حد الصفحة غير صالح");
        if (filter.CityId == Guid.Empty || filter.Status is not (null or "active" or "suspended" or "pendingDeletion") ||
            filter.Query is { } text && (string.IsNullOrWhiteSpace(text) || text.Length > 100 || text.Any(char.IsControl)))
            throw AppFault.Invalid("معايير التصفية غير صالحة");
        Guid? after = null;
        if (cursor is not null)
            after = Guid.TryParseExact(cursor, "N", out var parsed) && parsed != Guid.Empty ? parsed : throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        return await ReadAsync(actor, permission, async scope =>
        {
            var riders = db.Set<UserAccount>().AsNoTracking().Where(a => a.Role == "rider" && !a.Phone.StartsWith(UserAccount.ErasedPhone) && scope.Contains(a.Id));
            if (filter.Status is { } status) riders = riders.Where(a => a.Status == status);
            if (filter.CityId is { } city)
                riders = riders.Where(a => db.Set<TripLifecycle>().Any(t => t.RiderId == a.Id && db.Set<ServiceZoneRow>().Any(z => z.Id == t.ZoneId && z.CityId == city)));
            if (filter.Query?.Trim() is { } query)
            {
                var pattern = "%" + query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                var reference = query.StartsWith("R-", StringComparison.OrdinalIgnoreCase) && query.Length == 10 && query[2..].All(char.IsAsciiHexDigit)
                    ? query[2..].ToLowerInvariant() : "none";
                riders = riders.Where(a => EF.Functions.ILike(a.FullName, pattern, "\\") || EF.Functions.ILike(a.Phone, pattern, "\\") || a.Id.ToString().StartsWith(reference));
            }
            if (after is { } id)
            {
                // The last rider may have left the filter since; it must still be in this actor's scope.
                var last = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == id && a.Role == "rider" && scope.Contains(a.Id))
                    .Select(a => new { a.CreatedAt }).SingleOrDefaultAsync(ct) ?? throw AppFault.Invalid("مؤشر الصفحة غير صالح");
                riders = riders.Where(a => a.CreatedAt < last.CreatedAt || a.CreatedAt == last.CreatedAt && a.Id.CompareTo(id) < 0);
            }
            // The newest customer first.
            var rows = await SummariesAsync(actor.Id, permission, riders.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Take(limit + 1), ct);
            return new RiderAdminSummaryPage(rows.Take(limit).ToArray(), rows.Count > limit ? rows[limit - 1].Profile.Id.ToString("N") : null);
        }, ct);
    }

    public async Task<RiderAdminSummary> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        const string permission = "cus-01.getRider";
        return await ReadAsync(actor, permission, async scope =>
        {
            var rows = await SummariesAsync(actor.Id, permission, db.Set<UserAccount>().AsNoTracking()
                .Where(a => a.Id == id && a.Role == "rider" && scope.Contains(a.Id)), ct);
            return rows.Count == 1 ? rows[0] : throw AppFault.Missing();
        }, ct);
    }

    /// <summary>The balance only, never the movements. Each look is in the audit log.</summary>
    public Task<Wallet> WalletAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        const string permission = "pay-01.getRiderWallet";
        return ReadAsync(actor, permission, async scope =>
        {
            var created = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == id && a.Role == "rider" && scope.Contains(a.Id))
                .Select(a => (DateTimeOffset?)a.CreatedAt).SingleOrDefaultAsync(ct) ?? throw AppFault.Missing();
            var (available, held) = await new WalletBook(db, clock).BalanceAsync(id, ct);
            var mine = db.Set<WalletPosting>().AsNoTracking().Where(p => p.ToOwnerId == id || p.FromOwnerId == id);
            var wallet = new Wallet(id, new(available, "YER"), new(held, "YER"), await mine.LongCountAsync(ct) + 1,
                await mine.MaxAsync(p => (DateTimeOffset?)p.OccurredAt, ct) ?? created);
            db.Add(new AuditEntry(actor.Id, "rider.wallet", "rider", id, null, Reference(id), clock.GetUtcNow()));
            await db.SaveChangesAsync(ct);
            return wallet;
        }, ct);
    }

    private async Task<T> ReadAsync<T>(AuthenticatedActor actor, string permission, Func<IQueryable<Guid>, Task<T>> read, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var now = clock.GetUtcNow();
        if (!await (from account in db.Set<UserAccount>().AsNoTracking()
            join session in db.Set<LoginSession>().AsNoTracking() on account.Id equals session.ActorId
            where account.Id == actor.Id && account.Role == "control" && account.Status == "active" && account.Permissions.Contains(permission) &&
                session.Id == actor.SessionId && session.RevokedAt == null && session.UsedAt == null && session.CreatedAt <= now && session.AccessExpiresAt > now
            select account.Id).AnyAsync(ct)) throw AppFault.Forbidden();
        var result = await read(StaffScope.Resources(db, actor.Id, permission, "rider", now));
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<List<RiderAdminSummary>> SummariesAsync(Guid actor, string permission, IQueryable<UserAccount> riders, CancellationToken ct)
    {
        var trips = StaffScope.Resources(db, actor, permission, "trip", clock.GetUtcNow());
        var visible = db.Set<TripLifecycle>().AsNoTracking().Where(t => trips.Contains(t.Id));
        var tickets = db.Set<SupportTicket>().AsNoTracking().Where(t => t.Status != TicketStatus.Closed && t.RequesterRole == TicketRequesterRole.Rider);
        tickets = StaffScope.Tickets(db, actor) is { } queue ? tickets.Where(t => queue.Contains(t.Id)) : tickets.Where(t => false);
        var rows = await riders.Select(a => new
        {
            a.Id, a.FullName, a.Phone, a.Email, a.Status, a.Version,
            Trips = visible.Count(t => t.RiderId == a.Id),
            Cancelled = visible.Count(t => t.RiderId == a.Id && t.Status == TripLifecycleStatus.Cancelled),
            Tickets = tickets.Count(t => t.RequesterId == a.Id),
            Rating = db.Set<TripParticipantRating>().Where(r => r.RecipientId == a.Id && r.ActorRole == "captain").Average(r => (double?)r.Score),
        }).ToListAsync(ct);
        // The emergency number belongs to somebody else, so staff do not see it here.
        return [.. rows.Select(r => new RiderAdminSummary(
            Profile: new Profile(r.Id, r.FullName, r.Phone, r.Status, r.Version, r.Email),
            TripCount: r.Trips, CancelledTripCount: r.Cancelled, OpenTicketCount: r.Tickets,
            ReferenceNumber: Reference(r.Id),
            Rating: r.Rating is { } score ? Math.Round(score, 1, MidpointRounding.AwayFromZero) : null))];
    }

    /// <summary>Short enough to read aloud, and the same for this rider forever.</summary>
    public static string Reference(Guid rider) => "R-" + rider.ToString("N")[..8].ToUpperInvariant();
}
