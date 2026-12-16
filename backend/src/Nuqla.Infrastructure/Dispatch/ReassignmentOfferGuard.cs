using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Dispatch;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Dispatch;

/// <summary>Previous captains are excluded for the lifetime of this trip.
/// The requested replacement has exclusive offer eligibility until its
/// original deadline; after that normal verified dispatch resumes.</summary>
public static class ReassignmentOfferGuard
{
    public static async Task<bool> AllowsAsync(NuqlaDbContext db,Guid tripId,long version,
        Guid captain,DateTimeOffset now,CancellationToken ct)
    {
        if(await db.Set<TripAssignmentRelease>().AnyAsync(r=>r.TripId==tripId&&r.PreviousCaptainId==captain,ct))
            return false;
        var release=await db.Set<TripAssignmentRelease>().AsNoTracking().SingleOrDefaultAsync(
            r=>r.TripId==tripId&&r.ReleasedVersion==version,ct);
        return release is null||now>=release.TargetExpiresAt||release.TargetCaptainId==captain;
    }
}
