using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;

namespace Nuqla.Infrastructure.Persistence.Configurations;

public static class PaymentConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var b=model.Entity<PaymentOperation>();
        b.ToTable("operations","payments",t=>
        {
            t.HasCheckConstraint("ck_payment_shape","""
                "AmountMinor" > 0 AND "Version" > 0 AND "UpdatedAt" >= "CreatedAt"
                AND "ProviderId" <> '00000000-0000-0000-0000-000000000000'::uuid
                AND "ReferenceId" <> '00000000-0000-0000-0000-000000000000'::uuid
                AND "EvidenceId" <> '00000000-0000-0000-0000-000000000000'::uuid
                AND (("Kind" = 'Refund' AND "ParentId" IS NOT NULL AND "ParentId" <> "Id")
                  OR ("Kind" IN ('Fare','Tip') AND "ParentId" IS NULL))
                AND (("Status" = 'Pending' AND "Version" = 1)
                  OR ("Status" IN ('Succeeded','Failed') AND "Version" = 2))
                """);
        });
        b.HasKey(x=>x.Id);
        b.Property(x=>x.Id).ValueGeneratedNever();
        b.Property(x=>x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x=>x.Status).HasConversion<string>().HasMaxLength(16);
        b.Property(x=>x.Version).IsConcurrencyToken();
        b.HasIndex(x=>new{x.Kind,x.ReferenceId}).IsUnique();
        b.HasIndex(x=>x.EvidenceId).IsUnique();
        // Failed charge attempts are preserved but may be retried only with a new approved reference.
        b.HasIndex(x=>new{x.TripId,x.Kind}).IsUnique()
            .HasFilter("\"Kind\" IN ('Fare','Tip') AND \"Status\" <> 'Failed'");
        b.HasIndex(x=>x.ParentId);
        b.HasOne<PaymentOperation>().WithMany().HasForeignKey(x=>x.ParentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TripLifecycle>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.RiderId).OnDelete(DeleteBehavior.Restrict);
        var e=model.Entity<PaymentEventReceipt>();
        e.ToTable("event_receipts","payments",t=>t.HasCheckConstraint("ck_payment_event",
            "\"BodyHash\" ~ '^[0-9a-f]{64}$' AND \"Result\" IN ('Succeeded','Failed')"));
        e.HasKey(x=>new{x.ProviderId,x.EventId});
        e.Property(x=>x.BodyHash).HasMaxLength(64);
        e.Property(x=>x.Result).HasConversion<string>().HasMaxLength(16);
        e.HasIndex(x=>x.OperationId).IsUnique();
        e.HasOne<PaymentOperation>().WithMany().HasForeignKey(x=>x.OperationId).OnDelete(DeleteBehavior.Restrict);
    }
}
