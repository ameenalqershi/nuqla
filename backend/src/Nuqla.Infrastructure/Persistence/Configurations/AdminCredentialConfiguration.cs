using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Domain.Identity;
namespace Nuqla.Infrastructure.Persistence.Configurations;

public sealed class AdminCredentialConfiguration : IEntityTypeConfiguration<AdminCredential>
{
    public void Configure(EntityTypeBuilder<AdminCredential> b)
    {
        b.ToTable("admin_credentials", "identity"); b.HasKey(x => x.ActorId);
        b.HasOne<UserAccount>().WithOne().HasForeignKey<AdminCredential>(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.Email).IsUnique(); b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.PasswordHash).HasMaxLength(256); b.Property(x => x.TotpSecret).HasMaxLength(2048);
    }
}
