using Nuqla.Domain.Promotions;

namespace Nuqla.Application.Promotions;

public sealed record ReferralSignupResult(ReferralProfile Profile, ReferralAttribution? RequestedAttribution);

/// <summary>Single internal entry point for ID-01 after staging the authoritative rider.
/// Caller owns the READ COMMITTED signup transaction and must roll back on any failure.
/// A null referral code requests provisioning only; it never erases an attribution.
/// No reward, external delivery, implicit commit or client-facing registration.</summary>
public sealed class ReferralSignupWorkflow(ReferralSignupParticipant attribution,
    ReferralProvisioningParticipant provisioning)
{
    public async Task<ReferralSignupResult> CompleteAsync(Guid riderId, string? referralCode, CancellationToken ct)
    {
        // Validate/attribute first: an invalid supplied code must not provision a profile.
        var attributed = referralCode is null ? null :
            await attribution.AttributeAsync(riderId, referralCode, ct);
        var profile = await provisioning.EnsureProfileAsync(riderId, ct);
        return new(profile, attributed);
    }
}
