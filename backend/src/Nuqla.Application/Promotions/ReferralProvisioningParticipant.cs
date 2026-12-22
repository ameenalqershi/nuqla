using System.Security.Cryptography;
using Nuqla.Application.Common;

namespace Nuqla.Application.Promotions;

public interface IReferralProfileStore
{
    Task LockAsync(CancellationToken ct);
    Task<ReferralProfile?> FindOwnedAsync(Guid riderId, CancellationToken ct);
    Task<bool> CodeExistsAsync(string code, CancellationToken ct);
    Task StageProfileAsync(ReferralProfile profile, CancellationToken ct);
}

/// <summary>Server-owned HTTPS base URL, with the referral token appended as a path segment.
/// No default domain and no client-controlled redirects.</summary>
public sealed class ReferralSharePolicy
{
    public Uri BaseUri { get; }
    public ReferralSharePolicy(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) || !uri.AbsolutePath.EndsWith("/", StringComparison.Ordinal) ||
            uri.AbsoluteUri.Length > 1800)
            throw new ArgumentException("Referral base must be an explicit HTTPS directory URL.", nameof(baseUrl));
        BaseUri = uri;
    }

    public string Link(string code)
    {
        if (!IsCode(code)) throw new ArgumentException("Invalid referral token.", nameof(code));
        return new Uri(BaseUri, code).AbsoluteUri;
    }

    /// Codes given out now (eight readable letters and digits), or the 32 hex digits given out before.
    public static bool IsCode(string code) =>
        code.Length == 8 && code.All(c => ReferralProvisioningParticipant.CodeAlphabet.Contains(c)) ||
        code.Length == 32 && code.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
}

/// <summary>Internal signup participant. Requires the same caller transaction as identity,
/// after authoritative account staging. No reward creation and no independent commit.</summary>
public sealed class ReferralProvisioningParticipant(IReferralProfileStore profiles,
    IReferralIdentitySource identities, ReferralSharePolicy share)
{
    public async Task<ReferralProfile> EnsureProfileAsync(Guid riderId, CancellationToken ct)
    {
        if (riderId == Guid.Empty) throw AppFault.Invalid("معرف الحساب غير صحيح");
        await profiles.LockAsync(ct);
        var identity = await identities.ReadRiderAsync(riderId, ct);
        if (identity is null || identity.RiderId != riderId || !identity.Active)
            throw AppFault.Forbidden();
        var existing = await profiles.FindOwnedAsync(riderId, ct);
        if (existing is not null)
        {
            if (existing.OwnerId != riderId) throw AppFault.Forbidden();
            return existing; // Existing share links remain stable across configuration changes.
        }
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var code = NewCode();
            if (await profiles.CodeExistsAsync(code, ct)) continue;
            var profile = new ReferralProfile(riderId, code, share.Link(code));
            await profiles.StageProfileAsync(profile, ct);
            return profile;
        }
        throw new AppFault(503, "storage_unavailable", "تعذر إنشاء رمز الإحالة");
    }

    /// Eight letters and digits a friend can read aloud and type: no 0/O or 1/I to confuse.
    /// About 40 bits; a code that is taken is drawn again.
    internal const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    internal static string NewCode() => string.Create(8, 0, static (span, _) =>
    {
        for (var i = 0; i < span.Length; i++) span[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
    });
}
