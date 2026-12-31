namespace Nuqla.Domain.Identity;

/// <summary>A code sent to a signed-in person for one named purpose. It is stored apart
/// from sign-in codes, so neither can ever be used in place of the other.</summary>
public sealed class AccountChallenge
{
    public const string Deletion = "deletion", PhoneChange = "phoneChange";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private AccountChallenge() { }
    public AccountChallenge(Guid id, Guid actorId, string purpose, string phone, string codeHash, DateTimeOffset now)
    {
        if (id == Guid.Empty || actorId == Guid.Empty || purpose is not (Deletion or PhoneChange) || string.IsNullOrEmpty(codeHash))
            throw new ArgumentException("Invalid account challenge.");
        Id = id; ActorId = actorId; Purpose = purpose; Phone = phone; CodeHash = codeHash; CreatedAt = now; ExpiresAt = now + Lifetime;
    }
    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public string Purpose { get; private set; } = "";
    public string Phone { get; private set; } = "";
    public string CodeHash { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int Attempts { get; private set; }
    public bool Consumed { get; private set; }
    public bool CanVerify(DateTimeOffset now) => !Consumed && Live(now);
    /// <summary>A used code still answers the exact request that used it, repeated with the same
    /// idempotency key, so a lost response can be read again. It never starts anything new.</summary>
    public bool CanAnswerAgain(DateTimeOffset now) => Consumed && Live(now);
    private bool Live(DateTimeOffset now) => Attempts < 5 && CreatedAt <= now && now < ExpiresAt;
    public void Attempt() => Attempts = Attempts < 5 ? Attempts + 1 : throw new InvalidOperationException("No attempts are left.");
    public void Consume() => Consumed = true;
}
