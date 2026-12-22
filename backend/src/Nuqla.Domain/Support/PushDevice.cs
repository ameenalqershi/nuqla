namespace Nuqla.Domain.Support;

/// <summary>One phone's push address, tied to the sign-in that registered it.
/// Signing out revokes that sign-in, which stops pushes to this phone.</summary>
public sealed class PushDevice
{
    private PushDevice() { }
    public PushDevice(Guid actorId, Guid sessionFamilyId, string token, string platform, DateTimeOffset now)
    {
        Id = Guid.NewGuid(); Token = token;
        Bind(actorId, sessionFamilyId, platform, now);
    }

    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid SessionFamilyId { get; private set; }
    public string Token { get; private set; } = "";
    public string Platform { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    public static bool ValidToken(string token) => token.Length is >= 20 and <= 2048 && token.All(c => c is > ' ' and <= '~');

    /// <summary>The newest sign-in on a phone owns its address.</summary>
    public void Bind(Guid actorId, Guid sessionFamilyId, string platform, DateTimeOffset now)
    {
        if (actorId == Guid.Empty || sessionFamilyId == Guid.Empty || platform is not ("android" or "ios") || !ValidToken(Token))
            throw new ArgumentException("Invalid push device.");
        // A late request from before the newest binding never takes the device back.
        if (now < UpdatedAt) throw new InvalidOperationException("A newer binding exists.");
        ActorId = actorId; SessionFamilyId = sessionFamilyId; Platform = platform; UpdatedAt = now.ToUniversalTime();
    }
}
