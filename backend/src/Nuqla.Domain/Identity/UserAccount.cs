namespace Nuqla.Domain.Identity;

public sealed class UserAccount
{
    private UserAccount() { }
    public UserAccount(Guid id, string phone, string role, DateTimeOffset now)
    {
        if (role is not ("rider" or "captain" or "control")) throw new ArgumentException("Invalid role");
        Id = id; Phone = phone; Role = role; CreatedAt = now;
    }
    public Guid Id { get; private set; }
    public string Phone { get; private set; } = "";
    public string Role { get; private set; } = "";
    public string FullName { get; private set; } = "";
    public string? Email { get; private set; }
    public string? EmergencyPhone { get; private set; }
    public string Status { get; private set; } = "active";
    public long Version { get; private set; } = 1;
    public DateTimeOffset CreatedAt { get; private set; }
    public string Language { get; private set; } = "ar";
    public bool PushEnabled { get; private set; } = true;
    public bool MarketingEnabled { get; private set; }
    private string[] _permissions = [];
    /// <summary>A copy: permissions change only through <see cref="SetPermissions"/>, which counts a version.</summary>
    public string[] Permissions { get => [.. _permissions]; private set => _permissions = value; }
    public void UpdateProfile(string name, string? email, string? emergencyPhone)
    { FullName = name; Email = email; EmergencyPhone = emergencyPhone; Version++; }
    public void UpdatePreferences(string language, bool push, bool marketing)
    { Language = language; PushEnabled = push; MarketingEnabled = marketing; Version++; }
    public void SetPermissions(string[] permissions)
    { if (Role != "control") throw new InvalidOperationException(); Permissions = [.. permissions]; Version++; }
    public void ChangePhone(string phone) { Phone = phone; Version++; }
    public void RequestDeletion()
    { if (Role == "control" || Status != "active") throw new InvalidOperationException(); Status = "pendingDeletion"; Version++; }
    /// <summary>Removes every personal detail and frees the phone number for a new account.</summary>
    public void Erase()
    {
        if (Status != "pendingDeletion") throw new InvalidOperationException();
        Phone = ErasedPhone + Id.ToString("N")[..12]; FullName = ""; Email = null; EmergencyPhone = null;
        PushEnabled = false; MarketingEnabled = false; Version++;
    }
    public const string ErasedPhone = "deleted:";
    public void Suspend() { Status = "suspended"; Version++; }
    public void Reactivate() { Status = "active"; Version++; }
}
