using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Dispatch;

/// <summary>One bounded scheduler step. The cursor advances by trip and by
/// scanned captain rows, not by successful offers. A restart can safely
/// rediscover the page; actual duplicate prevention is transactional.</summary>
public sealed class DispatchCycleRunner(NuqlaDbContext db,TimeProvider clock,DispatchSweepService sweep)
{
    public sealed record Cursor(Guid? AfterTrip=null,Guid? ActiveTrip=null,Guid? AfterCaptain=null);
    public sealed record Step(Cursor Next,bool Wrapped,int Issued,int Expired,int Skipped,string? DeferredError=null);

    public async Task<Step> RunStepAsync(Cursor cursor,CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        if(cursor.AfterTrip==Guid.Empty||cursor.ActiveTrip==Guid.Empty||cursor.AfterCaptain==Guid.Empty||
            (cursor.ActiveTrip is null&&cursor.AfterCaptain is not null)||
            (cursor.ActiveTrip is not null&&cursor.AfterCaptain is null)||
            (cursor.ActiveTrip is {} active&&cursor.AfterTrip is {} after&&active.CompareTo(after)<=0))
            throw new ArgumentException("Invalid internal dispatch cursor.");
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Dispatch cycle owns a clean scope.");
        var now=clock.GetUtcNow();
        var activeTrips=db.Set<TripLifecycle>().AsNoTracking().Where(t=>
            t.Status==TripLifecycleStatus.Searching||
            db.Set<DispatchOffer>().Any(o=>o.TripId==t.Id&&o.State==DispatchOfferState.Pending&&o.ExpiresAt<=now));
        Guid? tripId=cursor.ActiveTrip;
        if(tripId is {} current&&!await activeTrips.AnyAsync(t=>t.Id==current,ct))
            return new(new(current),false,0,0,0);
        if(tripId is null)
            tripId=await activeTrips.Where(t=>cursor.AfterTrip==null||t.Id.CompareTo(cursor.AfterTrip.Value)>0)
                .OrderBy(t=>t.Id).Select(t=>(Guid?)t.Id).FirstOrDefaultAsync(ct);
        if(tripId is null)return new(new(),true,0,0,0);
        var id=tripId.Value;
        var expired=await sweep.ExpireAsync(id,ct);
        try
        {
            var batch=await sweep.IssuePageAsync(id,cursor.AfterCaptain,ct);
            if(batch.NextCursor is {} next&&
                (next==Guid.Empty||(cursor.AfterCaptain is {} old&&next.CompareTo(old)<=0)))
                throw new InvalidOperationException("Dispatch candidate scan did not advance.");
            var nextCursor=batch.NextCursor is {} captain
                ?new Cursor(cursor.AfterTrip,id,captain):new Cursor(id);
            return new(nextCursor,false,batch.Issued,expired,batch.Skipped);
        }
        catch(AppFault f) when(f.Status is 404 or 409 or 412 or 503)
        {
            // This trip is retried after wrapping; one failed provider or
            // stale category cannot permanently hold the cursor.
            return new(new(id),false,0,expired,0,f.Code);
        }
    }
}
