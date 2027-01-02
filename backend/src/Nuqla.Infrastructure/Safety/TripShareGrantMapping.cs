using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Domain.Safety;

namespace Nuqla.Infrastructure.Safety;

public static class TripShareGrantMapping
{
    public const string Sequence = "Sequence";

    public static void Configure(EntityTypeBuilder<TripShareGrant> b, string schema = "safety")
    {
        b.ToTable("trip_share_grants", schema, t =>
        {
            t.HasCheckConstraint("ck_share_digest", "token_hash ~ '^[0-9A-F]{64}$'");
            t.HasCheckConstraint("ck_share_expiry", "expires_at > created_at");
            t.HasCheckConstraint("ck_share_revocation", "revoked_at IS NULL OR revoked_at >= created_at");
            t.HasCheckConstraint("ck_share_identity", "trip_id <> '00000000-0000-0000-0000-000000000000'::uuid AND issuer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.TripId).HasColumnName("trip_id");
        b.Property(x => x.IssuerId).HasColumnName("issuer_id");
        b.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        // The order links were made in. Links of one trip are made under its lock, so a later one is always greater.
        b.Property<long>(Sequence).HasColumnName("sequence").UseIdentityAlwaysColumn();
        b.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        b.Property(x => x.RevokedAt).HasColumnName("revoked_at").IsConcurrencyToken();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.TripId).HasFilter("revoked_at IS NULL");
    }
}
