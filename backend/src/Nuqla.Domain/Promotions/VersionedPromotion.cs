namespace Nuqla.Domain.Promotions;

public sealed class VersionedPromotion
{
    public VersionedPromotion(PromotionTerms terms, long version = 1)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (version < 1) throw new ArgumentOutOfRangeException(nameof(version));
        Terms = terms;
        Version = version;
    }

    public PromotionTerms Terms { get; private set; }
    public Guid Id => Terms.Id;
    public long Version { get; private set; }

    public void Update(PromotionTerms replacement, long expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (expectedVersion != Version) throw new InvalidOperationException("version_conflict");
        if (replacement.Id != Id) throw new ArgumentException("Cannot change promotion identity");
        var next = checked(Version + 1);
        Terms = replacement;
        Version = next;
    }
}
