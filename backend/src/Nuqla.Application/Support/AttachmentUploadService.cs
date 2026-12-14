using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

public interface IAttachmentUploadStore
{
    Task<SupportAttachment?> FindAsync(Guid id, bool forUpdate, CancellationToken ct);
    void Add(SupportAttachment attachment);
    void StageVerification(SupportAttachment attachment, DateTimeOffset now);
}

/// <summary>Trusted private storage adapter. Sign only the opaque upload ID, expected
/// content type/length/hash and expiry. Reads must target the immutable scanned version.
/// Implementations must not issue public links or require the app bearer token.</summary>
public interface IPrivateAttachmentStorage
{
    Task<UploadTicket> SignPutAsync(SupportAttachment attachment, CancellationToken ct);
    Task<AttachmentAccess> SignReadAsync(Guid id, string objectVersion, DateTimeOffset expiresAt, CancellationToken ct);
    Task<AttachmentVerificationEvidence> InspectAndScanAsync(Guid id, CancellationToken ct);
}
/// <summary>Adapters translate known temporary signing outages to this type.
/// Cancellation and unexpected programming failures must not be disguised.</summary>
public sealed class AttachmentStorageUnavailableException : Exception
{
    public AttachmentStorageUnavailableException() : base("Attachment storage unavailable.") { }
}
public sealed record AttachmentVerificationEvidence(string ObjectVersion, long SizeBytes,
    string DetectedContentType, string Sha256, bool ScanClean);

