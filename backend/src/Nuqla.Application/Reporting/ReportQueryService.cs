using System.Security.Cryptography;
using System.Text.Json;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

/// <summary>Reads authorized report rows in ascending ID order with an exclusive keyset boundary.
/// Implementations must enforce selection and actor scope in the source query, not after paging.</summary>
public interface IReportRows
{
    Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor, ReportSelection selection,
        Guid? after, int take, CancellationToken ct);
}

public sealed class ReportQueryService(IReportRows rows, IReportScope scope)
{
    public async Task<ReportRowPage> QueryAsync(AuthenticatedActor actor, ReportRequest request,
        string? cursor, int limit, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("adm-01.queryReport", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        ReportSelection selection;
        try
        {
            selection = new(request.Kind, request.From, request.To, request.ZoneId,
                request.CityId, request.CategoryId, request.PaymentMethodId, request.Status);
        }
        catch (ArgumentException) { throw AppFault.Invalid("مرشحات التقرير غير صحيحة"); }

        if (!await scope.AllowsAsync(actor, "queryReport", selection, ct)) throw AppFault.Forbidden();
        var binding = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { actor.Id, actor.SessionId, Selection = selection })));
        Guid? after = null;
        if (cursor is not null)
        {
            if (cursor.Length != 97 || cursor[32] != '.' ||
                !Guid.TryParseExact(cursor[..32], "N", out var key) || key == Guid.Empty ||
                !string.Equals(cursor[33..], binding, StringComparison.Ordinal))
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = key;
        }

        var page = await rows.ReadAsync(actor, selection, after, limit + 1, ct);
        if (page.Count > limit + 1) throw new InvalidOperationException("Report source exceeded requested page size.");
        var previous = after;
        foreach (var row in page)
        {
            if (row.Id == Guid.Empty || (previous is { } p && row.Id.CompareTo(p) <= 0))
                throw new InvalidOperationException("Report source returned an invalid keyset order.");
            if (row.Metrics.Any(m => !double.IsFinite(m.Value)))
                throw new InvalidOperationException("Report source returned a nonfinite metric.");
            previous = row.Id;
        }

        if (!await scope.AllowsAsync(actor, "queryReport", selection, ct)) throw AppFault.Forbidden();
        var items = page.Take(limit).ToArray();
        return new ReportRowPage(items, page.Count > limit ? items[^1].Id.ToString("N") + "." + binding : null);
    }
}
