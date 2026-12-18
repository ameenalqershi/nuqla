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
    /// <summary>Deletes every stored copy. Deleting what is already gone succeeds.</summary>
    Task DeleteAsync(Guid id, string? objectVersion, CancellationToken ct);
}
/// <summary>Adapters translate known temporary signing outages to this type.
/// Cancellation and unexpected programming failures must not be disguised.</summary>
public sealed class AttachmentStorageUnavailableException : Exception
{
    public AttachmentStorageUnavailableException() : base("Attachment storage unavailable.") { }
}
public sealed record AttachmentVerificationEvidence(string ObjectVersion, long SizeBytes,
    string DetectedContentType, string Sha256, bool ScanClean);

/// <summary>Purpose-bound private upload shared by tickets and captain documents.
/// The calling module authorizes the actor and owns the operation name.</summary>
public sealed class PrivateUploadService(IAttachmentUploadStore store,
    IPrivateAttachmentStorage storage, IIdempotentCommand commands, TimeProvider clock)
{
    public async Task<UploadTicket> CreateAsync(AuthenticatedActor actor, FileUploadRequest request,
        string operation, string key, CancellationToken ct)
    {
        var id = await commands.ExecuteAsync(actor.Id, operation, key, request,
            "attachment-owner:" + actor.Id, () =>
        {
            SupportAttachment row;
            try
            {
                row = new SupportAttachment(actor.Id, request.FileName, request.ContentType,
                    request.SizeBytes, request.Sha256, clock.GetUtcNow(), request.Purpose);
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
        var attachment = await OwnedAsync(actor, id, false, ct, request.Purpose);
        if (attachment.Status != AttachmentUploadStatus.Pending || clock.GetUtcNow() >= attachment.ExpiresAt)
            throw new AppFault(409, "state_conflict", "انتهت صلاحية الرفع أو تم إنهاؤه");
        var signed = await SignAsync(() => storage.SignPutAsync(attachment, ct));
        if (signed is null || signed.RequiredHeaders is null || signed.UploadId != id || signed.Method != "PUT" || signed.ContentType != attachment.ContentType ||
            signed.ExpiresAt > attachment.ExpiresAt || signed.ExpiresAt <= clock.GetUtcNow() ||
            !Https(signed.UploadUrl) || !SafeUploadHeaders(signed.RequiredHeaders, attachment))
            throw StorageUnavailable();
        return signed;
    }

    public async Task<UploadState> CompleteAsync(AuthenticatedActor actor, Guid id, string operation,
        string key, CancellationToken ct, params string[] purposes)
    {
        await OwnedAsync(actor, id, false, ct, purposes);
        await commands.ExecuteAsync(actor.Id, operation, key, new { id },
            "attachment:" + id, async () =>
        {
            var row = await OwnedAsync(actor, id, true, ct, purposes);
            var prior = row.Status;
            var now = clock.GetUtcNow();
            row.BeginVerification(actor.Id, now);
            if (prior == AttachmentUploadStatus.Pending && row.Status == AttachmentUploadStatus.Verifying)
                store.StageVerification(row, now);
            return row.Id;
        }, ct);
        // Polling/replay returns current state, not a stale signed URL or verification result.
        return Map(await OwnedAsync(actor, id, false, ct, purposes), clock.GetUtcNow());
    }

    public async Task<UploadState> GetStateAsync(AuthenticatedActor actor, Guid id, CancellationToken ct,
        params string[] purposes) => Map(await OwnedAsync(actor, id, false, ct, purposes), clock.GetUtcNow());

    /// <summary>Caller must have authorized this exact file already.</summary>
    public async Task<AttachmentAccess> SignReadAsync(SupportAttachment row, CancellationToken ct)
    {
        if (row.Status != AttachmentUploadStatus.Ready || row.ObjectVersion is null) throw AppFault.Missing();
        var expires = clock.GetUtcNow().AddMinutes(2);
        var signed = await SignAsync(() => storage.SignReadAsync(row.Id, row.ObjectVersion, expires, ct));
        if (signed is null || !Https(signed.Url) || signed.ExpiresAt > expires || signed.ExpiresAt <= clock.GetUtcNow())
            throw StorageUnavailable();
        return signed;
    }

    private async Task<SupportAttachment> OwnedAsync(AuthenticatedActor actor, Guid id, bool forUpdate,
        CancellationToken ct, params string[] purposes)
    {
        var row = await store.FindAsync(id, forUpdate, ct);
        if (row is null || row.OwnerId != actor.Id || !purposes.Contains(row.Purpose, StringComparer.Ordinal))
            throw AppFault.Missing();
        return row;
    }

    private static async Task<T> SignAsync<T>(Func<Task<T>> sign)
    {
        try { return await sign(); }
        catch (AttachmentStorageUnavailableException) { throw StorageUnavailable(); }
    }

    private static AppFault StorageUnavailable() =>
        new(503, "storage_unavailable", "خدمة التخزين غير جاهزة");

    private static bool Https(string url) =>
        !string.IsNullOrWhiteSpace(url) && !url.Any(char.IsWhiteSpace) &&
        !url.Any(char.IsControl) && !url.Contains('\\') &&
        Uri.TryCreate(url, UriKind.Absolute, out var parsed) &&
        parsed.Scheme == Uri.UriSchemeHttps && parsed.Host.Length > 0 &&
        string.IsNullOrEmpty(parsed.UserInfo) && string.IsNullOrEmpty(parsed.Fragment);

    // Provider-specific signature headers are allowed, but never credentials,
    // routing/framing overrides or ambiguous duplicate names.
    private static bool SafeUploadHeaders(IEnumerable<UploadHeader> headers, SupportAttachment attachment)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in headers)
        {
            if (header is null || string.IsNullOrEmpty(header.Name) ||
                !header.Name.All(c => char.IsAsciiLetterOrDigit(c) || "!#$%&'*+-.^_`|~".Contains(c)) ||
                !names.Add(header.Name) || header.Value is null ||
                header.Value.Any(c => char.IsControl(c) || c > 126))
                return false;
            var name = header.Name.ToLowerInvariant();
            if (name is "authorization" or "cookie" or "cookie2" or "set-cookie" or
                "host" or "connection" or "keep-alive" or "transfer-encoding" or
                "te" or "trailer" or "upgrade" or "expect" or "origin" or "referer" ||
                name.StartsWith("proxy-", StringComparison.Ordinal) ||
                name.StartsWith("sec-", StringComparison.Ordinal))
                return false;
            if (name == "content-type" && header.Value != attachment.ContentType)
                return false;
            if (name == "content-length" &&
                header.Value != attachment.SizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))
                return false;
        }
        return true;
    }

    private static UploadState Map(SupportAttachment row, DateTimeOffset now)
    {
        var status = row.Status == AttachmentUploadStatus.Pending && now >= row.ExpiresAt
            ? AttachmentUploadStatus.Expired : row.Status;
        return new(row.Id, status.ToString().ToLowerInvariant(),
            status == AttachmentUploadStatus.Ready ? row.Id : null, row.FailureCode);
    }
}

