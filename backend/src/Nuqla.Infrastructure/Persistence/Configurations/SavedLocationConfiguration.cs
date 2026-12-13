using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Places;
namespace Nuqla.Infrastructure.Persistence.Configurations;

public sealed class SavedLocationConfiguration : IEntityTypeConfiguration<SavedLocation>
{
    public void Configure(EntityTypeBuilder<SavedLocation> b)
    {
        b.ToTable("saved_locations", "customers", t =>
        {
            t.HasCheckConstraint("ck_location_latitude", "\"Latitude\" BETWEEN -90 AND 90");
            t.HasCheckConstraint("ck_location_longitude", "\"Longitude\" BETWEEN -180 AND 180");
            t.HasCheckConstraint("ck_location_kind", "\"Kind\" IN ('home','work','other')");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Label).HasMaxLength(100);
        b.Property(x => x.Kind).HasMaxLength(16);
        b.Property(x => x.AddressLabel).HasMaxLength(200);
        b.Property(x => x.FormattedAddress).HasMaxLength(500);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.ActorId, x.Id });
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
