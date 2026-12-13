namespace Nuqla.Domain.Geography;

public enum LocationDecision
{
    Accepted, Stale, Future, InsufficientAccuracy, NonIncreasingSequence, OutOfOrderTimestamp
}

/// <summary>Evaluates one already-authorized tracking stream. The caller must
/// authenticate the writer and atomically persist accepted observations.</summary>
public sealed class LocationAcceptancePolicy
{
    public LocationAcceptancePolicy(TimeSpan maximumAge, TimeSpan allowedFutureSkew, double maximumAccuracyMeters)
    {
        if (maximumAge <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maximumAge));
        if (allowedFutureSkew < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(allowedFutureSkew));
        if (!double.IsFinite(maximumAccuracyMeters) || maximumAccuracyMeters <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumAccuracyMeters));
        MaximumAge = maximumAge;
        AllowedFutureSkew = allowedFutureSkew;
        MaximumAccuracyMeters = maximumAccuracyMeters;
    }

    public TimeSpan MaximumAge { get; }
    public TimeSpan AllowedFutureSkew { get; }
    public double MaximumAccuracyMeters { get; }

    public LocationDecision Evaluate(LocationObservation candidate, DateTimeOffset serverNow,
        LocationObservation? previous = null)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var age = serverNow - candidate.RecordedAt;
        if (age < -AllowedFutureSkew) return LocationDecision.Future;
        if (age > MaximumAge) return LocationDecision.Stale;
        if (candidate.AccuracyMeters > MaximumAccuracyMeters) return LocationDecision.InsufficientAccuracy;
        if (previous is not null)
        {
            if (candidate.Sequence <= previous.Sequence) return LocationDecision.NonIncreasingSequence;
            if (candidate.RecordedAt < previous.RecordedAt) return LocationDecision.OutOfOrderTimestamp;
        }
        return LocationDecision.Accepted;
    }
}
