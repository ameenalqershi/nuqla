using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

public sealed record TripReportData(IReadOnlyList<TripReportFact> Facts, string Currency, OperationalReportFence Fence);

/// <summary>Supplies a consistent, actor-scoped projection from authoritative trip and finance data.
/// Must not use fare quotes in place of final fares, or invent a currency.</summary>
public interface ITripReportSource
{
    Task<TripReportData?> ReadAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct);
    // Recheck the original finance and trip evidence and complete authorized cohort.
    Task<bool> IsTripSnapshotCurrentAsync(AuthenticatedActor actor, OperationalReportFence fence, CancellationToken ct);
}

public sealed class TripReportService(ITripReportSource source, IReportScope scope)
{
    public async Task<TripReportSummary> GetAsync(AuthenticatedActor actor, ReportFilter filter, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("adm-01.getTripReport", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        ReportSelection selection;
        try
        {
            selection = new("trips", filter.From, filter.To, cityId: filter.CityId,
                categoryId: filter.CategoryId, paymentMethodId: filter.PaymentMethodId, status: filter.Status);
        }
        catch (ArgumentException) { throw AppFault.Invalid("مرشحات التقرير غير صحيحة"); }

        if (!await scope.AllowsAsync(actor, "getTripReport", selection, ct)) throw AppFault.Forbidden();
        var data = await source.ReadAsync(actor, selection, ct) ?? throw Unavailable();
        var fence = data.Fence?.Validate(actor, "getTripReport", selection) ?? throw Unavailable();
        // The source must return the exact authorized cohort, not a broader
        // collection that the application silently filters after reading.
        if (data.Facts is null || data.Facts.Any(f => f is null || !selection.Includes(f.BookedAt) ||
            (selection.CityId.HasValue && f.CityId != selection.CityId) ||
            (selection.ZoneId.HasValue && f.ZoneId != selection.ZoneId) ||
            (selection.CategoryId.HasValue && f.CategoryId != selection.CategoryId) ||
            (selection.PaymentMethodId.HasValue && f.PaymentMethodId != selection.PaymentMethodId) ||
            (selection.Status is not null && f.Status != selection.Status))) throw Unavailable();
        TripMetrics m;
        try { m = TripMetricCalculator.Calculate(selection, data.Facts, data.Currency); }
        catch (ArgumentException) { throw Unavailable(); }
        catch (InvalidOperationException) { throw Unavailable(); }
        if (!await scope.AllowsAsync(actor, "getTripReport", selection, ct)) throw AppFault.Forbidden();
        if (!await source.IsTripSnapshotCurrentAsync(actor, fence, ct)) throw Unavailable();
        return new(m.Total, m.Completed, m.CompletedBasisPoints, m.Cancelled, m.CancelledBasisPoints,
            m.AveragePickupSeconds, new Money(m.AverageFareMinor, m.Currency), m.TopCityName);
    }

    private static AppFault Unavailable() => new(503, "report_source_unavailable", "مصدر بيانات الرحلات غير جاهز");
}
