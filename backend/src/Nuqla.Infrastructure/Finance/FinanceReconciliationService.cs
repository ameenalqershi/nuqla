using Microsoft.EntityFrameworkCore;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Finance;

/// <summary>Internal read-only reconciliation of confirmed collections,
/// payable balances and withdrawal audit continuity. Not a provider statement,
/// not exposed publicly and never writes repairs or initiates payouts.</summary>
public sealed class FinanceReconciliationService(NuqlaDbContext db)
{
    public sealed class Report
    {
        public decimal GrossMinor { get; set; }
        public decimal CommissionMinor { get; set; }
        public decimal EarnedMinor { get; set; }
        public decimal ReservedMinor { get; set; }
        public decimal PaidMinor { get; set; }
        public decimal FeesMinor { get; set; }
        public decimal AvailableMinor { get; set; }
        public long InvalidEarningCount { get; set; }
        public long InvalidWithdrawalCount { get; set; }
        public long OverdrawnCaptainCount { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public bool Balanced => GrossMinor==CommissionMinor+EarnedMinor &&
            EarnedMinor==ReservedMinor+PaidMinor+FeesMinor+AvailableMinor &&
            InvalidEarningCount==0 && InvalidWithdrawalCount==0 && OverdrawnCaptainCount==0;
    }

    public async Task<Report> ReconcileAsync(CancellationToken ct)
    {
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Reconciliation owns a clean transaction.");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(PaymentService.LockKey,ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({FinanceService.LockKey},0))",ct);
        return await db.Database.SqlQueryRaw<Report>("""
            WITH totals AS (
                SELECT "CaptainId", SUM("GrossMinor")::numeric AS gross,
                    SUM("CommissionMinor")::numeric AS commission, SUM("NetMinor")::numeric AS earned
                FROM finance.earnings GROUP BY "CaptainId"
            ), withdrawals AS (
                SELECT "CaptainId",
                    COALESCE(SUM("AmountMinor") FILTER (WHERE "Status" IN ('Pending','Approved','Processing')),0)::numeric AS reserved,
                    COALESCE(SUM("AmountMinor"-"FeeMinor") FILTER (WHERE "Status"='Succeeded'),0)::numeric AS paid,
                    COALESCE(SUM("FeeMinor") FILTER (WHERE "Status"='Succeeded'),0)::numeric AS fees
                FROM finance.withdrawals GROUP BY "CaptainId"
            ), balances AS (
                SELECT COALESCE(t.gross,0) AS gross,COALESCE(t.commission,0) AS commission,COALESCE(t.earned,0) AS earned,
                    COALESCE(w.reserved,0) AS reserved,COALESCE(w.paid,0) AS paid,COALESCE(w.fees,0) AS fees
                FROM totals t FULL JOIN withdrawals w ON t."CaptainId"=w."CaptainId"
            )
            SELECT COALESCE(SUM(gross),0) AS "GrossMinor",COALESCE(SUM(commission),0) AS "CommissionMinor",
                COALESCE(SUM(earned),0) AS "EarnedMinor",COALESCE(SUM(reserved),0) AS "ReservedMinor",
                COALESCE(SUM(paid),0) AS "PaidMinor",COALESCE(SUM(fees),0) AS "FeesMinor",
                COALESCE(SUM(earned-reserved-paid-fees),0) AS "AvailableMinor",
                COUNT(*) FILTER (WHERE earned<reserved+paid+fees) AS "OverdrawnCaptainCount",
                (SELECT COUNT(*) FROM finance.earnings e
                    JOIN payments.operations p ON p."Id"=e."PaymentId"
                    JOIN trips.trips t ON t."Id"=e."TripId"
                    WHERE p."Kind"<>'Fare' OR p."Status"<>'Succeeded' OR p."TripId"<>t."Id"
                    OR p."RiderId"<>t."RiderId" OR p."AmountMinor"<>e."GrossMinor"-LEAST(t."DiscountMinor",e."GrossMinor")
                    OR t."Status"<>'Completed' OR t."CaptainId" IS DISTINCT FROM e."CaptainId"
                    OR t."FinalFareMinor" IS DISTINCT FROM e."GrossMinor"
                    OR t."FinalCommissionMinor" IS DISTINCT FROM e."CommissionMinor"
                    OR NOT EXISTS (SELECT 1 FROM payments.event_receipts r WHERE r."OperationId"=p."Id"
                        AND r."ProviderId"=p."ProviderId" AND r."Result"='Succeeded')
                    OR EXISTS (SELECT 1 FROM payments.operations r WHERE r."ParentId"=p."Id" AND r."Status"<>'Failed')
                ) AS "InvalidEarningCount",
                (SELECT COUNT(*) FROM finance.withdrawals w WHERE
                    (SELECT COUNT(*) FROM finance.withdrawal_audit a WHERE a."WithdrawalId"=w."Id")<>w."Version"
                    OR NOT EXISTS (SELECT 1 FROM finance.withdrawal_audit a WHERE a."WithdrawalId"=w."Id"
                        AND a."Version"=w."Version" AND a."Status"=w."Status")
                    OR NOT EXISTS (SELECT 1 FROM finance.withdrawal_audit a WHERE a."WithdrawalId"=w."Id"
                        AND a."Version"=1 AND a."Status"='Pending' AND a."ActorId"=w."CaptainId")
                    OR EXISTS (SELECT 1 FROM finance.withdrawal_audit a WHERE a."WithdrawalId"=w."Id"
                        AND a."Version">1 AND (a."ActorId"=w."CaptainId" OR a."Version">w."Version"))
                ) AS "InvalidWithdrawalCount"
            FROM balances
            """).SingleAsync(ct);
    }
}
