using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;

namespace Nuqla.Infrastructure.Persistence.Configurations;

internal static class ElectronicMoneyConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var topUp = model.Entity<TopUp>();
        topUp.ToTable("top_ups", "payments", t => t.HasCheckConstraint("ck_top_up", """
            "AmountMinor" > 0 AND "UpdatedAt" >= "CreatedAt" AND (("Status" = 'Quoted' AND "Version" = 1) OR ("Status" = 'Pending' AND "Version" = 2)
            OR ("Status" IN ('Succeeded','Failed') AND "Version" = 3)) AND ("FailureCode" IS NOT NULL) = ("Status" = 'Failed')
            """));
        topUp.HasKey(x => x.Id); topUp.Property(x => x.Id).ValueGeneratedNever();
        topUp.Property(x => x.Status).HasConversion<string>().HasMaxLength(16); topUp.Property(x => x.FailureCode).HasMaxLength(60);
        topUp.Property(x => x.Version).IsConcurrencyToken();
        topUp.HasIndex(x => new { x.RiderId, x.CreatedAt }); topUp.HasIndex(x => x.UpdatedAt).HasFilter("\"Status\" = 'Pending'").HasDatabaseName("IX_top_ups_pending");
        topUp.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);

        var transfer = model.Entity<WalletTransfer>();
        transfer.ToTable("transfers", "wallet", t => t.HasCheckConstraint("ck_wallet_transfer", "\"AmountMinor\" > 0 AND \"SenderId\" <> \"RecipientId\""));
        transfer.HasKey(x => x.Id); transfer.Property(x => x.Id).ValueGeneratedNever(); transfer.Property(x => x.Notes).HasMaxLength(200);
        transfer.HasIndex(x => new { x.SenderId, x.CreatedAt });
        transfer.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);

        var missed = model.Entity<MissedRecipient>();
        missed.ToTable("missed_recipients", "wallet"); missed.HasKey(x => x.Id); missed.Property(x => x.Id).ValueGeneratedNever();
        missed.HasIndex(x => new { x.SenderId, x.At });
        missed.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Cascade);

        var refund = model.Entity<RefundRequest>();
        refund.ToTable("refund_requests", "payments", t => t.HasCheckConstraint("ck_refund_request", """
            "AmountMinor" > 0 AND "UpdatedAt" >= "CreatedAt" AND ("DecidedBy" IS NULL) = ("Status" = 'Pending') AND "DecidedBy" IS DISTINCT FROM "RequestedBy"
            """));
        refund.HasKey(x => x.Id); refund.Property(x => x.Id).ValueGeneratedNever();
        refund.Property(x => x.Status).HasConversion<string>().HasMaxLength(16); refund.Property(x => x.ReasonCode).HasMaxLength(60); refund.Property(x => x.Version).IsConcurrencyToken();
        refund.HasIndex(x => x.PaymentId); refund.HasIndex(x => x.CreatedAt);
        refund.HasOne<PaymentOperation>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        refund.HasOne<TripLifecycle>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        refund.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.RiderId).OnDelete(DeleteBehavior.Restrict);
        refund.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.RequestedBy).OnDelete(DeleteBehavior.Restrict);
        refund.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.Restrict);

        var account = model.Entity<PayoutAccount>();
        account.ToTable("payout_accounts", "payments"); account.HasKey(x => x.Id); account.Property(x => x.Id).ValueGeneratedNever(); account.Ignore(x => x.Masked);
        account.Property(x => x.Phone).HasMaxLength(13); account.Property(x => x.Version).IsConcurrencyToken();
        account.HasIndex(x => new { x.CaptainId, x.ProviderId, x.Phone }).IsUnique().HasFilter("\"Phone\" <> ''");
        account.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Restrict);

        var payout = model.Entity<PayoutRequest>();
        payout.ToTable("payouts", "payments", t => t.HasCheckConstraint("ck_payout", """
            "AmountMinor" > 0 AND "UpdatedAt" >= "CreatedAt" AND ("DecidedBy" IS NULL) = ("Status" = 'Pending') AND "DecidedBy" IS DISTINCT FROM "CaptainId"
            AND ("ReasonCode" IS NOT NULL) = ("Status" IN ('Rejected','Failed'))
            """));
        payout.HasKey(x => x.Id); payout.Property(x => x.Id).ValueGeneratedNever();
        payout.Property(x => x.Status).HasConversion<string>().HasMaxLength(16); payout.Property(x => x.ReasonCode).HasMaxLength(60);
        payout.Property(x => x.MaskedAccount).HasMaxLength(20); payout.Property(x => x.Version).IsConcurrencyToken();
        payout.HasIndex(x => x.CaptainId).IsUnique().HasFilter("\"Status\" IN ('Pending','Processing')").HasDatabaseName("IX_payouts_open");
        payout.HasIndex(x => new { x.CaptainId, x.CreatedAt });
        payout.HasOne<PayoutAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        payout.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.CaptainId).OnDelete(DeleteBehavior.Restrict);
        payout.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.Restrict);

        var record = model.Entity<ProviderRecord>();
        record.ToTable("provider_records", "payments", t => t.HasCheckConstraint("ck_provider_record", """
            "InternalMinor" > 0 AND "ProviderMinor" >= 0 AND ("ApprovedBy" IS NULL) = ("ApprovedAt" IS NULL) AND ("ApprovedAt" IS NULL OR "InternalMinor" = "ProviderMinor")
            """));
        record.HasKey(x => x.OperationId); record.Property(x => x.OperationId).ValueGeneratedNever(); record.Ignore(x => x.Matched);
        record.Property(x => x.Reference).HasMaxLength(100); record.Property(x => x.Version).IsConcurrencyToken();
        record.HasIndex(x => new { x.ProviderId, x.Reference }).IsUnique(); record.HasIndex(x => x.RecordedAt);
        record.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict);

        var onOff = model.Entity<ProviderSwitch>();
        onOff.ToTable("provider_switches", "payments"); onOff.HasKey(x => x.ProviderId); onOff.Property(x => x.ProviderId).ValueGeneratedNever(); onOff.Property(x => x.Version).IsConcurrencyToken();

        var tip = model.Entity<AutoTip>();
        tip.ToTable("auto_tips", "payments", t => t.HasCheckConstraint("ck_auto_tip", $"\"BasisPoints\" IN ({string.Join(',', AutoTip.Choices)})"));
        tip.HasKey(x => x.RiderId); tip.Property(x => x.RiderId).ValueGeneratedNever();
        tip.HasOne<UserAccount>().WithOne().HasForeignKey<AutoTip>(x => x.RiderId).OnDelete(DeleteBehavior.Cascade);
    }
}
