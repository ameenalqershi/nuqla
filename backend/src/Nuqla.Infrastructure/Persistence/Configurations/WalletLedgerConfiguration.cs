using Microsoft.EntityFrameworkCore;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Wallets;

namespace Nuqla.Infrastructure.Persistence.Configurations;

public static class WalletLedgerConfiguration
{
    public static void Apply(ModelBuilder model)
    {
        var b = model.Entity<WalletPosting>();
        b.ToTable("postings","wallet", t =>
        {
            t.HasCheckConstraint("ck_wallet_amount", """
                "AmountMinor" > 0 AND "ReferenceId" <> '00000000-0000-0000-0000-000000000000'::uuid
                AND "EvidenceId" <> '00000000-0000-0000-0000-000000000000'::uuid
                """);
            t.HasCheckConstraint("ck_wallet_legs", """
                ("Kind" IN ('Funding','Earning','Refund') AND "FromOwnerId" IS NULL AND "ToOwnerId" IS NOT NULL AND "FromBucket" = 'Clearing' AND "ToBucket" = 'Available')
                OR ("Kind" = 'Payment' AND "FromOwnerId" IS NOT NULL AND "ToOwnerId" IS NULL AND "FromBucket" = 'Available' AND "ToBucket" = 'Clearing')
                OR ("Kind" = 'Payout' AND "FromOwnerId" IS NOT NULL AND "ToOwnerId" IS NULL AND "FromBucket" = 'Held' AND "ToBucket" = 'Clearing')
                OR ("Kind" = 'Transfer' AND "FromOwnerId" IS NOT NULL AND "ToOwnerId" IS NOT NULL AND "FromOwnerId" <> "ToOwnerId"
                    AND "FromBucket" = 'Available' AND "ToBucket" = 'Available')
                OR ("Kind" = 'Hold' AND "FromOwnerId" IS NOT NULL AND "ToOwnerId" IS NOT NULL AND "FromOwnerId" = "ToOwnerId"
                    AND "FromBucket" = 'Available' AND "ToBucket" = 'Held')
                OR ("Kind" = 'Release' AND "FromOwnerId" IS NOT NULL AND "ToOwnerId" IS NOT NULL AND "FromOwnerId" = "ToOwnerId"
                    AND "FromBucket" = 'Held' AND "ToBucket" = 'Available')
                """);
        });
        b.HasKey(x=>x.Id);
        b.Property(x=>x.Id).ValueGeneratedNever();
        b.Property(x=>x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x=>x.FromBucket).HasConversion<string>().HasMaxLength(16);
        b.Property(x=>x.ToBucket).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x=>new {x.Kind,x.ReferenceId}).IsUnique();
        b.HasIndex(x=>x.EvidenceId).IsUnique();
        b.HasIndex(x=>new {x.FromOwnerId,x.FromBucket});
        b.HasIndex(x=>new {x.ToOwnerId,x.ToBucket});
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.FromOwnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x=>x.ToOwnerId).OnDelete(DeleteBehavior.Restrict);
    }
}
