namespace Nuqla.Domain.Identity;

public sealed class LoginChallenge
{
    private LoginChallenge() { }
    public LoginChallenge(Guid id, string phone, string role, string codeHash, DateTimeOffset now)
    { Id = id; Phone = phone; Role = role; CodeHash = codeHash; CreatedAt = now; ExpiresAt = now.AddMinutes(5); }
    public Guid Id { get; private set; }
    public string Phone { get; private set; } = "";
    public string Role { get; private set; } = "";
    public string CodeHash { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int Attempts { get; private set; }
    public bool Consumed { get; private set; }
    public bool CanVerify(DateTimeOffset now) => !Consumed && Attempts < 5 && now < ExpiresAt;
    public void Attempt() => Attempts++;
    public void Consume() => Consumed = true;
}
