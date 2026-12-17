using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Persistence.Configurations;

internal static class AccountPrivacyConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var challenge = model.Entity<AccountChallenge>();
        challenge.ToTable("account_challenges", "identity", t =>
        {
            t.HasCheckConstraint("ck_account_challenge_attempts", "\"Attempts\" BETWEEN 0 AND 5");
            t.HasCheckConstraint("ck_account_challenge_purpose", "\"Purpose\" IN ('deletion','phoneChange')");
        });
        challenge.HasKey(x => x.Id); challenge.Property(x => x.Id).ValueGeneratedNever();
        challenge.Property(x => x.Purpose).HasMaxLength(20); challenge.Property(x => x.Phone).HasMaxLength(20); challenge.Property(x => x.CodeHash).HasMaxLength(64);
        challenge.HasIndex(x => new { x.ActorId, x.CreatedAt }); challenge.HasIndex(x => new { x.Phone, x.CreatedAt });
        challenge.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Cascade);
        var deletion = model.Entity<AccountDeletion>();
        deletion.ToTable("account_deletions", "identity");
        deletion.HasKey(x => x.Id); deletion.Property(x => x.Id).ValueGeneratedNever();
        deletion.Property(x => x.ReasonCode).HasMaxLength(40); deletion.Property(x => x.Notes).HasMaxLength(1000);
        deletion.HasIndex(x => x.ActorId).IsUnique(); deletion.HasIndex(x => x.DueAt).HasFilter("\"ErasedAt\" IS NULL");
        deletion.HasOne<UserAccount>().WithOne().HasForeignKey<AccountDeletion>(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
