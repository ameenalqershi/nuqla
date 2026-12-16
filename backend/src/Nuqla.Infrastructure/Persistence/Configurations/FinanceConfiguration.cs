using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;

namespace Nuqla.Infrastructure.Persistence.Configurations;

public static class FinanceConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var e=model.Entity<CaptainEarning>();
        e.ToTable("earnings","finance",t=>t.HasCheckConstraint("ck_earning_amount","""
            "GrossMinor" > 0 AND "CommissionMinor" BETWEEN 0 AND "GrossMinor"
            AND "NetMinor" = "GrossMinor" - "CommissionMinor" AND "RecordedBy" <> "CaptainId"
            """));
        e.HasKey(x=>x.Id);e.Property(x=>x.Id).ValueGeneratedNever();
        e.HasIndex(x=>x.PaymentId).IsUnique();e.HasIndex(x=>x.TripId).IsUnique();
        e.HasIndex(x=>x.EvidenceId).IsUnique();e.HasIndex(x=>x.CaptainId);
        e.HasOne<PaymentOperation>().WithMany().HasForeignKey(x=>x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<TripLifecycle>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.RecordedBy).OnDelete(DeleteBehavior.Restrict);
        var w=model.Entity<CaptainWithdrawal>();
        w.ToTable("withdrawals","finance",t=>t.HasCheckConstraint("ck_withdrawal_shape","""
            "AmountMinor" > 0 AND "FeeMinor" >= 0 AND "FeeMinor" < "AmountMinor" AND
            (("Status" = 'Pending' AND "Version" = 1)
            OR ("Status" = 'Approved' AND "Version" = 2)
            OR ("Status" = 'Processing' AND "Version" = 3)
            OR ("Status" IN ('Succeeded','Failed') AND "Version" = 4)
            OR ("Status" = 'Rejected' AND "Version" IN (2,3)))
            """));
        w.HasKey(x=>x.Id);w.Property(x=>x.Id).ValueGeneratedNever();
        w.Property(x=>x.Status).HasConversion<string>().HasMaxLength(16);
        w.Property(x=>x.Version).IsConcurrencyToken();
        w.HasIndex(x=>x.ReferenceId).IsUnique();w.HasIndex(x=>x.CaptainId);
        w.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        var a=model.Entity<WithdrawalAudit>();
        a.ToTable("withdrawal_audit","finance",t=>t.HasCheckConstraint("ck_withdrawal_audit",
            "\"Version\" BETWEEN 1 AND 4 AND \"Status\" IN ('Pending','Approved','Processing','Succeeded','Rejected','Failed')"));
        a.HasKey(x=>new{x.WithdrawalId,x.Version});
        a.Property(x=>x.Status).HasConversion<string>().HasMaxLength(16);
        a.HasIndex(x=>x.EvidenceId).IsUnique();
        a.HasOne<CaptainWithdrawal>().WithMany().HasForeignKey(x=>x.WithdrawalId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
