using Nuqla.Domain.Common;

namespace Nuqla.Domain.Support;

public enum AttachmentUploadStatus { Pending, Verifying, Ready, Rejected, Expired }

/// <summary>Private uploaded file for one purpose, bound to the verified immutable storage object.
/// Only a trusted storage/scanner worker may apply verification evidence.</summary>
public sealed class SupportAttachment
{
    private SupportAttachment() { }
    public const long MaxBytes = 20 * 1024 * 1024;
    public const string TicketPurpose = "ticket", IdentityPurpose = "identity", VehicleDocumentPurpose = "vehicleDocument";
    public SupportAttachment(Guid ownerId, string fileName, string contentType,
        long sizeBytes, string sha256, DateTimeOffset now, string purpose = TicketPurpose)
    {
        if (purpose is not (TicketPurpose or IdentityPurpose or VehicleDocumentPurpose))
            throw new ArgumentException("Unsupported upload purpose.");
        if (ownerId == Guid.Empty || string.IsNullOrWhiteSpace(fileName) ||
            fileName.Length > 255 || fileName is "." or ".." ||
            fileName.Any(c => char.IsControl(c) || c is '/' or '\\' or ':'))
            throw new ArgumentException("Invalid attachment name or owner.");
        if (contentType is not ("image/jpeg" or "image/png" or "application/pdf"))
            throw new ArgumentException("unsupported_media_type");
        if (sizeBytes is < 1 or > MaxBytes) throw new ArgumentException("file_too_large");
        if (sha256 is null || sha256.Length != 64 ||
            sha256.Any(c => !(c is >= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new ArgumentException("Invalid digest.");
        Id = Guid.NewGuid();
        Purpose = purpose;
        OwnerId = ownerId;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        CreatedAt = now.ToUniversalTime();
        ExpiresAt = CreatedAt.AddMinutes(15);
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Purpose { get; private set; } = TicketPurpose;
    public string FileName { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public long SizeBytes { get; private set; }
    public string Sha256 { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public AttachmentUploadStatus Status { get; private set; }
    public string? ObjectVersion { get; private set; }
    public string? FailureCode { get; private set; }
    public Guid? TicketId { get; private set; }
    public long Version { get; private set; } = 1;

    public void BeginVerification(Guid actorId, DateTimeOffset now)
    {
        if (actorId != OwnerId) throw new UnauthorizedAccessException();
        if (Status != AttachmentUploadStatus.Pending) return;
        if (now < CreatedAt) throw new ArgumentException("Invalid timestamp.");
        Status = now >= ExpiresAt ? AttachmentUploadStatus.Expired : AttachmentUploadStatus.Verifying;
        Version++;
    }

    public void ApplyVerifiedEvidence(string objectVersion, long actualSize, string detectedType,
        string actualSha256, bool scanClean)
    {
        if (Status != AttachmentUploadStatus.Verifying) throw new InvalidOperationException("state_conflict");
        if (string.IsNullOrWhiteSpace(objectVersion) || objectVersion.Length > 512 || !StoredText.Fits(objectVersion))
            throw new ArgumentException("Immutable object version required.");
        if (!scanClean || actualSize != SizeBytes || detectedType != ContentType ||
            !string.Equals(actualSha256, Sha256, StringComparison.Ordinal))
        {
            Status = AttachmentUploadStatus.Rejected;
            FailureCode = "verification_failed";
        }
        else
        {
            Status = AttachmentUploadStatus.Ready;
            ObjectVersion = objectVersion;
        }
        Version++;
    }

    /// <summary>Keeps only the fact that a file existed, once its stored copies are deleted.</summary>
    public void Erase()
    {
        if (TicketId is not null) throw new InvalidOperationException("state_conflict");
        FileName = "deleted"; Sha256 = new string('0', 64); ObjectVersion = null;
        Status = AttachmentUploadStatus.Expired; Version++;
    }

    public void Link(Guid actorId, Guid ticketId)
    {
        if (actorId != OwnerId) throw new UnauthorizedAccessException();
        if (ticketId == Guid.Empty) throw new ArgumentException("Invalid ticket.");
        if (Purpose != TicketPurpose || Status != AttachmentUploadStatus.Ready || ObjectVersion is null ||
            (TicketId is not null && TicketId != ticketId))
            throw new InvalidOperationException("state_conflict");
        if (TicketId == ticketId) return;
        TicketId = ticketId;
        Version++;
    }
}
