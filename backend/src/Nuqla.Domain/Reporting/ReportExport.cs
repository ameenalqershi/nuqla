namespace Nuqla.Domain.Reporting;

public enum ReportExportStatus { Queued, Running, Ready, Failed }

/// <summary>Private artifact identity; public URLs are never persisted in the aggregate.</summary>
public sealed class ReportExport
{
    private ReportExport() { }

    public ReportExport(Guid ownerId, ReportSelection selection, string format)
    {
        if (ownerId == Guid.Empty) throw new ArgumentException("Owner required.", nameof(ownerId));
        ArgumentNullException.ThrowIfNull(selection);
        if (format is not ("csv" or "pdf")) throw new ArgumentException("Unsupported format.", nameof(format));
        Id = Guid.NewGuid();
        OwnerId = ownerId;
        Selection = selection;
        Format = format;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public ReportSelection Selection { get; private set; } = null!;
    public string Format { get; private set; } = null!;
    public ReportExportStatus Status { get; private set; } = ReportExportStatus.Queued;
    public DateTimeOffset? ExpiresAt { get; private set; }
    /// <summary>When the artifact was finished: it cannot be fetched before it existed.</summary>
    public DateTimeOffset? ReadyAt { get; private set; }
    public string? ArtifactKey { get; private set; }
    /// <summary>The city whose data the finished file holds; null when it holds every city.</summary>
    public Guid? CityId { get; private set; }
    public DateTimeOffset? ArtifactDeletedAt { get; private set; }

    public void Start()
    {
        Require(ReportExportStatus.Queued);
        Status = ReportExportStatus.Running;
    }

    /// <summary>The city is that of the rows in the file: a staff member of one city who asked
    /// without a city got the rows of that city only.</summary>
    public void Complete(DateTimeOffset now, DateTimeOffset expiresAt, Guid? cityId = null)
    {
        Require(ReportExportStatus.Running);
        if (cityId == Guid.Empty || Selection.CityId is { } asked && cityId is { } read && read != asked)
            throw new ArgumentException("The file must hold the city that was asked for.", nameof(cityId));
        // PostgreSQL timestamptz precision is one microsecond; never extend an expiry on reload.
        expiresAt = expiresAt.ToUniversalTime();
        expiresAt = expiresAt.AddTicks(-(expiresAt.Ticks % 10));
        if (expiresAt <= now) throw new ArgumentException("Expiry must be in the future.", nameof(expiresAt));
        CityId = cityId ?? Selection.CityId;
        ArtifactKey = $"report-exports/{OwnerId:N}/{Id:N}.{Format}";
        ExpiresAt = expiresAt.ToUniversalTime();
        now = now.ToUniversalTime();
        ReadyAt = now.AddTicks(-(now.Ticks % 10));
        Status = ReportExportStatus.Ready;
    }

    public void Fail()
    {
        Require(ReportExportStatus.Running);
        Status = ReportExportStatus.Failed;
    }

    public bool CanDownload(Guid actorId, DateTimeOffset now) =>
        actorId == OwnerId && Status == ReportExportStatus.Ready &&
        ReadyAt is { } ready && ready <= now && ExpiresAt is { } expiry && now < expiry && ArtifactKey is not null && ArtifactDeletedAt is null;

    private void Require(ReportExportStatus expected)
    {
        if (Status != expected) throw new InvalidOperationException("Invalid report export transition.");
    }
}
