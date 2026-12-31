namespace Nuqla.Domain.Identity;

public sealed class LoginSession
{
    private LoginSession() { }
    public LoginSession(Guid id, Guid actorId, Guid familyId, string accessHash, string refreshHash, DateTimeOffset now,
        TimeSpan? accessLifetime = null, TimeSpan? refreshLifetime = null)
    { Id = id; ActorId = actorId; FamilyId = familyId; AccessHash = accessHash; RefreshHash = refreshHash;
      CreatedAt = now; AccessExpiresAt = now + (accessLifetime ?? TimeSpan.FromMinutes(15)); RefreshExpiresAt = now + (refreshLifetime ?? TimeSpan.FromDays(30)); }
    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid FamilyId { get; private set; }
    public string AccessHash { get; private set; } = "";
    public string RefreshHash { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset AccessExpiresAt { get; private set; }
    public DateTimeOffset RefreshExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Uses the refresh token, once. The recorded time is evidence and never changes.</summary>
    public void Rotate(DateTimeOffset now)
    {
        if (UsedAt is not null || RevokedAt is not null) throw new InvalidOperationException("The session is already used or revoked.");
        RequireCreated(now);
        UsedAt = now; RevokedAt = now;
    }

    /// <summary>Revokes the session. One that is already revoked keeps its first time.</summary>
    public void Revoke(DateTimeOffset now)
    {
        if (RevokedAt is not null) return;
        RequireCreated(now);
        RevokedAt = now;
    }

    /// <summary>Signs the session out whatever this server's clock says: a clock behind the one that
    /// created the session must not keep it alive, so it then ends at its creation.</summary>
    public void End(DateTimeOffset now) => Revoke(now < CreatedAt ? CreatedAt : now);

    private void RequireCreated(DateTimeOffset at)
    { if (at < CreatedAt) throw new ArgumentOutOfRangeException(nameof(at), "A session cannot end before it was created."); }
}
