namespace Nuqla.Domain.Identity;

public sealed class AdminCredential
{
    private AdminCredential() { }
    public AdminCredential(Guid actorId, string email, string passwordHash, string totpSecret)
    { ActorId = actorId; Email = email; PasswordHash = passwordHash; TotpSecret = totpSecret; }
    public Guid ActorId { get; private set; }
    public string Email { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public string TotpSecret { get; private set; } = "";
    public long LastTotpStep { get; private set; } = -1;
    public int FailedAttempts { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    /// <summary>True once the owner of the credential has signed in with it.</summary>
    public bool Used => LastTotpStep >= 0;
    public void Replace(string passwordHash, string totpSecret)
    { PasswordHash = passwordHash; TotpSecret = totpSecret; LastTotpStep = -1; FailedAttempts = 0; LockedUntil = null; }
    public void Fail(DateTimeOffset now, int maximum = 5) { FailedAttempts++; if (FailedAttempts >= maximum) { LockedUntil = now.AddMinutes(15); FailedAttempts = 0; } }
    public void Succeed(long step) { FailedAttempts = 0; LockedUntil = null; LastTotpStep = step; }
}
