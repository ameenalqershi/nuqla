using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Support;

/// <summary>Who an operational notice reaches: active accounts of one city, or of every city when
/// the sender's own assignment covers them all. The sender is checked again when it is delivered.</summary>
public sealed class LiveNoticeAudience(NuqlaDbContext db, TimeProvider clock) : INoticeAudienceAuthority, INoticePublicationAuthority
{
    public async Task<IReadOnlyCollection<Guid>?> ResolveAsync(AuthenticatedActor actor, string operation, string audience, Guid? cityId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (!await db.Set<LoginSession>().AsNoTracking().AnyAsync(s => s.Id == actor.SessionId && s.ActorId == actor.Id &&
                s.RevokedAt == null && s.UsedAt == null && s.CreatedAt <= now && s.AccessExpiresAt > now, ct)) return null;
        return await MayReachAsync(actor.Id, operation, cityId, ct) ? await Audience(audience, cityId)
            .Take(NoticeDraft.MaxRecipients + 1).ToArrayAsync(ct) : null;
    }

    /// <summary>The design sends operational notices only, so the marketing choice does not apply.</summary>
    public async Task<PublicationEligibility?> ReauthorizeAsync(NoticeDraft draft, IReadOnlyCollection<Guid> confirmedRecipients, CancellationToken ct)
    {
        if (!await MayReachAsync(draft.CreatorId, "sendNotification", draft.CityId, ct)) return null;
        var ids = await Audience(draft.Audience, draft.CityId).Where(id => confirmedRecipients.Contains(id)).ToArrayAsync(ct);
        return new(ids, IsMarketing: false);
    }

    private async Task<bool> MayReachAsync(Guid sender, string operation, Guid? cityId, CancellationToken ct)
    {
        var permission = "eng-02." + operation;
        if (!await db.Set<UserAccount>().AsNoTracking().AnyAsync(a => a.Id == sender && a.Role == "control" && a.Status == "active" &&
                a.Permissions.Contains(permission), ct)) return false;
        return await db.Set<StaffAssignment>().AsNoTracking().AnyAsync(a => a.ActorId == sender && (a.CityId == null || a.CityId == cityId), ct);
    }

    private IQueryable<Guid> Audience(string audience, Guid? city)
    {
        var accounts = db.Set<UserAccount>().AsNoTracking().Where(a => a.Status == "active");
        var captains = accounts.Where(a => a.Role == "captain" && (city == null ||
            db.Set<CaptainRegistrationRecord>().Any(r => r.CaptainId == a.Id && r.CityId == city))).Select(a => a.Id);
        // A rider belongs to the cities they travelled in; one without a trip has no city yet and hears from each.
        var riders = accounts.Where(a => a.Role == "rider" && (city == null || !db.Set<TripLifecycle>().Any(t => t.RiderId == a.Id) ||
            db.Set<TripLifecycle>().Any(t => t.RiderId == a.Id && db.Set<ServiceZoneRow>().Any(z => z.Id == t.ZoneId && z.CityId == city)))).Select(a => a.Id);
        var staff = accounts.Where(a => a.Role == "control" && db.Set<StaffAssignment>().Any(s => s.ActorId == a.Id &&
            (city == null || s.CityId == null || s.CityId == city))).Select(a => a.Id);
        var chosen = audience switch
        {
            "captains" => captains, "riders" => riders, "staff" => staff, "all" => captains.Concat(riders).Concat(staff),
            _ => throw new InvalidOperationException("Unknown notice audience."),
        };
        return chosen.OrderBy(id => id);
    }
}
