using Nuqla.Domain.Common;

namespace Nuqla.Domain.Authorization;

/// <summary>A named permission set shared by every staff member holding it.</summary>
public sealed class StaffRoleRecord
{
    private StaffRoleRecord() { }
    public StaffRoleRecord(Guid id, int position, string name, string description, bool owner, string[] permissions)
    {
        if (id == Guid.Empty) throw new ArgumentException("Role identity required.", nameof(id));
        Id = id; Position = position; Description = description; Owner = owner;
        Set(name, permissions);
    }
    public Guid Id { get; private set; }
    public int Position { get; private set; }
    public string Name { get; private set; } = "";
    public string Description { get; private set; } = "";
    /// <summary>Full access over every city. Provisioned from the server console only.</summary>
    public bool Owner { get; private set; }
    private string[] _permissions = [];
    /// <summary>A copy: the set changes only through <see cref="Update"/>, which counts a version.</summary>
    public string[] Permissions { get => [.. _permissions]; private set => _permissions = value; }
    public long Version { get; private set; } = 1;
    public void Update(string name, string[] permissions) { Set(name, permissions); Version = checked(Version + 1); }
    private void Set(string name, string[] permissions)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || !StoredText.Fits(name) || permissions.Length is 0 or > 256 ||
            permissions.Any(p => !ResourceGrant.ValidKey(p))) throw new ArgumentException("Named permission set required.");
        Name = name; Permissions = permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }
}

/// <summary>One staff member's role and city. The city is the explicit scope: it
/// opens the captains, trips and settlements of that city for the role's
/// permissions and nothing else. Null means every city and only fits an owner.</summary>
public sealed class StaffAssignment
{
    private StaffAssignment() { }
    public StaffAssignment(Guid actorId, Guid roleId, Guid? cityId, string email, Guid? assignedBy, DateTimeOffset now)
    {
        if (actorId == Guid.Empty || roleId == Guid.Empty || cityId == Guid.Empty || assignedBy == actorId ||
            string.IsNullOrWhiteSpace(email)) throw new ArgumentException("Complete staff assignment required.");
        ActorId = actorId; RoleId = roleId; CityId = cityId; Email = email; AssignedBy = assignedBy; AssignedAt = now;
    }
    public Guid ActorId { get; private set; }
    public Guid RoleId { get; private set; }
    public Guid? CityId { get; private set; }
    public string Email { get; private set; } = "";
    public Guid? AssignedBy { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }
    public Guid? ActivationNonce { get; private set; }
    public DateTimeOffset? ActivationExpiresAt { get; private set; }
    public int ActivationFailures { get; private set; }
    public long Version { get; private set; } = 1;

    public void Reassign(Guid roleId, Guid cityId, Guid assignedBy, DateTimeOffset now)
    {
        if (roleId == Guid.Empty || cityId == Guid.Empty || assignedBy == Guid.Empty || assignedBy == ActorId)
            throw new ArgumentException("Role, city and another administrator required.");
        RoleId = roleId; CityId = cityId; AssignedBy = assignedBy; AssignedAt = now; Version = checked(Version + 1);
    }
    public void IssueActivation(Guid nonce, DateTimeOffset expiresAt)
    { ActivationNonce = nonce; ActivationExpiresAt = expiresAt; ActivationFailures = 0; }
    public void FailActivation() => ActivationFailures++;
    public bool CanActivate(DateTimeOffset now) => ActivationNonce is not null && ActivationExpiresAt > now && ActivationFailures < 10;
}

/// <summary>Append-only record of one administrative change. Values are safe to show.</summary>
public sealed class AuditEntry
{
    private AuditEntry() { }
    /// <summary>Changes made from the server command line, which has no signed-in person.</summary>
    public static readonly Guid Console = new("c0c0c0c0-0000-4000-8000-000000000001");
    public AuditEntry(Guid actorId, string action, string resourceType, Guid resourceId, string? before, string? after, DateTimeOffset now)
    {
        if (actorId == Guid.Empty || resourceId == Guid.Empty || string.IsNullOrWhiteSpace(action) || string.IsNullOrWhiteSpace(resourceType))
            throw new ArgumentException("Complete audit entry required.");
        Id = Guid.NewGuid(); ActorId = actorId; Action = action; ResourceType = resourceType; ResourceId = resourceId;
        Before = Cut(before); After = Cut(after); OccurredAt = now;
    }
    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public string Action { get; private set; } = "";
    public string ResourceType { get; private set; } = "";
    public Guid ResourceId { get; private set; }
    public string? Before { get; private set; }
    public string? After { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    private static string? Cut(string? value) => value is { Length: > 4000 } ? value[..4000] : value;
}
