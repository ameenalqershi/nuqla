using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nuqla.Domain.Identity;
namespace Nuqla.Infrastructure.Persistence.Configurations;

public sealed class LoginChallengeConfiguration : IEntityTypeConfiguration<LoginChallenge>
{
    public void Configure(EntityTypeBuilder<LoginChallenge> b)
    {
        b.ToTable("login_challenges", "identity", t => t.HasCheckConstraint("ck_otp_attempts", "\"Attempts\" BETWEEN 0 AND 5"));
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasIndex(x => new { x.Phone, x.CreatedAt }); b.HasIndex(x => x.ExpiresAt);
        b.Property(x => x.Phone).HasMaxLength(20); b.Property(x => x.Role).HasMaxLength(20); b.Property(x => x.CodeHash).HasMaxLength(64);
    }
}
