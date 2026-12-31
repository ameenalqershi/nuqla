namespace Nuqla.Domain.Dispatch;

/// <summary>The one set of rules that decides which captains are offered a trip.
/// Weights are in basis points and always add up to 10000.</summary>
public sealed record DispatchRuleValues(int RadiusMeters, int OfferTimeoutSeconds, int MaxAttempts,
    int EtaWeight, int DistanceWeight, int RatingWeight, int FairnessWeight)
{
    // The proposal shown in the approved design.
    public static DispatchRuleValues Initial(int offerTimeoutSeconds, int maxAttempts) =>
        new(5000, offerTimeoutSeconds, maxAttempts, 4000, 2500, 1500, 2000);

    // Reassignment needs room for one offer besides the named captain's.
    public bool IsValid => RadiusMeters is >= 500 and <= 50_000 && OfferTimeoutSeconds is >= 10 and <= 120 &&
        MaxAttempts is >= 2 and <= 20 && HasValidWeights;
    public bool HasValidWeights => new[] { EtaWeight, DistanceWeight, RatingWeight, FairnessWeight }.All(w => w is >= 0 and <= 10_000) &&
        EtaWeight + DistanceWeight + RatingWeight + FairnessWeight == 10_000;
}

public sealed class DispatchRuleSet
{
    public static readonly Guid SingleId = new("6f0c8c0e-5d0b-4b57-9a43-1f5d2f6f7a10");
    private DispatchRuleSet() { }
    /// <param name="version">The deployment's own values count as version 1.</param>
    public DispatchRuleSet(DispatchRuleValues values, DateTimeOffset now, long version)
    {
        if (version < 2) throw new ArgumentOutOfRangeException(nameof(version));
        Id = SingleId; Version = version; Set(values, now);
    }

    public Guid Id { get; private set; }
    public int RadiusMeters { get; private set; }
    public int OfferTimeoutSeconds { get; private set; }
    public int MaxAttempts { get; private set; }
    public int EtaWeight { get; private set; }
    public int DistanceWeight { get; private set; }
    public int RatingWeight { get; private set; }
    public int FairnessWeight { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; }
    public DispatchRuleValues Values => new(RadiusMeters, OfferTimeoutSeconds, MaxAttempts, EtaWeight, DistanceWeight, RatingWeight, FairnessWeight);

    public void Change(DispatchRuleValues values, DateTimeOffset now) 
    {
        var next = checked(Version + 1);
        Set(values, now);
        Version = next;
    }

    private void Set(DispatchRuleValues v, DateTimeOffset now)
    {
        if (!v.IsValid) throw new ArgumentException("Invalid dispatch rules.");
        (RadiusMeters, OfferTimeoutSeconds, MaxAttempts) = (v.RadiusMeters, v.OfferTimeoutSeconds, v.MaxAttempts);
        (EtaWeight, DistanceWeight, RatingWeight, FairnessWeight) = (v.EtaWeight, v.DistanceWeight, v.RatingWeight, v.FairnessWeight);
        UpdatedAt = now;
    }
}
