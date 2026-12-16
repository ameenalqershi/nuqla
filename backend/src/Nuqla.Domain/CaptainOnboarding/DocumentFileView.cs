namespace Nuqla.Domain.CaptainOnboarding;

/// <summary>Append-only record that a reviewer was given access to one private
/// document file. A decision requires the same reviewer's earlier view.</summary>
public sealed class DocumentFileView
{
    private DocumentFileView() { }
    public DocumentFileView(Guid documentId, Guid reviewerId, DateTimeOffset at)
    {
        if (documentId == Guid.Empty || reviewerId == Guid.Empty)
            throw new ArgumentException("Document and reviewer required.");
        Id = Guid.NewGuid(); DocumentId = documentId; ReviewerId = reviewerId;
        At = new DateTimeOffset(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);
    }
    public Guid Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public Guid ReviewerId { get; private set; }
    public DateTimeOffset At { get; private set; }
}
