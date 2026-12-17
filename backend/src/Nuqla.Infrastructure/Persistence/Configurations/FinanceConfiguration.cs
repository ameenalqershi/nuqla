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
        var d=model.Entity<CashSettlementDraft>();
        d.ToTable("cash_settlement_drafts","finance",t=>t.HasCheckConstraint("ck_cash_settlement_draft","""
            "PolicyVersion">0 AND "PeriodFrom"<"PeriodTo" AND "PeriodTo"<="CreatedAt"
            AND "GrossMinor">0 AND "CommissionMinor" BETWEEN 0 AND "GrossMinor"
            AND "NetMinor"="GrossMinor"-"CommissionMinor" AND "TripCount" BETWEEN 1 AND 10000
            AND "DiscountMinor" BETWEEN 0 AND "GrossMinor" AND "BonusMinor">=0
            """));
        d.Ignore(x=>x.DueMinor);d.HasKey(x=>x.Id);d.Property(x=>x.Id).ValueGeneratedNever();
        d.HasAlternateKey(x=>new{x.Id,x.CaptainId});
        d.HasIndex(x=>new{x.CaptainId,x.PeriodFrom,x.PeriodTo}).IsUnique();
        d.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        var l=model.Entity<CashSettlementLine>();
        l.ToTable("cash_settlement_lines","finance",t=>t.HasCheckConstraint("ck_cash_settlement_line",
            """ "GrossMinor">0 AND "CommissionMinor" BETWEEN 0 AND "GrossMinor" AND "DiscountMinor" BETWEEN 0 AND "GrossMinor" """));
        l.HasKey(x=>x.TripId);l.Property(x=>x.TripId).ValueGeneratedNever();
        l.HasOne<TripLifecycle>().WithOne().HasForeignKey<CashSettlementLine>(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        l.HasOne<CashSettlementDraft>().WithMany().HasForeignKey(x=>new{x.SettlementId,x.CaptainId})
            .HasPrincipalKey(x=>new{x.Id,x.CaptainId}).OnDelete(DeleteBehavior.Restrict);
        var proposal=model.Entity<CashSettlementApproval>();
        proposal.ToTable("cash_settlement_approvals","finance",t=>t.HasCheckConstraint("ck_cash_settlement_approval","""
            "ResourceVersion"=1 AND "PolicyVersion">0 AND "CommissionMinor">=0
            AND "CreatedAt"<"ExpiresAt" AND "ExpiresAt"-"CreatedAt"<=interval '7 days'
            AND "CommandDigest" ~ '^[0-9a-f]{64}$' AND "RequestKeyHash" ~ '^[0-9a-f]{64}$'
            """));
        proposal.HasKey(x=>x.Id);proposal.Property(x=>x.Id).ValueGeneratedNever();
        proposal.Property(x=>x.CommandDigest).HasMaxLength(64);proposal.Property(x=>x.RequestKeyHash).HasMaxLength(64);
        proposal.HasAlternateKey(x=>new{x.Id,x.SettlementId});
        proposal.HasIndex(x=>new{x.RequesterId,x.RequestKeyHash}).IsUnique();
        proposal.HasIndex(x=>x.SettlementId);
        proposal.HasOne<CashSettlementDraft>().WithMany().HasForeignKey(x=>x.SettlementId).OnDelete(DeleteBehavior.Restrict);
        proposal.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        var decision=model.Entity<CashSettlementApprovalDecision>();
        decision.ToTable("cash_settlement_approval_decisions","finance",t=>t.HasCheckConstraint("ck_cash_settlement_decision",
            """ "CommandDigest" ~ '^[0-9a-f]{64}$' AND "DecisionKeyHash" ~ '^[0-9a-f]{64}$' """));
        decision.HasKey(x=>x.ApprovalId);decision.Property(x=>x.ApprovalId).ValueGeneratedNever();
        decision.Property(x=>x.CommandDigest).HasMaxLength(64);decision.Property(x=>x.DecisionKeyHash).HasMaxLength(64);
        decision.HasIndex(x=>new{x.ReviewerId,x.DecisionKeyHash}).IsUnique();
        decision.HasIndex(x=>x.SettlementId).IsUnique().HasFilter(""" "Approved" """);
        decision.HasOne<CashSettlementApproval>().WithMany().HasForeignKey(x=>new{x.ApprovalId,x.SettlementId})
            .HasPrincipalKey(x=>new{x.Id,x.SettlementId}).OnDelete(DeleteBehavior.Restrict);
        decision.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        var remittance=model.Entity<CashRemittance>();
        remittance.ToTable("cash_remittances","finance",t=>t.HasCheckConstraint("ck_cash_remittance",
            """ "Method" IN ('transfer','wallet','office') AND length("Reference") BETWEEN 3 AND 60 AND "RecordedBy"<>"CaptainId" """));
        remittance.HasKey(x=>x.SettlementId);remittance.Property(x=>x.SettlementId).ValueGeneratedNever();
        remittance.Property(x=>x.Method).HasMaxLength(10);remittance.Property(x=>x.Reference).HasMaxLength(60);
        remittance.HasIndex(x=>new{x.Method,x.Reference});
        remittance.HasOne<CashSettlementDraft>().WithOne().HasForeignKey<CashRemittance>(x=>new{x.SettlementId,x.CaptainId})
            .HasPrincipalKey<CashSettlementDraft>(x=>new{x.Id,x.CaptainId}).OnDelete(DeleteBehavior.Restrict);
        remittance.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.RecordedBy).OnDelete(DeleteBehavior.Restrict);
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
