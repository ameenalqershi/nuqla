using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Reporting;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Reporting;

namespace Nuqla.Infrastructure.Reporting;

/// <summary>Who may read which city. The source asks the stored session, permissions and
/// assignment itself on every reading: a caller that forgot to ask, or whose answer has
/// aged, reads nothing.</summary>
public sealed partial class LiveReportSource
{
    private Guid? _city;

    // A staff member without an assignment reaches nothing; without a city, every city.
    private async Task<(bool Found, Guid? City)> StaffAsync(Guid actor, CancellationToken ct)
    {
        var row = await db.Set<StaffAssignment>().AsNoTracking().Where(a => a.ActorId == actor)
            .Select(a => new { a.CityId }).SingleOrDefaultAsync(ct);
        return (row is not null, row?.CityId);
    }

    private async Task<(bool Found, Guid? City)> StaffAsync(AuthenticatedActor actor, string operation, CancellationToken ct)
    {
        var current = await sessions.ReadCurrentAsync(actor.Id, actor.SessionId, ct);
        return current is not null && current.Id == actor.Id && current.Role == "control" &&
            current.Permissions.Contains("adm-01." + operation, StringComparer.Ordinal) ? await StaffAsync(actor.Id, ct) : (false, null);
    }

    private bool Reaches((bool Found, Guid? City) staff, Guid? asked) =>
        staff.Found && (asked is not { } city || (staff.City is null || staff.City == city) && places.Cities.Any(c => c.Id == city));

    /// <summary>The city to read for this selection; null is every city.</summary>
    private async Task<Guid?> CityAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct)
    {
        Bounded(selection.From, selection.To);
        var staff = await StaffAsync(actor, operation, ct);
        if (!Reaches(staff, selection.CityId)) throw AppFault.Forbidden();
        return _city = staff.City ?? selection.CityId;
    }

    public async Task<Guid?> ReachAsync(AuthenticatedActor current, ReportSelection selection, CancellationToken ct) =>
        (await StaffAsync(current.Id, ct)).City ?? selection.CityId;

    public async Task<bool> AllowsAsync(AuthenticatedActor current, string operation, ReportSelection selection, CancellationToken ct)
    {
        if (operation == "createExport") Exportable(selection);
        return Reaches(await StaffAsync(current.Id, ct), selection.CityId);
    }

    public async Task<bool> IsCurrentAsync(AuthenticatedActor actor, string operation, Guid? cityId, CancellationToken ct) =>
        Reaches(await StaffAsync(actor, operation, ct), cityId);

    public Task<bool> IsSnapshotCurrentAsync(AuthenticatedActor actor, ReportCompositeFence fence, CancellationToken ct) =>
        fence.Sources.All(s => s.Revision == _snapshot) ? IsCurrentAsync(actor, fence.Operation, fence.CityId, ct) : Task.FromResult(false);
    public Task<bool> IsTripSnapshotCurrentAsync(AuthenticatedActor actor, OperationalReportFence fence, CancellationToken ct) =>
        IsOperationalSnapshotCurrentAsync(actor, fence, ct);
    public async Task<bool> IsOperationalSnapshotCurrentAsync(AuthenticatedActor actor, OperationalReportFence fence, CancellationToken ct)
    {
        if (fence.Sources.Any(s => s.Revision != Revision)) return false;
        var staff = await StaffAsync(actor, fence.Operation, ct);
        // The figures are of the city that was read, also when none was asked for.
        return Reaches(staff, fence.Selection.CityId) && (staff.City ?? fence.Selection.CityId) == _city;
    }
}
