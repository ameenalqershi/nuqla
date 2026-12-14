using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.CaptainOnboarding;

public sealed record OwnedDocumentReview(Guid Id, string Kind, Guid? VehicleId, long? DetailsVersion,
    DocumentReviewState State, long Version, DateTimeOffset ExpiresAt, bool Expired, bool Superseded);
public sealed record OwnedDocumentReviewPage(IReadOnlyList<OwnedDocumentReview> Items, string? NextCursor);

/// <summary>Internal owner-only metadata read. No file identifiers, links, reviewer
/// identity or audit references. The transport projection and approved treatment
/// of revoked/superseded rows remain separate from this exact historical view.
/// Actor is supplied by the authenticated server, never by request JSON.</summary>
public sealed class OwnedCaptainDocumentReader(DbContext db, TimeProvider clock)
{
    private async Task<bool> LiveAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await (from session in db.Set<LoginSession>().AsNoTracking()
                      join account in db.Set<UserAccount>().AsNoTracking() on session.ActorId equals account.Id
                      where session.Id == actor.SessionId && account.Id == actor.Id &&
                          account.Role == "captain" && account.Status == "active" &&
                          session.RevokedAt == null && session.UsedAt == null &&
                          session.CreatedAt <= now && session.AccessExpiresAt > now
                      select session.Id).AnyAsync(ct);
    }

    public async Task<OwnedDocumentReviewPage> ListAsync(AuthenticatedActor actor, string? cursor,
        int limit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "captain")
            throw AppFault.Forbidden();
        if (limit is < 1 or > 100) throw AppFault.Invalid("حد الصفحة غير صالح");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id) || id == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            after = id;
        }
        if (!await LiveAsync(actor, ct)) throw AppFault.Forbidden();

        var owned = db.Set<DocumentReview>().AsNoTracking().Where(x => x.CaptainId == actor.Id);
        // Compute supersession against the whole owned scope before pagination.
        // Never infer current approval from a historical approved row.
        var page = await owned.Where(x => after == null || x.Id.CompareTo(after.Value) > 0)
            .OrderBy(x => x.Id).Take(limit + 1)
            .Select(x => new
            {
                x.Id, x.Kind, x.VehicleId, x.DetailsVersion, x.State, x.Version, x.ExpiresAt,
                Superseded = owned.Any(other => other.Kind == x.Kind &&
                    other.VehicleId == x.VehicleId && other.DetailsVersion == x.DetailsVersion &&
                    other.SubmittedAt > x.SubmittedAt)
            }).ToListAsync(ct);
        if (!await LiveAsync(actor, ct)) throw AppFault.Forbidden();
        var now = clock.GetUtcNow();
        var items = page.Take(limit).Select(x => new OwnedDocumentReview(x.Id, x.Kind, x.VehicleId,
            x.DetailsVersion, x.State, x.Version, x.ExpiresAt, x.ExpiresAt <= now, x.Superseded)).ToArray();
        return new(items, page.Count > limit ? items[^1].Id.ToString("N") : null);
    }
}
