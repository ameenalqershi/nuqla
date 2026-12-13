using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Reporting;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Use the same scoped context as the idempotency transaction.
/// The model must be explicitly activated by the serial integration owner.</summary>
public sealed class ReportExportRepository(DbContext db) : IReportExportRepository
{
    public void Add(ReportExport export) => db.Set<ReportExport>().Add(export);
    public Task<ReportExport?> FindOwnedAsync(Guid ownerId, Guid id, CancellationToken ct) =>
        db.Set<ReportExport>().AsNoTracking().SingleOrDefaultAsync(x => x.OwnerId == ownerId && x.Id == id, ct);
}
