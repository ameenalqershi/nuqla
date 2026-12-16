using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Support;

namespace Nuqla.Infrastructure.CaptainOnboarding;

public sealed record CaptainDocuments(DocumentPage Page,long ReviewVersion);

/// <summary>Newest document per kind for the captain and the current vehicle
/// revision. Shared by the captain and control reads; callers authorize first.</summary>
public sealed class CurrentCaptainDocuments(DbContext db,TimeProvider clock)
{
    public static IQueryable<DocumentReview> Latest(DbContext db)=>db.Set<DocumentReview>().AsNoTracking().Where(d=>
        !db.Set<DocumentReview>().Any(o=>o.CaptainId==d.CaptainId&&o.VehicleId==d.VehicleId&&
            o.DetailsVersion==d.DetailsVersion&&o.Kind==d.Kind&&o.SubmittedAt>d.SubmittedAt));

    public async Task<CaptainDocuments> ReadAsync(Guid captainId,Guid? after,int limit,CancellationToken ct)
    {
        var vehicles=db.Set<RegisteredVehicle>().AsNoTracking();
        var current=Latest(db).Where(d=>d.CaptainId==captainId&&(d.VehicleId==null||
            vehicles.Any(v=>v.Id==d.VehicleId&&v.CaptainId==captainId&&v.DetailsVersion==d.DetailsVersion)));
        if(after is {} previous)
        {
            var prior=await current.SingleOrDefaultAsync(d=>d.Id==previous,ct)??throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            current=current.Where(d=>d.SubmittedAt>prior.SubmittedAt||d.SubmittedAt==prior.SubmittedAt&&d.Id.CompareTo(prior.Id)>0);
        }
        var rows=await current.OrderBy(d=>d.SubmittedAt).ThenBy(d=>d.Id).Take(limit+1).ToListAsync(ct);
        var version=await db.Set<CaptainReviewRevision>().Where(r=>r.CaptainId==captainId)
            .Select(r=>(long?)r.Version).SingleOrDefaultAsync(ct);
        var items=await ProjectAsync(rows.Take(limit).ToArray(),ct);
        return new(new(items,rows.Count>limit?items[^1].Id.ToString("N"):null),version??0);
    }

    public async Task<Document> GetAsync(Guid id,CancellationToken ct)=>
        (await ProjectAsync([await db.Set<DocumentReview>().AsNoTracking().SingleOrDefaultAsync(d=>d.Id==id,ct)
            ??throw AppFault.Missing()],ct))[0];

    private async Task<Document[]> ProjectAsync(DocumentReview[] rows,CancellationToken ct)
    {
        var ids=rows.Select(r=>r.VerifiedFileId).ToArray();
        var files=await db.Set<SupportAttachment>().AsNoTracking().Where(a=>ids.Contains(a.Id)&&
            a.Status==AttachmentUploadStatus.Ready).ToDictionaryAsync(a=>a.Id,ct);
        var now=clock.GetUtcNow();
        return rows.Select(d=>new Document(d.Id,d.Kind,State(d,now),d.ExpiresAt,d.Reason,
            files.TryGetValue(d.VerifiedFileId,out var f)?new Attachment(f.Id,f.FileName,f.ContentType,f.SizeBytes):null,
            d.ReuploadInstructions,d.Version)).ToArray();
    }

    private static string State(DocumentReview d,DateTimeOffset now)=>
        d.State is DocumentReviewState.Rejected or DocumentReviewState.Revoked?"rejected":
        d.ExpiresAt<=now?"expired":d.State==DocumentReviewState.Approved?"approved":"pending";
}
