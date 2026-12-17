using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Creates the settlement of every closed week in which a captain collected
/// cash. The current week is never touched, so a settlement is always complete.</summary>
public sealed class CashSettlementCycleService(NuqlaDbContext db,TimeProvider clock,CashSettlementWeek week,CashSettlementDraftService drafts)
{
    /// <returns>Settlements created, and captains whose evidence did not agree.</returns>
    public async Task<(int Created,int Refused)> PrepareDueAsync(CancellationToken ct)
    {
        // A confirmation stamped just before midnight may still be on its way to the database.
        var open=week.StartOf(clock.GetUtcNow().AddMinutes(-10));
        var refused=new HashSet<Guid>();
        var created=0;
        while(true)
        {
            db.ChangeTracker.Clear();
            var skip=refused.ToArray();
            var next=await db.Set<TripLifecycle>().AsNoTracking().Where(t=>t.CaptainId!=null&&!skip.Contains(t.CaptainId.Value)&&
                t.Status==TripLifecycleStatus.Completed&&t.PaymentMethodId==InitialCashPolicy.MethodId&&t.CashConfirmedAt<open&&
                !db.Set<CashSettlementLine>().Any(l=>l.TripId==t.Id)).OrderBy(t=>t.CashConfirmedAt)
                .Select(t=>new{Captain=t.CaptainId!.Value,At=t.CashConfirmedAt!.Value}).FirstOrDefaultAsync(ct);
            if(next is null)return(created,refused.Count);
            var from=week.StartOf(next.At);
            try{await drafts.PrepareAsync(next.Captain,from,week.StartOf(from.AddDays(8)),ct);created++;}
            // One captain's broken evidence must not hold back the others.
            catch(AppFault){refused.Add(next.Captain);}
        }
    }
}
