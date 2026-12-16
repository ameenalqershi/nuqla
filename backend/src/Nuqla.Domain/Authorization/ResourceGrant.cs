namespace Nuqla.Domain.Authorization;

/// <summary>Exact resource and operation grant. City-wide staff access is a separate, explicit StaffAssignment.</summary>
public sealed class ResourceGrant
{
    private ResourceGrant() { }
    public ResourceGrant(Guid actorId, string permission, string resourceKind, Guid resourceId, Guid grantedBy, DateTimeOffset now)
    {
        if (actorId == Guid.Empty || resourceId == Guid.Empty || grantedBy == Guid.Empty || actorId == grantedBy ||
            !ValidKey(permission) || !ValidKey(resourceKind) || now.Offset != TimeSpan.Zero)
            throw new ArgumentException("Invalid scoped grant evidence.");
        ActorId = actorId; Permission = permission; ResourceKind = resourceKind;
        ResourceId = resourceId; GrantedBy = grantedBy; GrantedAt = now;
    }

    public Guid ActorId { get; private set; }
    public string Permission { get; private set; } = "";
    public string ResourceKind { get; private set; } = "";
    public Guid ResourceId { get; private set; }
    public Guid GrantedBy { get; private set; }
    public DateTimeOffset GrantedAt { get; private set; }
    public Guid? RevokedBy { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public long Version { get; private set; } = 1;

    public bool Allows(Guid actorId, string permission, string resourceKind, Guid resourceId, DateTimeOffset now)
        => ActorId == actorId && Permission == permission && ResourceKind == resourceKind &&
           ResourceId == resourceId && GrantedAt <= now && RevokedAt is null;

    public void Revoke(Guid revokedBy, long expectedVersion, DateTimeOffset now)
    {
        if (revokedBy == Guid.Empty || expectedVersion != Version || RevokedAt is not null ||
            now.Offset != TimeSpan.Zero || now < GrantedAt)
            throw new InvalidOperationException("Invalid or stale revocation.");
        RevokedBy = revokedBy; RevokedAt = now; Version = checked(Version + 1);
    }

    public static bool ValidKey(string? key) => key is { Length: > 0 and <= 128 } &&
        key.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
}
