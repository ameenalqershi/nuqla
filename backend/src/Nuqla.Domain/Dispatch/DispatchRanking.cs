namespace Nuqla.Domain.Dispatch;

/// <param name="Rating">Average rider rating from 1 to 5, or null for an unrated captain.</param>
/// <param name="RecentTrips">Trips the captain accepted during the last day.</param>
public sealed record DispatchCandidateFacts(Guid CaptainId, double EtaSeconds, double DistanceMeters, double? Rating, int RecentTrips);

/// <summary>Orders captains by the weighted rules, best first. Each measure is
/// compared with the best captain in the same group, so the weights mean the same
/// in a dense and in a sparse area.</summary>
public static class DispatchRanking
{
    public static IReadOnlyList<DispatchCandidateFacts> Order(IReadOnlyCollection<DispatchCandidateFacts> candidates, DispatchRuleValues rules)
    {
        if (candidates.Count == 0) return [];
        var eta = candidates.Min(c => c.EtaSeconds);
        var distance = candidates.Min(c => c.DistanceMeters);
        var busiest = candidates.Max(c => c.RecentTrips);
        // A new captain is neither favoured nor punished: they count as the group's average.
        var usual = candidates.Average(c => c.Rating) ?? 5;
        double Score(DispatchCandidateFacts c) =>
            rules.EtaWeight * Nearness(eta, c.EtaSeconds) + rules.DistanceWeight * Nearness(distance, c.DistanceMeters) +
            rules.RatingWeight * ((c.Rating ?? usual) / 5) +
            rules.FairnessWeight * (busiest == 0 ? 1 : 1 - (double)c.RecentTrips / busiest);
        return candidates.OrderByDescending(Score).ThenBy(c => c.EtaSeconds).ThenBy(c => c.CaptainId).ToArray();
    }

    private static double Nearness(double best, double value) => value <= 0 ? 1 : best / value;
}
