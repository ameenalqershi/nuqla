using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Authorization;

namespace Nuqla.Infrastructure.Persistence.Configurations;

/// <summary>Opt-in only: shared migration owner must explicitly apply this mapping.</summary>
public static class ResourceAuthorizationConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var b = model.Entity<ResourceGrant>();
        b.ToTable("resource_grants", "authorization", t =>
        {
            t.HasCheckConstraint("ck_resource_grant_ids", """
                "ActorId" <> '00000000-0000-0000-0000-000000000000' AND
                "ResourceId" <> '00000000-0000-0000-0000-000000000000' AND
                "GrantedBy" <> '00000000-0000-0000-0000-000000000000' AND "ActorId" <> "GrantedBy"
                """);
            t.HasCheckConstraint("ck_resource_grant_state", """
                ("RevokedAt" IS NULL AND "RevokedBy" IS NULL AND "Version" = 1)
                OR ("RevokedAt" IS NOT NULL AND "RevokedAt" >= "GrantedAt" AND "RevokedBy" IS NOT NULL AND
                "RevokedBy" <> '00000000-0000-0000-0000-000000000000' AND "Version" = 2)
                """);
            t.HasCheckConstraint("ck_resource_grant_keys", """
                "Permission" ~ '^[A-Za-z0-9._-]{1,128}$' AND
                "ResourceKind" ~ '^[A-Za-z0-9._-]{1,128}$'
                """);
        });
        b.HasKey(x => new { x.ActorId, x.Permission, x.ResourceKind, x.ResourceId });
        b.Property(x => x.Permission).HasMaxLength(128);
        b.Property(x => x.ResourceKind).HasMaxLength(128);
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}
