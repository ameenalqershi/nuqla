namespace Nuqla.Domain.Geography;

public sealed record LocationObservation
{
    public LocationObservation(GeoCoordinate point, DateTimeOffset recordedAt,
        double accuracyMeters, long sequence, double? headingDegrees = null,
        double? speedMetersPerSecond = null)
    {
        if (!double.IsFinite(accuracyMeters) || accuracyMeters < 0)
            throw new ArgumentOutOfRangeException(nameof(accuracyMeters));
        if (sequence < 0)
            throw new ArgumentOutOfRangeException(nameof(sequence));
        if (headingDegrees is double heading && (!double.IsFinite(heading) || heading is < 0 or >= 360))
            throw new ArgumentOutOfRangeException(nameof(headingDegrees));
        if (speedMetersPerSecond is double speed && (!double.IsFinite(speed) || speed < 0))
            throw new ArgumentOutOfRangeException(nameof(speedMetersPerSecond));
        Point = point;
        RecordedAt = recordedAt.ToUniversalTime();
        AccuracyMeters = accuracyMeters;
        Sequence = sequence;
        HeadingDegrees = headingDegrees;
        SpeedMetersPerSecond = speedMetersPerSecond;
    }

    public GeoCoordinate Point { get; }
    public DateTimeOffset RecordedAt { get; }
    public double AccuracyMeters { get; }
    public long Sequence { get; }
    public double? HeadingDegrees { get; }
    public double? SpeedMetersPerSecond { get; }
}
