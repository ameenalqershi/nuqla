namespace Nuqla.Domain.Dispatch;

/// <param name="Rating">Average rider rating from 1 to 5, or null for an unrated captain.</param>
/// <param name="RecentTrips">Trips the captain accepted during the last day.</param>
public sealed record DispatchCandidateFacts(Guid CaptainId, double EtaSeconds, double DistanceMeters, double? Rating, int RecentTrips);

/// <summary>Orders captains by the weighted rules, best first. Each measure is
/// compared with the best captain in the same group, so the weights mean the same
/// in a dense and in a sparse area.</summary>
public static class DispatchRanking
{
    // Closer than this is the same place for GPS. Without it one captain standing at the
    // pickup would leave every other captain no share of the nearness weights.
    private const double SamePlaceMeters = 50;
    private const double SamePlaceSeconds = 10;
    /// <summary>City driving speed, for the first order by straight line.</summary>
    public const double MetersPerSecond = SamePlaceMeters / SamePlaceSeconds;

    public static IReadOnlyList<DispatchCandidateFacts> Order(IReadOnlyCollection<DispatchCandidateFacts> candidates, DispatchRuleValues rules)
    {
        if (!rules.HasValidWeights) throw new ArgumentException("Invalid dispatch weights.", nameof(rules));
        if (!candidates.All(Valid)) throw new ArgumentException("Invalid dispatch candidate.", nameof(candidates));
        if (candidates.Count == 0) return [];
        var eta = candidates.Min(c => c.EtaSeconds);
        var distance = candidates.Min(c => c.DistanceMeters);
        var busiest = candidates.Max(c => c.RecentTrips);
        // A new captain is neither favoured nor punished: they count as the group's average.
        var usual = candidates.Average(c => c.Rating) ?? 5;
        double Score(DispatchCandidateFacts c) =>
            rules.EtaWeight * Nearness(eta, c.EtaSeconds, SamePlaceSeconds) + rules.DistanceWeight * Nearness(distance, c.DistanceMeters, SamePlaceMeters) +
            rules.RatingWeight * ((c.Rating ?? usual) / 5) +
            rules.FairnessWeight * (busiest == 0 ? 1 : 1 - (double)c.RecentTrips / busiest);
        return candidates.OrderByDescending(Score).ThenBy(c => c.EtaSeconds).ThenBy(c => c.DistanceMeters).ThenBy(c => c.CaptainId).ToArray();
    }

    private static double Nearness(double best, double value, double samePlace) => Math.Max(best, samePlace) / Math.Max(value, samePlace);
    private static bool Valid(DispatchCandidateFacts c) => c is not null && c.CaptainId != Guid.Empty &&
        double.IsFinite(c.EtaSeconds) && c.EtaSeconds >= 0 && double.IsFinite(c.DistanceMeters) && c.DistanceMeters >= 0 &&
        c.Rating is null or (>= 1 and <= 5) && c.RecentTrips >= 0;
}
