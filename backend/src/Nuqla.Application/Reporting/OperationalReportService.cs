using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

/// <summary>Adapters must provide complete authorized snapshots for the exact selection,
/// including a valid empty snapshot. Null means unavailable, not zero.
/// Monetary totals are actual FIN ledger facts in one explicit currency, never quotes.
/// Captain data uses durable duty and dispatch facts. Rider cohort and complaints require
/// approved TRP/ID-02/ENG read authority; assigned-only support counts are not global counts.
/// Definitions in OperationalMetrics are proposed until policy acceptance.</summary>
public interface IOperationalReportSource
{
    Task<OperationalReportSnapshot<RevenueFacts>?> RevenueAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct);
    Task<OperationalReportSnapshot<PaymentFacts>?> PaymentsAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct);
    Task<OperationalReportSnapshot<CaptainFacts>?> CaptainsAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct);
    Task<OperationalReportSnapshot<RiderFacts>?> RidersAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct);
    // Revalidate all exact source evidence and current resource/session authority.
    Task<bool> IsOperationalSnapshotCurrentAsync(AuthenticatedActor actor, OperationalReportFence fence, CancellationToken ct);
}

public sealed class OperationalReportService(IOperationalReportSource source, IReportScope scope)
{
    public async Task<RevenueReportSummary> RevenueAsync(AuthenticatedActor actor, ReportFilter filter, CancellationToken ct)
    {
        var selection = await SelectAsync(actor, "getRevenueReport", "revenue", filter, ct);
        var snapshot = await source.RevenueAsync(actor, selection, ct) ?? throw Unavailable();
        var f = snapshot.Facts ?? throw Unavailable();
        var fence = snapshot.Fence?.Validate(actor, "getRevenueReport", selection) ?? throw Unavailable();
        var shares = OperationalMetrics.Revenue(f);
        await RecheckAsync(actor, "getRevenueReport", selection, ct);
        if (!await source.IsOperationalSnapshotCurrentAsync(actor, fence, ct)) throw Unavailable();
        return new(new(f.GrossMinor, f.Currency), new(f.CommissionMinor, f.Currency),
            new(f.CaptainPayableMinor, f.Currency), shares.Electronic, shares.Cash, new(f.RefundMinor, f.Currency));
    }

    public async Task<PaymentReportSummary> PaymentsAsync(AuthenticatedActor actor, ReportFilter filter, CancellationToken ct)
    {
        var selection = await SelectAsync(actor, "getPaymentReport", "payments", filter, ct);
        var snapshot = await source.PaymentsAsync(actor, selection, ct) ?? throw Unavailable();
        var f = snapshot.Facts ?? throw Unavailable();
        var fence = snapshot.Fence?.Validate(actor, "getPaymentReport", selection) ?? throw Unavailable();
        var rate = OperationalMetrics.Payments(f);
        await RecheckAsync(actor, "getPaymentReport", selection, ct);
        if (!await source.IsOperationalSnapshotCurrentAsync(actor, fence, ct)) throw Unavailable();
        return new(rate, f.Pending, f.Failed, new(f.RefundMinor, f.Currency), f.ReconciliationMismatches);
    }

    public async Task<CaptainReportSummary> CaptainsAsync(AuthenticatedActor actor, ReportFilter filter, CancellationToken ct)
    {
        var selection = await SelectAsync(actor, "getCaptainReport", "captains", filter, ct);
        var snapshot = await source.CaptainsAsync(actor, selection, ct) ?? throw Unavailable();
        var f = snapshot.Facts ?? throw Unavailable();
        var fence = snapshot.Fence?.Validate(actor, "getCaptainReport", selection) ?? throw Unavailable();
        var m = OperationalMetrics.Captains(f);
        await RecheckAsync(actor, "getCaptainReport", selection, ct);
        if (!await source.IsOperationalSnapshotCurrentAsync(actor, fence, ct)) throw Unavailable();
        return new(f.Active, m.Acceptance, m.Cancellation, m.Rating, m.OnlineMinutes);
    }

    public async Task<RiderReportSummary> RidersAsync(AuthenticatedActor actor, ReportFilter filter, CancellationToken ct)
    {
        var selection = await SelectAsync(actor, "getRiderReport", "riders", filter, ct);
        var snapshot = await source.RidersAsync(actor, selection, ct) ?? throw Unavailable();
        var f = snapshot.Facts ?? throw Unavailable();
        var fence = snapshot.Fence?.Validate(actor, "getRiderReport", selection) ?? throw Unavailable();
        var m = OperationalMetrics.Riders(f);
        await RecheckAsync(actor, "getRiderReport", selection, ct);
        if (!await source.IsOperationalSnapshotCurrentAsync(actor, fence, ct)) throw Unavailable();
        return new(f.Active, f.New, m.Retention, m.AverageTrips, f.Complaints);
    }

    private async Task<ReportSelection> SelectAsync(AuthenticatedActor actor, string operation, string kind,
        ReportFilter filter, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("adm-01." + operation, StringComparer.Ordinal))
            throw AppFault.Forbidden();
        ReportSelection selection;
        try
        {
            selection = new(kind, filter.From, filter.To, cityId: filter.CityId,
                categoryId: filter.CategoryId, paymentMethodId: filter.PaymentMethodId, status: filter.Status);
        }
        catch (ArgumentException) { throw AppFault.Invalid("مرشحات التقرير غير صحيحة"); }
        await RecheckAsync(actor, operation, selection, ct);
        return selection;
    }

    private async Task RecheckAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct)
    {
        if (!await scope.AllowsAsync(actor, operation, selection, ct)) throw AppFault.Forbidden();
    }

    private static AppFault Unavailable() => new(503, "report_source_unavailable", "مصدر التقرير غير جاهز");
}
