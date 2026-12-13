using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Domain.Identity;
namespace Nuqla.Infrastructure.Persistence.Configurations;

public sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> b)
    {
        b.ToTable("accounts", "identity", t => { t.HasCheckConstraint("ck_account_role", "\"Role\" IN ('rider','captain','control')"); t.HasCheckConstraint("ck_account_status", "\"Status\" IN ('active','suspended','pendingDeletion')"); });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasIndex(x => new { x.Phone, x.Role }).IsUnique();
        b.Property(x => x.Phone).HasMaxLength(20); b.Property(x => x.Role).HasMaxLength(20);
        b.Property(x => x.FullName).HasMaxLength(100); b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.EmergencyPhone).HasMaxLength(20); b.Property(x => x.Status).HasMaxLength(30);
        b.Property(x => x.Language).HasMaxLength(5); b.Property(x => x.Version).IsConcurrencyToken();
    }
}
