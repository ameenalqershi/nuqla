using Nuqla.Domain.Common;

namespace Nuqla.Domain.Safety;

public enum IncidentStatus { Open, Investigating, Resolved }

/// <summary>One safety report. A person reports it, or the server does when a captain
/// leaves the expected route. The caller has already checked the reporter, the trip
/// and the staff member's scope.</summary>
public sealed class Incident
{
    public const string Sos = "sos", Accident = "accident", RouteDeviation = "routeDeviation", Other = "other";
    private Incident() { }

    public Incident(string category, string description, DateTimeOffset now, Guid? reporterId, string? reporterRole,
        Guid? tripId, double? latitude, double? longitude)
    {
        if (category is not (Sos or Accident or RouteDeviation or Other) || (reporterId is null) != (category == RouteDeviation) ||
            reporterId == Guid.Empty || tripId == Guid.Empty || (category == RouteDeviation && tripId is null) ||
            (reporterId is null) != (reporterRole is null) || reporterRole is not (null or "rider" or "captain") ||
            (latitude is null) != (longitude is null) || !Place(latitude, longitude))
            throw new ArgumentException("Invalid incident.");
        Id = Guid.NewGuid();
        Category = category;
        Description = Text(description, 2000);
        ReporterId = reporterId; ReporterRole = reporterRole; TripId = tripId;
        Latitude = latitude; Longitude = longitude;
        CreatedAt = UpdatedAt = now;
    }

    public Guid Id { get; private set; }
    /// <summary>Given by the database; people read it as S-number.</summary>
    public long Number { get; private set; }
    public string Category { get; private set; } = "";
    public string Description { get; private set; } = "";
    public Guid? ReporterId { get; private set; }
    public string? ReporterRole { get; private set; }
    public Guid? TripId { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public IncidentStatus Status { get; private set; }
    public Guid? AssignedStaffId { get; private set; }
    public string? DecisionReason { get; private set; }
    public string? DecisionNotes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; } = 1;
    public string Reference => "S-" + Number;

    /// <summary>The same person asked for help again: keep one report with the newest place.</summary>
    public void Repeat(double? latitude, double? longitude, DateTimeOffset now)
    {
        if (Status == IncidentStatus.Resolved) throw new InvalidOperationException("Incident is closed.");
        if ((latitude is null) != (longitude is null) || !Place(latitude, longitude)) throw new ArgumentException("Invalid incident place.");
        if (latitude is not null && longitude is not null) { Latitude = latitude; Longitude = longitude; }
        Touch(now);
    }

    public void Assign(Guid staffId, DateTimeOffset now)
    {
        if (Status == IncidentStatus.Resolved || staffId == Guid.Empty) throw new InvalidOperationException("Incident cannot be assigned.");
        AssignedStaffId = staffId;
        Status = IncidentStatus.Investigating;
        Touch(now);
    }

    /// <summary>Everything is checked before anything changes, so a refused decision leaves the report as it was.</summary>
    public void Decide(Guid staffId, bool resolve, string reason, string? notes, DateTimeOffset now)
    {
        var checkedReason = Text(reason, 64);
        var checkedNotes = notes is null ? null : Text(notes, 2000);
        Assign(staffId, now);
        DecisionReason = checkedReason;
        DecisionNotes = checkedNotes;
        if (resolve) Status = IncidentStatus.Resolved;
    }

    private static bool Place(double? latitude, double? longitude) =>
        latitude is null && longitude is null ||
        latitude is { } lat && longitude is { } lon && double.IsFinite(lat) && double.IsFinite(lon) && lat is >= -90 and <= 90 && lon is >= -180 and <= 180;

    private void Touch(DateTimeOffset now) { UpdatedAt = now > UpdatedAt ? now : UpdatedAt; Version++; }

    private static string Text(string value, int length) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > length || !StoredText.Fits(value)
            ? throw new ArgumentException("Invalid incident text.") : value.Trim();
}
