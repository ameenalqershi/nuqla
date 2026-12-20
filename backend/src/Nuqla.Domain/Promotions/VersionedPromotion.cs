namespace Nuqla.Domain.Promotions;

public sealed class VersionedPromotion
{
    private VersionedPromotion() { }
    public VersionedPromotion(PromotionTerms terms, long version = 1, Guid? owner = null)
    {
        if (owner == Guid.Empty) throw new ArgumentException("Invalid offer owner", nameof(owner));
        OwnerId = owner;
        ArgumentNullException.ThrowIfNull(terms);
        if (version < 1) throw new ArgumentOutOfRangeException(nameof(version));
        Id = terms.Id;
        Apply(terms);
        Version = version;
    }

    public Guid Id { get; private set; }
    /// <summary>Null for an offer to everyone; otherwise the only rider who sees and uses it.</summary>
    public Guid? OwnerId { get; private set; }
    public string Code { get; private set; } = "";
    public string Title { get; private set; } = "";
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset ValidTo { get; private set; }
    public bool Enabled { get; private set; }
    public DiscountKind Kind { get; private set; }
    public PromotionEligibility Eligibility { get; private set; }
    public int? BasisPoints { get; private set; }
    public long? FixedMinor { get; private set; }
    public long? MaximumMinor { get; private set; }
    public int? TotalQuota { get; private set; }
    public int? PerActorQuota { get; private set; }
    /// <summary>The one city the offer belongs to; staff of that city manage it.</summary>
    public Guid CityId { get; private set; }
    public PromotionTerms Terms => new(Id, Code, Title, ValidFrom, ValidTo, Enabled, Kind,
        Eligibility, BasisPoints, FixedMinor, MaximumMinor, TotalQuota, PerActorQuota, CityId);
    public long Version { get; private set; }

    public void Update(PromotionTerms replacement, long expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (expectedVersion != Version) throw new InvalidOperationException("version_conflict");
        if (replacement.Id != Id) throw new ArgumentException("Cannot change promotion identity");
        var next = checked(Version + 1);
        Apply(replacement);
        Version = next;
    }

    private void Apply(PromotionTerms terms)
    {
        Code = terms.Code; Title = terms.Title; ValidFrom = terms.ValidFrom; ValidTo = terms.ValidTo;
        Enabled = terms.Enabled; Kind = terms.Kind; Eligibility = terms.Eligibility;
        BasisPoints = terms.BasisPoints; FixedMinor = terms.FixedMinor; MaximumMinor = terms.MaximumMinor;
        TotalQuota = terms.TotalQuota; PerActorQuota = terms.PerActorQuota; CityId = terms.CityId;
    }
}
