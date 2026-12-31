using Nuqla.Domain.Common;

namespace Nuqla.Domain.Promotions;

/// <summary>Trusted completed-trip facts supplied by the trip service, never client assertions.</summary>
public sealed record CompletedTripFact(Guid TripId, Guid CaptainId, DateTimeOffset CompletedAt);

public sealed record IncentiveProgress(int Progress, int Target, bool TargetReached, long? EarnedRewardMinor);

public sealed class IncentiveCampaign
{
    public IncentiveCampaign(Guid id, string title, DateTimeOffset startsAt, DateTimeOffset expiresAt,
        int target, long rewardMinor)
    {
        // A window that storage would shorten to nothing is not a window.
        startsAt = PromotionTimestamp.Persisted(startsAt); expiresAt = PromotionTimestamp.Persisted(expiresAt);
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200 || !StoredText.Fits(title) || expiresAt <= startsAt || target <= 0 || rewardMinor <= 0)
            throw new ArgumentException("Invalid incentive terms");
        Id = id; Title = title.Trim(); StartsAt = startsAt;
        ExpiresAt = expiresAt; Target = target; RewardMinor = rewardMinor;
    }

    public Guid Id { get; }
    public string Title { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public int Target { get; }
    public long RewardMinor { get; }

    /// <summary>Counts distinct eligible trips; earning a reward does not mean it has been paid.
    /// Settlement must use a unique campaign/captain key with the financial ledger.</summary>
    public IncentiveProgress Evaluate(Guid captain, IEnumerable<CompletedTripFact> completedTrips, DateTimeOffset asOf)
    {
        if (captain == Guid.Empty) throw new ArgumentException("Invalid captain");
        ArgumentNullException.ThrowIfNull(completedTrips);
        var seen = new Dictionary<Guid, CompletedTripFact>();
        foreach (var trip in completedTrips)
        {
            if (trip.TripId == Guid.Empty || trip.CaptainId == Guid.Empty)
                throw new ArgumentException("Invalid completed trip facts");
            if (seen.TryGetValue(trip.TripId, out var previous) && previous != trip)
                throw new ArgumentException("Conflicting completed trip facts");
            seen[trip.TripId] = trip;
        }
        var count = seen.Values.Count(t => t.CaptainId == captain && t.CompletedAt >= StartsAt &&
            t.CompletedAt < ExpiresAt && t.CompletedAt <= asOf);
        var progress = Math.Min(count, Target);
        return new IncentiveProgress(progress, Target, progress == Target, progress == Target ? RewardMinor : null);
    }
}
