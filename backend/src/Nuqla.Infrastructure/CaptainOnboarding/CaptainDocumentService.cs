using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>Reason codes a reviewer may give for refusing a document.</summary>
public sealed class DocumentRejectionReasons
{
    public DocumentRejectionReasons(IEnumerable<string> codes)
    {
        Codes=codes.ToArray();
        if(Codes.Count is <1 or >32||Codes.Distinct(StringComparer.Ordinal).Count()!=Codes.Count||
           Codes.Any(c=>string.IsNullOrWhiteSpace(c)||c.Length>128||c!=c.Trim()||c.Any(char.IsControl)))
            throw new InvalidOperationException("Explicit distinct document rejection reasons required.");
    }
    public IReadOnlyList<string> Codes {get;}
}

/// <summary>Captain document journey: private upload, submission, reviewer file
/// access, decision and captain approval. Storage I/O never holds a fleet lock.</summary>
public sealed class CaptainDocumentService(NuqlaDbContext db,TimeProvider clock,PrivateUploadService uploads,
    CaptainReviewCommands commands,LiveCaptainReviewAuthority authority,DocumentRequirements policy,
    DocumentRejectionReasons reasons,CaptainDirectoryService directory)
{
    private static readonly string[] Purposes=[SupportAttachment.IdentityPurpose,SupportAttachment.VehicleDocumentPurpose];

    public async Task<UploadTicket> CreateUploadAsync(AuthenticatedActor actor,FileUploadRequest request,string key,CancellationToken ct)
    {
        await RequireCaptainAsync(actor,ct);
        if(!Purposes.Contains(request.Purpose,StringComparer.Ordinal))throw AppFault.Invalid("غرض الملف غير مدعوم");
        // Reviewers must be able to see the document inside the original control screen.
        if(request.ContentType is not ("image/jpeg" or "image/png"))
            throw new AppFault(415,"unsupported_media_type","أرفق صورة JPEG أو PNG");
        return await uploads.CreateAsync(actor,request,"createDocumentUpload",key,ct);
    }

    public async Task<UploadState> CompleteUploadAsync(AuthenticatedActor actor,Guid id,string key,CancellationToken ct)
    {
        await RequireCaptainAsync(actor,ct);
        return await uploads.CompleteAsync(actor,id,"completeDocumentUpload",key,ct,Purposes);
    }

    public async Task<UploadState> GetUploadAsync(AuthenticatedActor actor,Guid id,CancellationToken ct)
    {
        await RequireCaptainAsync(actor,ct);
        return await uploads.GetStateAsync(actor,id,ct,Purposes);
    }

    public async Task<Document> SubmitAsync(AuthenticatedActor actor,DocumentInput request,string key,CancellationToken ct)
    {
        await RequireCaptainAsync(actor,ct);
        if(request.ExpiresAt is not {} expires||expires<=clock.GetUtcNow()||expires>clock.GetUtcNow().AddYears(30))
            throw AppFault.Invalid("أدخل تاريخ انتهاء صالحًا للوثيقة");
        if(!policy.CaptainKinds.Contains(request.Kind,StringComparer.Ordinal)&&!policy.VehicleKinds.Contains(request.Kind,StringComparer.Ordinal))
            throw AppFault.Invalid("نوع الوثيقة غير مطلوب");
        var id=await commands.SubmitAsync(actor,request,key,ct);
        return await Current.GetAsync(id,ct);
    }

    public async Task<DocumentPage> ListOwnAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        await RequireCaptainAsync(actor,ct);
        if(limit is <1 or >100)throw AppFault.Invalid("حد الصفحة غير صالح");
        Guid? after=null;
        if(cursor is not null)after=Guid.TryParseExact(cursor,"N",out var id)&&id!=Guid.Empty?id:throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        return (await Current.ReadAsync(actor.Id,after,limit,ct)).Page;
    }

    public async Task<AttachmentAccess> GetFileAsync(AuthenticatedActor actor,Guid fileId,CancellationToken ct)
    {
        var file=await db.Set<SupportAttachment>().AsNoTracking().SingleOrDefaultAsync(a=>a.Id==fileId,ct);
        if(actor.Role=="captain")
        {
            await RequireCaptainAsync(actor,ct);
            if(file is null||file.OwnerId!=actor.Id||!Purposes.Contains(file.Purpose))throw AppFault.Missing();
            return await uploads.SignReadAsync(file,ct);
        }
        if(actor.Role!="control"||!actor.Permissions.Contains("eng-02.getAttachmentAccess",StringComparer.Ordinal))throw AppFault.Forbidden();
        await using var tx=await new EfUnitOfWork(db).BeginAsync("document-file:"+fileId,ct);
        // An upload that was never submitted is not part of any review.
        var document=await db.Set<DocumentReview>().AsNoTracking().SingleOrDefaultAsync(d=>d.VerifiedFileId==fileId,ct);
        if(file is null||document is null||!Purposes.Contains(file.Purpose))throw AppFault.Missing();
        await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,"eng-02.getAttachmentAccess","captain",document.CaptainId,ct);
        var access=await uploads.SignReadAsync(file,ct);
        db.Add(new DocumentFileView(document.Id,actor.Id,clock.GetUtcNow()));
        await tx.CommitAsync(ct);
        return access;
    }

    public async Task<Document> ReviewAsync(AuthenticatedActor actor,Guid id,long version,string key,DocumentDecision request,CancellationToken ct)
    {
        if(request.Decision=="approve")
        {
            if(request.ReasonCode is not null||request.ReuploadInstructions is not null)throw AppFault.Invalid("لا يحمل الاعتماد سبب رفض");
            await commands.ApproveDocumentAsync(actor,id,version,key,ct);
        }
        else
        {
            if(request.ReasonCode is not {} reason||!reasons.Codes.Contains(reason,StringComparer.Ordinal))throw AppFault.Invalid("اختر سببًا معتمدًا للرفض");
            await commands.RejectDocumentAsync(actor,id,version,reason,request.ReuploadInstructions,key,ct);
        }
        return await Current.GetAsync(id,ct);
    }

    public async Task<Captain> ReviewCaptainAsync(AuthenticatedActor actor,Guid id,long version,string key,Decision request,CancellationToken ct)
    {
        // A captain is refused by refusing the document that is at fault.
        if(request.DecisionValue!="approve"||request.ReasonCode is not null||request.Notes is not null)
            throw AppFault.Invalid("لرفض الكابتن ارفض الوثيقة المعنية مع السبب");
        await commands.ApproveCaptainAsync(actor,id,version,async()=>
        {
            if((await directory.ObserveAsync(id,ct)).Version!=version)throw AppFault.Version();
            return await db.Set<CaptainReviewRevision>().Where(r=>r.CaptainId==id).Select(r=>(long?)r.Version).SingleOrDefaultAsync(ct)
                ??throw new AppFault(409,"state_conflict","لا توجد وثائق معتمدة للكابتن");
        },key,ct);
        db.ChangeTracker.Clear();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var captain=await directory.ObserveAsync(id,ct);
        await tx.CommitAsync(ct);
        return captain;
    }

    private CurrentCaptainDocuments Current=>new(db,clock);

    private async Task RequireCaptainAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        if(!await authority.LiveCaptainAsync(actor,ct))throw AppFault.Forbidden();
    }
}
