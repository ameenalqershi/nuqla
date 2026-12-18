using Nuqla.Application.Common;
using Nuqla.Domain.Support;

namespace Nuqla.Application.Support;

public sealed record AttachmentVerificationRequest(Guid EventId, Guid UploadId, bool Processed);

public interface IAttachmentVerificationQueue
{
    Task<IReadOnlyList<Guid>> ReadPendingAsync(Guid? after, int take, CancellationToken ct);
}

public interface IAttachmentVerificationRequests
{
    Task<AttachmentVerificationRequest?> ReadAsync(Guid eventId, CancellationToken ct);
    Task CompleteAsync(Guid eventId, DateTimeOffset now, CancellationToken ct);
}

public enum AttachmentConsumptionResult { Missing, AlreadyProcessed, Processed, StateBlocked }

/// <summary>Consumes only the durable support verification event. Inspection occurs
/// outside the write transaction; the exact request and attachment revision are
/// rechecked under the attachment lock. Provider failures leave the request pending.</summary>
public sealed class AttachmentVerificationConsumer(IAttachmentVerificationRequests requests,
    IAttachmentUploadStore uploads, IPrivateAttachmentStorage storage, IUnitOfWork work,
    TimeProvider clock)
{
    public async Task<AttachmentConsumptionResult> ConsumeAsync(Guid eventId, CancellationToken ct)
    {
        if (eventId == Guid.Empty) throw new ArgumentException("Verification event ID required.");
        var request = await requests.ReadAsync(eventId, ct);
        if (request is null) return AttachmentConsumptionResult.Missing;
        if (request.Processed) return AttachmentConsumptionResult.AlreadyProcessed;
        if (request.EventId != eventId || request.UploadId == Guid.Empty)
            throw new InvalidOperationException("Verification request integrity mismatch.");
        var snapshot = await uploads.FindAsync(request.UploadId, false, ct);
        if (snapshot is null) return AttachmentConsumptionResult.StateBlocked;

        // A direct trusted verification may already have completed the transition.
        // Only Ready/Rejected are terminal results of the verification process.
        var evidence = snapshot.Status == AttachmentUploadStatus.Verifying
            ? await storage.InspectAndScanAsync(request.UploadId, ct) : null;
        await using var tx = await work.BeginAsync("attachment:" + request.UploadId, ct);
        var current = await requests.ReadAsync(eventId, ct);
        if (current is null) return AttachmentConsumptionResult.Missing;
        if (current.UploadId != request.UploadId || current.EventId != eventId)
            throw new InvalidOperationException("Verification request changed.");
        if (current.Processed) return AttachmentConsumptionResult.AlreadyProcessed;
        var row = await uploads.FindAsync(request.UploadId, true, ct);
        if (row is null) return AttachmentConsumptionResult.StateBlocked;
        if (row.Status == AttachmentUploadStatus.Verifying)
        {
            if (evidence is null || row.Version != snapshot.Version)
                return AttachmentConsumptionResult.StateBlocked;
            row.ApplyVerifiedEvidence(evidence.ObjectVersion, evidence.SizeBytes,
                evidence.DetectedContentType, evidence.Sha256, evidence.ScanClean);
        }
        if (row.Status is not (AttachmentUploadStatus.Ready or AttachmentUploadStatus.Rejected))
            return AttachmentConsumptionResult.StateBlocked;
        await requests.CompleteAsync(eventId, clock.GetUtcNow(), ct);
        await tx.CommitAsync(ct);
        if (row.Status == AttachmentUploadStatus.Rejected && evidence is not null)
            await RejectedUpload.DiscardAsync(storage, request.UploadId, evidence, ct);
        return AttachmentConsumptionResult.Processed;
    }
}

/// <summary>A refused file keeps no stored copy: the scan may already have written a verified one,
/// which nothing would ever read or erase.</summary>
public static class RejectedUpload
{
    public static async Task DiscardAsync(IPrivateAttachmentStorage storage, Guid id, AttachmentVerificationEvidence evidence, CancellationToken ct)
    {
        try { await storage.DeleteAsync(id, evidence.ScanClean ? evidence.ObjectVersion : null, ct); }
        // The refusal stands either way, and erasing the account later deletes what is left.
        catch (AttachmentStorageUnavailableException) { }
    }
}
