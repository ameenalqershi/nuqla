using Nuqla.Application.Identity;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

/// <summary>Read current authoritative identity and session, not request-time claims.</summary>
public interface IReportSessionAuthority
{
    Task<AuthenticatedActor?> ReadCurrentAsync(Guid actorId, Guid sessionId, CancellationToken ct);
}

/// <summary>Approved resource-level policy remains separate from operation permissions.
/// Implementations must authorize all requested dimensions, including absent filters.</summary>
public interface IReportDataScope
{
    Task<bool> AllowsAsync(AuthenticatedActor current, string operation, ReportSelection selection, CancellationToken ct);
    Task<Guid?> ReachAsync(AuthenticatedActor current, ReportSelection selection, CancellationToken ct) => Task.FromResult(selection.CityId);
}

public sealed class ReportSessionScope(IReportSessionAuthority sessions, IReportDataScope data) : IReportScope
{
    public async Task<bool> AllowsAsync(AuthenticatedActor actor, string operation, ReportSelection selection, CancellationToken ct)
    {
        var permission = "adm-01." + operation;
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains(permission, StringComparer.Ordinal)) return false;
        var current = await sessions.ReadCurrentAsync(actor.Id, actor.SessionId, ct);
        if (current is null || current.Id != actor.Id || current.SessionId != actor.SessionId ||
            current.Role != "control" || !current.Permissions.Contains(permission, StringComparer.Ordinal))
            return false;
        return await data.AllowsAsync(current, operation, selection, ct);
    }

    public Task<Guid?> ReachAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct) => data.ReachAsync(actor, selection, ct);
}
