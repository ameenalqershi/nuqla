using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Identity;

namespace Nuqla.Infrastructure.Persistence.Configurations;

internal static class AdministrationConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var setting = model.Entity<SettingRevision>();
        setting.ToTable("setting_revisions", "administration", t => t.HasCheckConstraint("ck_setting_revision", "\"Version\" > 1"));
        setting.HasKey(x => new { x.Key, x.Version });
        setting.Property(x => x.Key).HasMaxLength(64); setting.Property(x => x.Value).HasMaxLength(2000);
        setting.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ChangedBy).OnDelete(DeleteBehavior.Restrict);

        var review = model.Entity<RiskReview>();
        review.ToTable("risk_reviews", "administration", t => t.HasCheckConstraint("ck_risk_review", """
            "AmountMinor" >= 0 AND ("DecidedBy" IS NULL) = ("Status" = 'Pending') AND ("DecidedAt" IS NULL) = ("Status" = 'Pending')
            AND ("ReasonCode" IS NOT NULL) = ("Status" = 'Confirmed') AND "AccountRole" IN ('rider','captain')
            """));
        review.HasKey(x => x.Id); review.Property(x => x.Id).ValueGeneratedNever();
        review.Property(x => x.Rule).HasMaxLength(40); review.Property(x => x.AccountRole).HasMaxLength(16); review.Property(x => x.Evidence).HasMaxLength(300);
        review.Property(x => x.Status).HasConversion<string>().HasMaxLength(16); review.Property(x => x.ReasonCode).HasMaxLength(60); review.Property(x => x.Version).IsConcurrencyToken();
        review.HasIndex(x => new { x.Rule, x.OperationId }).IsUnique(); review.HasIndex(x => x.CreatedAt);
        review.HasIndex(x => new { x.Rule, x.AccountId }).IsUnique().HasFilter("\"Status\" = 'Pending'").HasDatabaseName("IX_risk_reviews_waiting");
        review.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        review.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
