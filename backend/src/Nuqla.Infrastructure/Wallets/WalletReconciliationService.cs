using Microsoft.EntityFrameworkCore;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Wallets;

/// <summary>Independent internal journal reconciliation. This checks accounting
/// conservation and outstanding holds, not external provider bank statements.
/// No public registration and no adjustment or repair writes.</summary>
public sealed class WalletReconciliationService(NuqlaDbContext db)
{
    public sealed class Report
    {
        public long PostingCount { get; set; }
        /// <summary>Everything that entered the wallets from outside, less everything that left.</summary>
        public decimal FundingMinor { get; set; }
        public decimal AvailableMinor { get; set; }
        public decimal HeldMinor { get; set; }
        public decimal UnreleasedHoldMinor { get; set; }
        public long InvalidBucketCount { get; set; }
        public long InvalidReleaseCount { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public bool Balanced => InvalidBucketCount==0 && InvalidReleaseCount==0 &&
            AvailableMinor+HeldMinor==FundingMinor && HeldMinor==UnreleasedHoldMinor;
    }

    public async Task<Report> ReconcileAsync(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Reconciliation requires a clean owned transaction.");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(WalletLedgerService.LockKey,ct);
        // Numeric aggregates preserve exact minor units even after gross
        // lifetime turnover exceeds Int64. Reconcile from both ledger legs.
        return await db.Database.SqlQueryRaw<Report>("""
            WITH legs AS (
                SELECT "ToOwnerId" AS owner, "ToBucket" AS bucket, "AmountMinor"::numeric AS delta
                FROM wallet.postings WHERE "ToOwnerId" IS NOT NULL
                UNION ALL
                SELECT "FromOwnerId", "FromBucket", -("AmountMinor"::numeric)
                FROM wallet.postings WHERE "FromOwnerId" IS NOT NULL
            ), balances AS (
                SELECT owner,bucket,SUM(delta) AS total FROM legs GROUP BY owner,bucket
            )
            SELECT
                (SELECT COUNT(*) FROM wallet.postings) AS "PostingCount",
                COALESCE((SELECT SUM(CASE WHEN "ToOwnerId" IS NULL THEN -("AmountMinor"::numeric) ELSE "AmountMinor" END)
                    FROM wallet.postings WHERE "FromOwnerId" IS NULL OR "ToOwnerId" IS NULL),0)::numeric AS "FundingMinor",
                COALESCE((SELECT SUM(total) FROM balances WHERE bucket='Available'),0)::numeric AS "AvailableMinor",
                COALESCE((SELECT SUM(total) FROM balances WHERE bucket='Held'),0)::numeric AS "HeldMinor",
                COALESCE((SELECT SUM(h."AmountMinor") FROM wallet.postings h WHERE h."Kind"='Hold' AND NOT EXISTS
                    (SELECT 1 FROM wallet.postings r WHERE r."Kind" IN ('Release','Payout') AND r."ReferenceId"=h."ReferenceId")),0)::numeric AS "UnreleasedHoldMinor",
                (SELECT COUNT(*) FROM balances WHERE total<0 OR total>9223372036854775807
                    OR bucket NOT IN ('Available','Held')) AS "InvalidBucketCount",
                (SELECT COUNT(*) FROM wallet.postings r WHERE r."Kind" IN ('Release','Payout') AND NOT EXISTS
                    (SELECT 1 FROM wallet.postings h WHERE h."Kind"='Hold' AND h."ReferenceId"=r."ReferenceId"
                        AND h."FromOwnerId"=r."FromOwnerId" AND h."AmountMinor"=r."AmountMinor")) AS "InvalidReleaseCount"
            """).SingleAsync(ct);
    }
}
