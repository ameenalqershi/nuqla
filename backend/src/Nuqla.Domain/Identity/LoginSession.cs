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
    public void Rotate(DateTimeOffset now) { UsedAt = now; RevokedAt = now; }
    public void Revoke(DateTimeOffset now) => RevokedAt = now;
}
