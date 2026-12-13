using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Domain.Identity;
namespace Nuqla.Infrastructure.Persistence.Configurations;

public sealed class LoginSessionConfiguration : IEntityTypeConfiguration<LoginSession>
{
    public void Configure(EntityTypeBuilder<LoginSession> b)
    {
        b.ToTable("sessions", "identity"); b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.AccessHash).IsUnique(); b.HasIndex(x => x.RefreshHash).IsUnique(); b.HasIndex(x => x.FamilyId);
        b.Property(x => x.AccessHash).HasMaxLength(64); b.Property(x => x.RefreshHash).HasMaxLength(64);
    }
}
