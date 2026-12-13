namespace Nuqla.Domain.Promotions;

/// <summary>Attribution only. Persist with a unique referred-rider key inside the signup transaction.
/// A reward, if configured, is a separate financial operation.</summary>
public sealed record ReferralAttribution
{
    private ReferralAttribution(Guid referrerId, Guid referredId, DateTimeOffset attributedAt)
    { ReferrerId = referrerId; ReferredId = referredId; AttributedAt = attributedAt.ToUniversalTime(); }

    public Guid ReferrerId { get; }
    public Guid ReferredId { get; }
    public DateTimeOffset AttributedAt { get; }

    public static ReferralAttribution Create(Guid referrer, Guid referred, DateTimeOffset registeredAt,
        DateTimeOffset now, TimeSpan attributionWindow)
    {
        if (referrer == Guid.Empty || referred == Guid.Empty || attributionWindow < TimeSpan.Zero)
            throw new ArgumentException("Invalid referral facts");
        if (referrer == referred) throw new InvalidOperationException("self_referral");
        if (now < registeredAt || now - registeredAt > attributionWindow)
            throw new InvalidOperationException("referral_window_closed");
        return new ReferralAttribution(referrer, referred, now);
    }
}
