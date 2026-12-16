using System.Data;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Support;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>Live sessions, exact captain grants and verified private files behind
/// every captain submission and review. A reviewer may decide only on a file they
/// were given access to. Audit identities are created here, never by a client.</summary>
public sealed class LiveCaptainReviewAuthority(NuqlaDbContext db, TimeProvider clock, DocumentRequirements policy)
    : ICaptainCommandAccess, ICaptainDocumentAuthority, ICaptainReviewDecisionAuthority
{
    private const string DocumentPermission = "cap-01.reviewDocument", CaptainPermission = "cap-01.reviewCaptain";

    public async Task<bool> CanSubmitAsync(AuthenticatedActor actor, Guid uploadId, CancellationToken ct) =>
        await LiveCaptainAsync(actor, ct) && await db.Set<SupportAttachment>().AsNoTracking().AnyAsync(a =>
            a.Id == uploadId && a.OwnerId == actor.Id && a.Purpose != SupportAttachment.TicketPurpose, ct);

    public Task<bool> CanReviewDocumentAsync(AuthenticatedActor actor, Guid documentId, CancellationToken ct) =>
        InTransactionAsync(() => CanAccessDocumentAsync(actor, documentId, ct), ct);
    public Task<bool> CanReviewCaptainAsync(AuthenticatedActor actor, Guid captainId, CancellationToken ct) =>
        InTransactionAsync(() => CanAccessCaptainAsync(actor, captainId, ct), ct);

    public async Task<VerifiedCaptainDocument?> ReadVerifiedAsync(AuthenticatedActor actor, DocumentInput request, CancellationToken ct)
    {
        if (!await LiveCaptainAsync(actor, ct)) return null;
        var file = await db.Set<SupportAttachment>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.UploadId &&
            a.OwnerId == actor.Id && a.Status == AttachmentUploadStatus.Ready && a.ObjectVersion != null, ct);
        if (file is null || request.ExpiresAt is not { } expires) return null;
        Guid? vehicleId = null; long? details = null;
        if (file.Purpose == SupportAttachment.VehicleDocumentPurpose)
        {
            var vehicle = await db.Set<Nuqla.Domain.Fleet.RegisteredVehicle>().AsNoTracking()
                .SingleOrDefaultAsync(v => v.CaptainId == actor.Id, ct)
                ?? throw new AppFault(409, "state_conflict", "سجّل بيانات المركبة قبل رفع وثائقها");
            vehicleId = vehicle.Id; details = vehicle.DetailsVersion;
        }
        else if (file.Purpose != SupportAttachment.IdentityPurpose) return null;
        return new(file.Id, file.Id, actor.Id, request.Kind, vehicleId, details, expires, policy.Id, policy.Version);
    }

    public async Task<bool> CanAccessDocumentAsync(AuthenticatedActor actor, Guid documentId, CancellationToken ct)
    {
        var captain = await db.Set<DocumentReview>().AsNoTracking().Where(d => d.Id == documentId)
            .Select(d => (Guid?)d.CaptainId).SingleOrDefaultAsync(ct);
        return captain is { } id && await GrantedAsync(actor, DocumentPermission, id, ct);
    }

    public Task<bool> CanAccessCaptainAsync(AuthenticatedActor actor, Guid captainId, CancellationToken ct) =>
        GrantedAsync(actor, CaptainPermission, captainId, ct);

    public async Task<Guid?> AuthorizeDocumentAndStageAuditAsync(AuthenticatedActor actor,
        CaptainDocumentDecisionFacts facts, CancellationToken ct)
    {
        if (!await GrantedAsync(actor, DocumentPermission, facts.CaptainId, ct)) return null;
        if (!await db.Set<DocumentFileView>().AnyAsync(v => v.DocumentId == facts.DocumentId && v.ReviewerId == actor.Id, ct))
            throw new AppFault(409, "state_conflict", "افتح ملف الوثيقة قبل اتخاذ القرار");
        if (facts.Decision == "reject") await NotifyAsync(facts.CaptainId, false, ct);
        var audit = new AuditEntry(actor.Id, "document." + facts.Decision, "captain", facts.CaptainId, null,
            facts.Reason is null ? facts.Kind : facts.Kind + ": " + facts.Reason, clock.GetUtcNow());
        db.Add(audit);
        return audit.Id;
    }

    public async Task<Guid?> AuthorizeCaptainAndStageAuditAsync(AuthenticatedActor actor, CaptainApprovalFacts facts, CancellationToken ct)
    {
        if (!await GrantedAsync(actor, CaptainPermission, facts.CaptainId, ct)) return null;
        await NotifyAsync(facts.CaptainId, true, ct);
        var audit = new AuditEntry(actor.Id, "captain.approve", "captain", facts.CaptainId, null, null, clock.GetUtcNow());
        db.Add(audit);
        return audit.Id;
    }

    /// <summary>Tells the captain the outcome in the same transaction as the decision.
    /// The reason stays behind the captain's own sign-in.</summary>
    private async Task NotifyAsync(Guid captainId, bool approved, CancellationToken ct)
    {
        var store = new SupportNoticeStore(db);
        if (await store.GetActivePreferencesAsync(captainId, ct) is not { } preferences) return;
        var english = preferences.Language == "en";
        var (title, body) = (approved, english) switch
        {
            (true, true) => ("Account approved", "Your documents were approved. You can go online now."),
            (true, false) => ("تم اعتماد حسابك", "اعتُمدت وثائقك ويمكنك الآن استقبال الرحلات."),
            (false, true) => ("Document needs an update", "Open your documents to see the reason and upload it again."),
            (false, false) => ("وثيقة تحتاج إلى تحديث", "افتح قائمة الوثائق لمعرفة السبب وإعادة الرفع."),
        };
        store.Stage(new RecipientNotice(captainId, title, body, "account", clock.GetUtcNow(), captainId, "captain"), preferences.PushEnabled);
    }

    private async Task<bool> GrantedAsync(AuthenticatedActor actor, string permission, Guid captainId, CancellationToken ct)
    {
        try
        {
            await new PostgresResourceAuthorization(db, clock).RequireAsync(actor, permission, "captain", captainId, ct);
            return true;
        }
        catch (AppFault fault) when (fault.Status == 403) { return false; }
    }

    private async Task<bool> InTransactionAsync(Func<Task<bool>> check, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var allowed = await check();
        await tx.CommitAsync(ct);
        return allowed;
    }

    internal async Task<bool> LiveCaptainAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return actor.Role == "captain" && await (from session in db.Set<LoginSession>().AsNoTracking()
            join account in db.Set<UserAccount>().AsNoTracking() on session.ActorId equals account.Id
            where session.Id == actor.SessionId && account.Id == actor.Id && account.Role == "captain" &&
                account.Status == "active" && session.RevokedAt == null && session.UsedAt == null &&
                session.CreatedAt <= now && session.AccessExpiresAt > now
            select session.Id).AnyAsync(ct);
    }
}
