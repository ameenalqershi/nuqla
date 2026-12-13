using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

public sealed record TripReportData(IReadOnlyList<TripReportFact> Facts, string Currency);

/// <summary>Supplies a consistent, actor-scoped projection from authoritative trip and finance data.
/// Must not use fare quotes in place of final fares, or invent a currency.</summary>
public interface ITripReportSource
{
    Task<TripReportData> ReadAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct);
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
        var data = await source.ReadAsync(actor, selection, ct);
        var m = TripMetricCalculator.Calculate(selection, data.Facts, data.Currency);
        if (!await scope.AllowsAsync(actor, "getTripReport", selection, ct)) throw AppFault.Forbidden();
        return new(m.Total, m.Completed, m.CompletedBasisPoints, m.Cancelled, m.CancelledBasisPoints,
            m.AveragePickupSeconds, new Money(m.AverageFareMinor, m.Currency), m.TopCityName);
    }
}
