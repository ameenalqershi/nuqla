namespace Nuqla.Domain.Identity;

/// <param name="SessionMinutes">How long a staff session lives without use.</param>
/// <param name="MaxLoginAttempts">Wrong sign-ins in a row before a 15 minute lock.</param>
public sealed record StaffSecurity(int SessionMinutes, int MaxLoginAttempts)
{
    // The values of the approved design.
    public static readonly StaffSecurity Initial = new(30, 5);
    public bool IsValid => SessionMinutes is >= 10 and <= 1440 && MaxLoginAttempts is >= 3 and <= 10;
    /// <summary>Half the session at most, so an app in use always renews in time.</summary>
    public TimeSpan AccessLifetime => TimeSpan.FromMinutes(Math.Min(15, SessionMinutes / 2.0));
    public TimeSpan SessionLifetime => TimeSpan.FromMinutes(SessionMinutes);
}

/// <summary>The single stored policy. Two-factor sign-in and two-person approval of
/// money are fixed in the server and are no choice here.</summary>
public sealed class StaffSecurityPolicy
{
    public static readonly Guid SingleId = new("b2f2c6f4-35f8-4b0c-8a55-0f7c5d1f9e21");
    private StaffSecurityPolicy() { }
    /// <param name="version">The initial values count as version 1.</param>
    public StaffSecurityPolicy(StaffSecurity values, DateTimeOffset now, long version)
    {
        if (version < 2) throw new ArgumentOutOfRangeException(nameof(version));
        Id = SingleId; Version = version; Set(values, now);
    }
    public Guid Id { get; private set; }
    public int SessionMinutes { get; private set; }
    public int MaxLoginAttempts { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public long Version { get; private set; }
    public StaffSecurity Values => new(SessionMinutes, MaxLoginAttempts);
    public void Change(StaffSecurity values, DateTimeOffset now) 
    {
        var next = checked(Version + 1);
        Set(values, now);
        Version = next;
    }
    private void Set(StaffSecurity values, DateTimeOffset now)
    {
        if (!values.IsValid) throw new ArgumentException("Invalid staff security policy.");
        (SessionMinutes, MaxLoginAttempts, UpdatedAt) = (values.SessionMinutes, values.MaxLoginAttempts, now);
    }
}
