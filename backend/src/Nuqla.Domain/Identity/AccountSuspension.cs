namespace Nuqla.Domain.Identity;

/// <summary>End of a temporary suspension; the row exists only while it applies.
/// A suspended account is signed out, so its end matters only at the next sign-in.</summary>
public sealed class AccountSuspension
{
    private AccountSuspension() { }
    public AccountSuspension(Guid actorId, DateTimeOffset until)
    {
        if (actorId == Guid.Empty) throw new ArgumentException("Account required.");
        ActorId = actorId; Until = until.ToUniversalTime();
    }
    public Guid ActorId { get; private set; }
    public DateTimeOffset Until { get; private set; }
}
