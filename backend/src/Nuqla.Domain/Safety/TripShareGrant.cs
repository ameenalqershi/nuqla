using System.Buffers;
using System.Security.Cryptography;

namespace Nuqla.Domain.Safety;

/// <summary>One revocable, time-bounded public read capability. The application
/// must independently verify current trip participation and lifecycle before
/// issuance or revocation, and current trip share eligibility before resolution.</summary>
public sealed class TripShareGrant
{
    private TripShareGrant() { }

    public Guid Id { get; private set; }
    public Guid TripId { get; private set; }
    public Guid IssuerId { get; private set; }
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    // Policy supplies the expiry and maximum lifetime; no implicit production TTL.
    // The raw bearer token is returned exactly once and never stored by the grant.
    public static TripShareGrant Issue(Guid tripId, Guid issuerId,
        DateTimeOffset now, DateTimeOffset expiresAt, TimeSpan maximumLifetime,
        out string token)
    {
        if (tripId == Guid.Empty || issuerId == Guid.Empty)
            throw new ArgumentException("Trip and issuer identities are required.");
        // PostgreSQL keeps microseconds: compare what will be stored, so the link never expires as it is made.
        static DateTimeOffset Stored(DateTimeOffset at) => new(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);
        // The grant also holds exactly that, so it answers the same before it is saved and after it is read back.
        var (created, expires) = (Stored(now), Stored(expiresAt));
        if (maximumLifetime <= TimeSpan.Zero || expires <= created ||
            expiresAt - now > maximumLifetime)
            throw new ArgumentOutOfRangeException(nameof(expiresAt));

        var secret = RandomNumberGenerator.GetBytes(32);
        try
        {
            token = Convert.ToHexString(secret);
            return new TripShareGrant
            {
                Id = Guid.NewGuid(), TripId = tripId, IssuerId = issuerId,
                CreatedAt = created, ExpiresAt = expires,
                TokenHash = Convert.ToHexString(SHA256.HashData(secret))
            };
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    // Digest for indexed storage lookup; never persist the candidate token.
    public static bool TryGetTokenHash(string? token, out string hash)
    {
        hash = "";
        if (token is null || token.Length != 64) return false;
        Span<byte> secret = stackalloc byte[32];
        try
        {
            if (Convert.FromHexString(token.AsSpan(), secret, out var consumed, out var written) != OperationStatus.Done ||
                consumed != 64 || written != 32 ||
                !string.Equals(token, Convert.ToHexString(secret), StringComparison.Ordinal))
                return false;
            hash = Convert.ToHexString(SHA256.HashData(secret));
            return true;
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    public bool CanResolve(Guid tripId, string? token, DateTimeOffset now,
        bool currentTripAllowsSharing)
    {
        if (!currentTripAllowsSharing || tripId != TripId || tripId == Guid.Empty ||
            now < CreatedAt || now >= ExpiresAt || RevokedAt.HasValue ||
            token is null || token.Length != 64 || TokenHash.Length != 64)
            return false;

        Span<byte> secret = stackalloc byte[32];
        Span<byte> expected = stackalloc byte[32];
        try
        {
            if (Convert.FromHexString(token.AsSpan(), secret, out var consumed, out var written) != OperationStatus.Done ||
                consumed != 64 || written != 32 ||
                Convert.FromHexString(TokenHash.AsSpan(), expected, out var hashConsumed, out var hashWritten) != OperationStatus.Done ||
                hashConsumed != 64 || hashWritten != 32)
                return false;

            // Require the exact canonical token form, not alternative spellings.
            if (!string.Equals(token, Convert.ToHexString(secret), StringComparison.Ordinal))
                return false;
            Span<byte> actual = stackalloc byte[32];
            SHA256.HashData(secret, actual);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    // The caller supplies a trusted participant decision from the trip authority.
    // This is deliberately not an HTTP authorization boundary on its own.
    public bool TryRevoke(Guid tripId, bool authorizedParticipant, DateTimeOffset now)
    {
        if (!authorizedParticipant || tripId != TripId || tripId == Guid.Empty ||
            now < CreatedAt)
            return false;

        RevokedAt ??= now;
        return true;
    }
}
