namespace Nuqla.Domain.Reporting;

// All values come from an authoritative, consistent, scoped projection.
// No quote, inferred GPS presence or unqualified support counter belongs here.
public sealed record RevenueFacts(string Currency, long GrossMinor, long CommissionMinor,
    long CaptainPayableMinor, long RefundMinor, long CashCollectedMinor, long ElectronicCollectedMinor);
public sealed record PaymentFacts(string Currency, int Attempts, int Succeeded, int Pending,
    int Failed, long RefundMinor, int ReconciliationMismatches);
public sealed record CaptainFacts(int Active, long AcceptanceBasisPointsSum, int AcceptanceObserved,
    long CancellationBasisPointsSum, int CancellationObserved, decimal RatingSum, int RatingObserved,
    long OnlineSecondsSum, int OnlineObserved);
public sealed record RiderFacts(int Active, int New, int PriorCohort, int Retained, long CompletedTrips,
    int Complaints);

public static class OperationalMetrics
{
    public static (int Electronic, int Cash) Revenue(RevenueFacts f)
    {
        Currency(f.Currency);
        // The commission is what the company keeps after coupon discounts, so it can be negative,
        // but then the captains' share must explain it.
        if (f.GrossMinor < 0 || f.CaptainPayableMinor < 0 ||
            f.CommissionMinor < 0 && f.CommissionMinor != f.GrossMinor - f.CaptainPayableMinor ||
            f.RefundMinor < 0 || f.CashCollectedMinor < 0 || f.ElectronicCollectedMinor < 0)
            throw new InvalidOperationException("Invalid revenue facts.");
        // Shares are by actual collected amount, not trip count or quoted fare.
        var collected = (decimal)f.CashCollectedMinor + f.ElectronicCollectedMinor;
        var cash = Rate(f.CashCollectedMinor, collected);
        return (collected == 0 ? 0 : 10000 - cash, cash);
    }

    public static int Payments(PaymentFacts f)
    {
        Currency(f.Currency);
        if (f.Attempts < 0 || f.Succeeded < 0 || f.Pending < 0 || f.Failed < 0 ||
            (long)f.Succeeded + f.Pending + f.Failed > f.Attempts ||
            f.RefundMinor < 0 || f.ReconciliationMismatches < 0)
            throw new InvalidOperationException("Invalid payment facts.");
        // Includes all actual attempts; refunded/other terminal attempts remain in denominator.
        return Rate(f.Succeeded, f.Attempts);
    }

    public static (int Acceptance, int Cancellation, double Rating, double OnlineMinutes) Captains(CaptainFacts f)
    {
        if (f.Active < 0 || f.AcceptanceObserved < 0 || f.CancellationObserved < 0 ||
            f.RatingObserved < 0 || f.OnlineObserved < 0 || f.AcceptanceBasisPointsSum < 0 ||
            f.CancellationBasisPointsSum < 0 || f.RatingSum < 0 || f.OnlineSecondsSum < 0 ||
            f.AcceptanceObserved > f.Active || f.CancellationObserved > f.Active ||
            f.RatingObserved > f.Active || f.OnlineObserved > f.Active ||
            f.AcceptanceBasisPointsSum > 10000L * f.AcceptanceObserved ||
            f.CancellationBasisPointsSum > 10000L * f.CancellationObserved ||
            // A person gives one to five stars, so the mean of a rated captain is never below one.
            f.RatingSum < f.RatingObserved || f.RatingSum > 5m * f.RatingObserved || (f.OnlineObserved == 0 && f.OnlineSecondsSum != 0))
            throw new InvalidOperationException("Invalid captain facts.");
        // Per-captain rates are averaged only over observed captains.
        // Online duration is sourced from approved durable duty records, not GPS.
        return (RoundedMean(f.AcceptanceBasisPointsSum, f.AcceptanceObserved),
            RoundedMean(f.CancellationBasisPointsSum, f.CancellationObserved),
            Mean(f.RatingSum, f.RatingObserved), Mean(f.OnlineSecondsSum / 60m, f.OnlineObserved));
    }

    public static (int Retention, double AverageTrips) Riders(RiderFacts f)
    {
        if (f.Active < 0 || f.New < 0 || f.PriorCohort < 0 || f.Retained < 0 ||
            f.Retained > f.PriorCohort || f.Retained > f.Active || f.CompletedTrips < 0 ||
            (f.Active == 0 && f.CompletedTrips != 0) || f.Complaints < 0)
            throw new InvalidOperationException("Invalid rider facts.");
        // Retention: active members of the prior equal-duration cohort who returned.
        return (Rate(f.Retained, f.PriorCohort), Mean(f.CompletedTrips, f.Active));
    }

    private static void Currency(string currency)
    {
        if (currency is null || currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            throw new InvalidOperationException("Explicit currency required.");
    }
    private static int Rate(decimal count, decimal total) =>
        total == 0 ? 0 : (int)decimal.Round(count * 10000m / total, 0, MidpointRounding.AwayFromZero);
    private static int RoundedMean(long sum, int count) =>
        count == 0 ? 0 : (int)decimal.Round((decimal)sum / count, 0, MidpointRounding.AwayFromZero);
    private static double Mean(decimal sum, int count) => count == 0 ? 0 : (double)(sum / count);
}
