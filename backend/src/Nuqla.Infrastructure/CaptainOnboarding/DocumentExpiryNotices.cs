using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>An approved document that ends takes the captain off duty. The captain hears of it a week
/// before and again on the day, once each, however often this runs. The notice names no document,
/// because a push message may be read by others.</summary>
public sealed class DocumentExpiryNotices(NuqlaDbContext db,TimeProvider clock)
{
    public const string Soon="document.expiring",Ended="document.expired";
    public static readonly TimeSpan Ahead=TimeSpan.FromDays(7);
    private const int Page=100;

    public async Task<int> TellAsync(CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"captain.document-expiry"}, 0))",ct);
        var now=clock.GetUtcNow();
        var ended=await StageAsync(Ended,now,ct);
        var soon=await StageAsync(Soon,now,ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ended+soon;
    }

    private async Task<int> StageAsync(string kind,DateTimeOffset now,CancellationToken ct)
    {
        // What ended longer ago than this was over before anybody would act on a notice.
        var (after,until)=kind==Ended?(now-Ahead,now):(now,now+Ahead);
        var warned=kind==Ended?TimeSpan.Zero:Ahead;
        var vehicles=db.Set<RegisteredVehicle>();
        var due=CurrentCaptainDocuments.Latest(db).Where(d=>d.State==DocumentReviewState.Approved&&
            d.ExpiresAt>after&&d.ExpiresAt<=until&&
            (d.VehicleId==null||vehicles.Any(v=>v.Id==d.VehicleId&&v.CaptainId==d.CaptainId&&v.DetailsVersion==d.DetailsVersion))&&
            !db.Set<RecipientNotice>().Any(n=>n.RecipientId==d.CaptainId&&n.Kind==kind&&n.CreatedAt>=d.ExpiresAt-warned));
        var people=await db.Set<UserAccount>().AsNoTracking()
            .Where(a=>a.Role=="captain"&&a.Status=="active"&&due.Any(d=>d.CaptainId==a.Id))
            .OrderBy(a=>a.Id).Take(Page).Select(a=>new{a.Id,a.Language,a.PushEnabled}).ToListAsync(ct);
        var store=new SupportNoticeStore(db);
        foreach(var p in people)
        {
            var (title,body)=(kind==Ended,p.Language=="en") switch
            {
                (true,true)=>("A document has expired","You receive no requests until a valid copy is approved. Open your documents and upload it."),
                (true,false)=>("انتهت صلاحية إحدى وثائقك","لن تصلك طلبات حتى تُعتمد نسخة سارية. افتح الوثائق وارفعها."),
                (false,true)=>("A document expires soon","It ends within a week. Upload a valid copy so your requests do not stop."),
                (false,false)=>("إحدى وثائقك تنتهي قريبًا","تنتهي صلاحيتها خلال أسبوع. ارفع نسخة سارية حتى لا تتوقف عنك الطلبات."),
            };
            store.Stage(new RecipientNotice(p.Id,title,body,kind,now,p.Id,"captain"),p.PushEnabled);
        }
        return people.Count;
    }
}
