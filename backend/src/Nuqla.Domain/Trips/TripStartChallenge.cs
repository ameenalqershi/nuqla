namespace Nuqla.Domain.Trips;

/// <summary>One challenge per trip. Nonce is not the code; attempts survive
/// reissuance, requests and process restart. A used challenge cannot be renewed.</summary>
public sealed class TripStartChallenge
{
    private TripStartChallenge() { }
    public Guid TripId { get; private set; }
    public long TripVersion { get; private set; }
    private byte[] _nonce = [];
    /// <summary>A copy: a challenge that was issued keeps the nonce its code was made from.</summary>
    public byte[] Nonce { get => [.. _nonce]; private set => _nonce = value; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int FailedAttempts { get; private set; }
    public int AttemptLimit { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    public TripStartChallenge(Guid tripId, long version, byte[] nonce,
        DateTimeOffset now, TimeSpan lifetime, int attemptLimit)
    {
        if (tripId == Guid.Empty || attemptLimit is < 1 or > 10)
            throw new ArgumentException("Invalid challenge identity or limit.");
        TripId = tripId;
        AttemptLimit = attemptLimit;
        Issue(version, nonce, now, lifetime);
    }

    public bool Exhausted => FailedAttempts >= AttemptLimit;

    public void Renew(long version, byte[] nonce, DateTimeOffset now, TimeSpan lifetime)
    {
        if (ConsumedAt is not null || Exhausted || now < ExpiresAt || version != TripVersion)
            throw new InvalidOperationException("Challenge cannot be renewed.");
        Issue(version, nonce, now, lifetime);
    }

    private void Issue(long version, byte[] nonce, DateTimeOffset now, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(nonce);
        if (version < 1 || nonce.Length != 32 ||
            lifetime < TimeSpan.FromMinutes(1) || lifetime > TimeSpan.FromMinutes(15))
            throw new ArgumentException("Invalid challenge policy.");
        TripVersion = version;
        Nonce = nonce.ToArray();
        IssuedAt = now;
        ExpiresAt = now.Add(lifetime);
    }

    public bool IsUsable(long version, DateTimeOffset now) =>
        version == TripVersion && !Exhausted && ConsumedAt is null &&
        now >= IssuedAt && now < ExpiresAt;

    public void Fail(long version, DateTimeOffset now)
    {
        if (!IsUsable(version, now)) throw new InvalidOperationException("Challenge unavailable.");
        FailedAttempts++;
    }

    public void Consume(long version, DateTimeOffset now)
    {
        if (!IsUsable(version, now)) throw new InvalidOperationException("Challenge unavailable.");
        ConsumedAt = now;
    }
}