public sealed class AttachmentUploadService(IAttachmentUploadStore store,
    ISupportRepository tickets, ISupportResourcePolicy policy,
    IPrivateAttachmentStorage storage, IIdempotentCommand commands, TimeProvider clock)
{
    public async Task<UploadTicket> CreateAsync(AuthenticatedActor actor, FileUploadRequest request,
        string key, CancellationToken ct)
    {
        Require(actor, "createAttachmentUpload");
        // Other purposes belong to their respective owning modules.
        if (request.Purpose != "ticket") throw AppFault.Invalid("غرض المرفق غير مدعوم");
        var id = await commands.ExecuteAsync(actor.Id, "createAttachmentUpload", key, request,
            "attachment-owner:" + actor.Id, () =>
        {
            SupportAttachment row;
            try
            {
                row = new SupportAttachment(actor.Id, request.FileName, request.ContentType,
                    request.SizeBytes, request.Sha256, clock.GetUtcNow());
            }
            catch (ArgumentException ex) when (ex.Message == "file_too_large")
            { throw new AppFault(413, "file_too_large", "حجم الملف غير مسموح"); }
            catch (ArgumentException ex) when (ex.Message == "unsupported_media_type")
            { throw new AppFault(415, "unsupported_media_type", "نوع الملف غير مدعوم"); }
            catch (ArgumentException) { throw AppFault.Invalid("بيانات الملف غير صالحة"); }
            store.Add(row);
            return Task.FromResult(row.Id);
        }, ct);
        // Replay persists only the ID, never a signed URL. No new PUT after expiry or finalize.
        var attachment = await Owned(actor, id, false, ct);
        if (attachment.Status != AttachmentUploadStatus.Pending || clock.GetUtcNow() >= attachment.ExpiresAt)
            throw new AppFault(409, "state_conflict", "انتهت صلاحية الرفع أو تم إنهاؤه");
        var signed = await SignAsync(() => storage.SignPutAsync(attachment, ct));
        if (signed is null || signed.RequiredHeaders is null || signed.UploadId != id || signed.Method != "PUT" || signed.ContentType != attachment.ContentType ||
            signed.ExpiresAt > attachment.ExpiresAt || signed.ExpiresAt <= clock.GetUtcNow() ||
            !Https(signed.UploadUrl) || signed.RequiredHeaders.Any(h =>
                h is null || string.IsNullOrWhiteSpace(h.Name) ||
                h.Name.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ||
                h.Name.Equals("Cookie", StringComparison.OrdinalIgnoreCase)))
            throw StorageUnavailable();
        return signed;
    }

    public async Task<UploadState> CompleteAsync(AuthenticatedActor actor, Guid id, string key, CancellationToken ct)
    {
        Require(actor, "completeAttachmentUpload");
        await Owned(actor, id, false, ct);
        await commands.ExecuteAsync(actor.Id, "completeAttachmentUpload", key, new { id },
            "attachment:" + id, async () =>
        {
            var row = await Owned(actor, id, true, ct);
            var prior = row.Status;
            var now = clock.GetUtcNow();
            row.BeginVerification(actor.Id, now);
            if (prior == AttachmentUploadStatus.Pending && row.Status == AttachmentUploadStatus.Verifying)
                store.StageVerification(row, now);
            return row.Id;
        }, ct);
        // Polling/replay returns current state, not a stale signed URL or verification result.
        return Map(await Owned(actor, id, false, ct), clock.GetUtcNow());
    }

    public async Task<UploadState> GetStateAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        Require(actor, "getAttachmentUploadState");
        return Map(await Owned(actor, id, false, ct), clock.GetUtcNow());
    }

    public async Task<AttachmentAccess> GetAccessAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        Require(actor, "getAttachmentAccess");
        var row = await store.FindAsync(id, false, ct);
        if (row is null || row.Status != AttachmentUploadStatus.Ready || row.ObjectVersion is null)
            throw AppFault.Missing();
        if (row.OwnerId != actor.Id)
        {
            if (row.TicketId is not { } ticketId) throw AppFault.Missing();
            var ticket = await tickets.GetTicketAsync(ticketId, false, ct);
            if (ticket is null || !ticket.Messages.Any(m => m.AttachmentIds.Contains(id)))
                throw AppFault.Missing();
            var allowed = actor.Role == "control"
                ? await policy.CanAccessTicketAsync(actor, ticket, "getAttachmentAccess", ct)
                : ticket.RequesterId == actor.Id &&
                  (actor.Role == "rider") == (ticket.RequesterRole == TicketRequesterRole.Rider);
            if (!allowed) throw AppFault.Missing();
        }
        var expires = clock.GetUtcNow().AddMinutes(2);
        var signed = await SignAsync(() => storage.SignReadAsync(id, row.ObjectVersion, expires, ct));
        if (signed is null || !Https(signed.Url) || signed.ExpiresAt > expires || signed.ExpiresAt <= clock.GetUtcNow())
            throw StorageUnavailable();
        return signed;
    }

    private static async Task<T> SignAsync<T>(Func<Task<T>> sign)
    {
        try { return await sign(); }
        catch (AttachmentStorageUnavailableException) { throw StorageUnavailable(); }
    }

    private static AppFault StorageUnavailable() =>
        new(503, "storage_unavailable", "خدمة التخزين غير جاهزة");

    private async Task<SupportAttachment> Owned(AuthenticatedActor actor, Guid id, bool forUpdate, CancellationToken ct)
    {
        var row = await store.FindAsync(id, forUpdate, ct);
        if (row is null || row.OwnerId != actor.Id) throw AppFault.Missing();
        return row;
    }

    private static bool Https(string url) => Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && parsed.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(parsed.UserInfo);

    private static void Require(AuthenticatedActor actor, string operation)
    {
        if (actor.Id == Guid.Empty || actor.Role is not ("rider" or "captain" or "control") ||
            (actor.Role == "control" && !actor.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal)))
            throw AppFault.Forbidden();
    }

    private static UploadState Map(SupportAttachment row, DateTimeOffset now)
    {
        var status = row.Status == AttachmentUploadStatus.Pending && now >= row.ExpiresAt
            ? AttachmentUploadStatus.Expired : row.Status;
        return new(row.Id, status.ToString().ToLowerInvariant(),
            status == AttachmentUploadStatus.Ready ? row.Id : null, row.FailureCode);
    }
}

/// <summary>Invoked only by the trusted verification consumer. Rechecks the durable
/// row after inspection and serializes the transition; no client-supplied evidence.</summary>
public sealed class AttachmentVerificationService(IAttachmentUploadStore store,
    IPrivateAttachmentStorage storage, IUnitOfWork work)
{
    public async Task VerifyAsync(Guid id, CancellationToken ct)
    {
        var snapshot = await store.FindAsync(id, false, ct);
        if (snapshot?.Status != AttachmentUploadStatus.Verifying) return;
        var evidence = await storage.InspectAndScanAsync(id, ct);
        await using var tx = await work.BeginAsync("attachment:" + id, ct);
        var row = await store.FindAsync(id, true, ct);
        if (row?.Status != AttachmentUploadStatus.Verifying || row.Version != snapshot.Version) return;
        row.ApplyVerifiedEvidence(evidence.ObjectVersion, evidence.SizeBytes,
            evidence.DetectedContentType, evidence.Sha256, evidence.ScanClean);
        await tx.CommitAsync(ct);
    }
}