public sealed class AttachmentUploadService(IAttachmentUploadStore store,
    ISupportRepository tickets, ISupportResourcePolicy policy,
    IPrivateAttachmentStorage storage, IIdempotentCommand commands, TimeProvider clock)
{
    private readonly PrivateUploadService uploads = new(store, storage, commands, clock);

    public async Task<UploadTicket> CreateAsync(AuthenticatedActor actor, FileUploadRequest request,
        string key, CancellationToken ct)
    {
        Require(actor, "createAttachmentUpload");
        // Other purposes belong to their respective owning modules.
        if (request.Purpose != SupportAttachment.TicketPurpose) throw AppFault.Invalid("غرض المرفق غير مدعوم");
        return await uploads.CreateAsync(actor, request, "createAttachmentUpload", key, ct);
    }

    public async Task<UploadState> CompleteAsync(AuthenticatedActor actor, Guid id, string key, CancellationToken ct)
    {
        Require(actor, "completeAttachmentUpload");
        return await uploads.CompleteAsync(actor, id, "completeAttachmentUpload", key, ct, SupportAttachment.TicketPurpose);
    }

    public async Task<UploadState> GetStateAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        Require(actor, "getAttachmentUploadState");
        return await uploads.GetStateAsync(actor, id, ct, SupportAttachment.TicketPurpose);
    }

    public async Task<AttachmentAccess> GetAccessAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        Require(actor, "getAttachmentAccess");
        var row = await store.FindAsync(id, false, ct);
        if (row is null || row.Purpose != SupportAttachment.TicketPurpose || row.Status != AttachmentUploadStatus.Ready || row.ObjectVersion is null)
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
        return await uploads.SignReadAsync(row, ct);
    }

    private static void Require(AuthenticatedActor actor, string operation)
    {
        if (actor.Id == Guid.Empty || actor.Role is not ("rider" or "captain" or "control") ||
            (actor.Role == "control" && !actor.Permissions.Contains("eng-02." + operation, StringComparer.Ordinal)))
            throw AppFault.Forbidden();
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
        if (row.Status == AttachmentUploadStatus.Rejected) await RejectedUpload.DiscardAsync(storage, id, evidence, ct);
    }
}
