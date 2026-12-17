using Microsoft.EntityFrameworkCore;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Domain.Payments;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Internal accounting evidence from direct cash attestations.
/// Does not create a CaptainEarning, a payable, a debt, a provider receipt,
/// a payout or a commission settlement. All money is integer YER minor
/// units; a financial operator must independently reconcile actual remittance.</summary>
public sealed class CashReconciliationService(NuqlaDbContext db,TimeProvider clock)
{
    public sealed class Report
    {
        public long ConfirmedTrips {get;set;}
        public long UnconfirmedTrips {get;set;}
        public decimal AttestedGrossMinor {get;set;}
        public decimal RecordedCommissionMinor {get;set;}
        public decimal NetAfterCommissionMinor {get;set;}
        public long InconsistentTrips {get;set;}
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public bool Balanced=>InconsistentTrips==0&&
            AttestedGrossMinor==RecordedCommissionMinor+NetAfterCommissionMinor;
    }

    public async Task<Report> ReadAsync(DateTimeOffset from,DateTimeOffset to,CancellationToken ct)
    {
        if(from>=to||to>clock.GetUtcNow()||to-from>TimeSpan.FromDays(31))
            throw new ArgumentException("Explicit bounded historical cash period required.");
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Cash reconciliation owns a clean transaction.");
        from=from.ToUniversalTime();to=to.ToUniversalTime();
        // Cash confirmation holds payment lock; external payable recording
        // holds payment then finance. No trip locks acquired after these.
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({FinanceService.LockKey},0))",ct);
        return await db.Database.SqlQuery<Report>($"""
            WITH cash AS (
                SELECT t.*,
                    EXISTS(SELECT 1 FROM payments.operations p WHERE p."TripId"=t."Id"
                        AND p."Kind"='Fare' AND p."Status"<>'Failed') AS external_fare,
                    EXISTS(SELECT 1 FROM finance.earnings e WHERE e."TripId"=t."Id") AS external_earning
                FROM trips.trips t
                WHERE t."PaymentMethodId"={InitialCashPolicy.MethodId} AND t."Status"='Completed'
                  AND ((t."CashConfirmedAt">={from} AND t."CashConfirmedAt"<{to})
                       OR (t."CashConfirmedAt" IS NULL AND t."CompletedAt">={from} AND t."CompletedAt"<{to}
                           AND NOT EXISTS(SELECT 1 FROM payments.operations p WHERE p."TripId"=t."Id" AND p."Kind"='Fare' AND p."Status"='Succeeded')))
            )
            SELECT COUNT(*) FILTER (WHERE "CashConfirmedAt" IS NOT NULL) AS "ConfirmedTrips",
                COUNT(*) FILTER (WHERE "CashConfirmedAt" IS NULL) AS "UnconfirmedTrips",
                COALESCE(SUM("FinalFareMinor") FILTER (WHERE "CashConfirmedAt" IS NOT NULL),0)::numeric AS "AttestedGrossMinor",
                COALESCE(SUM("FinalCommissionMinor") FILTER (WHERE "CashConfirmedAt" IS NOT NULL),0)::numeric AS "RecordedCommissionMinor",
                COALESCE(SUM("FinalFareMinor"-"FinalCommissionMinor") FILTER (WHERE "CashConfirmedAt" IS NOT NULL),0)::numeric AS "NetAfterCommissionMinor",
                COUNT(*) FILTER (WHERE external_fare OR external_earning OR "CaptainId" IS NULL
                    OR "FinalFareMinor" IS NULL OR "FinalCommissionMinor" IS NULL OR "FinalFareMinor"<=0
                    OR "FinalCommissionMinor"<0 OR "FinalCommissionMinor">"FinalFareMinor"
                    OR ("CashConfirmedAt" IS NOT NULL AND ("CashConfirmedAt"<"CompletedAt"
                        OR "CashConfirmationKeyHash" IS NULL OR "CashConfirmationRequestVersion" IS NULL))) AS "InconsistentTrips"
            FROM cash
            """).SingleAsync(ct);
    }
}
