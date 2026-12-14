using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Domain.Reporting;

namespace Nuqla.Application.Reporting;

/// <summary>Retain the original MAP read result, not a recreated aggregate.
/// Scope resolution is delegated to the approved authority; this adapter
/// never treats a city or zone ID as a grant.</summary>
public sealed class ReportingFleetRead
{
    internal ReportingFleetRead(Guid actorId, Guid sessionId, FleetReportingSelection selection, FleetReportingAggregate facts)
    {
        ActorId = actorId; SessionId = sessionId; Selection = selection; Facts = facts;
    }
    internal Guid ActorId { get; }
    internal Guid SessionId { get; }
    public FleetReportingSelection Selection { get; }
    public FleetReportingAggregate Facts { get; }
    public ReportSourceRevision Revision => new("fleet", Facts.Revision);
}

public sealed class ReportingFleetReader(FleetReportingAggregateService map)
{
    public async Task<ReportingFleetRead> ReadAsync(AuthenticatedActor actor, FleetReportingSelection selection, CancellationToken ct)
    {
        // Copy input before awaiting; preserve null vs exact zone selection.
        var request = selection with { ZoneIds = selection.ZoneIds is null ? null :
            Array.AsReadOnly(selection.ZoneIds.OrderBy(x => x).ToArray()) };
        var facts = await map.ReadAsync(actor, request, ct);
        return new(actor.Id, actor.SessionId, request, facts);
    }

    public async Task RequireCurrentAsync(AuthenticatedActor actor, ReportingFleetRead read,
        ReportCompositeFence fence, CancellationToken ct)
    {
        var checkedFence = fence.Validate(actor, read.Selection.Operation, read.Selection.CityId,
            read.Facts.Zones.Select(z => z.ZoneId));
        if (read.ActorId != actor.Id || read.SessionId != actor.SessionId ||
            !SameZones(read.Selection.ZoneIds, checkedFence.ZoneIds) ||
            checkedFence.Sources.Single(x => x.Source == "fleet") != read.Revision)
            throw Unavailable();
        await map.RequireCurrentAsync(actor, read.Selection, read.Facts, ct);
    }

    private static bool SameZones(IReadOnlyList<Guid>? a, IReadOnlyList<Guid>? b) =>
        a is null ? b is null : b is not null && a.SequenceEqual(b);

    private static AppFault Unavailable() => new(503, "report_source_unavailable", "مصدر بيانات الأسطول غير جاهز");
}

/// <summary>Original support evidence retained for the exact authorized rider
/// cohort. No open-ticket count can be interpreted as complaints or alerts.</summary>
public sealed class ReportingComplaintRead
{
    internal ReportingComplaintRead(Guid actorId, Guid sessionId, ReportSelection selection,
        SupportReportRequest request, SupportReportFacts facts)
    {
        ActorId = actorId; SessionId = sessionId; Selection = selection; Request = request; Facts = facts;
    }
    internal Guid ActorId { get; }
    internal Guid SessionId { get; }
    internal ReportSelection Selection { get; }
    internal SupportReportRequest Request { get; }
    internal SupportReportFacts Facts { get; }
    public int Count => Facts.Count;
    public OperationalSourceEvidence Evidence => new("support", Facts.Evidence);
}

public sealed class ReportingComplaintReader(ISupportReportingReader support, IReportScope scope, TimeProvider clock)
{
    private const string Operation = "getRiderReport";

    public async Task<ReportingComplaintRead> ReadAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        await RequireScopeAsync(actor, selection, ct);
        // Until ID-02 provides a complete approved default-city resolution,
        // an unfiltered city cannot be silently replaced by one arbitrary city.
        if (selection.CityId is not { } city || city == Guid.Empty) throw Unavailable();
        var request = new SupportReportRequest(Operation, city, selection.From, selection.To,
            selection.ZoneId, selection.CategoryId, selection.PaymentMethodId, selection.Status);
        var facts = await support.ReadAsync(actor, request, ct);
        if (facts is null || facts.Metric != "riderComplaintTickets" || facts.Count < 0 ||
            facts.ObservedAt < selection.To || facts.ObservedAt > clock.GetUtcNow() ||
            string.IsNullOrWhiteSpace(facts.ScopeRevision) || facts.ScopeRevision.Length > 256 ||
            facts.Evidence is null || facts.Evidence.Length != 64 || facts.Evidence.Any(c => !Uri.IsHexDigit(c)))
            throw Unavailable();
        await RequireScopeAsync(actor, selection, ct);
        return new(actor.Id, actor.SessionId, selection, request, facts);
    }

    public async Task RequireCurrentAsync(AuthenticatedActor actor, ReportingComplaintRead read,
        OperationalReportFence fence, CancellationToken ct)
    {
        await RequireScopeAsync(actor, read.Selection, ct);
        var checkedFence = fence.Validate(actor, Operation, read.Selection);
        if (read.ActorId != actor.Id || read.SessionId != actor.SessionId ||
            checkedFence.Sources.Single(x => x.Source == "support") != read.Evidence ||
            !await support.IsCurrentAsync(actor, read.Request, read.Facts, ct))
            throw Unavailable();
        await RequireScopeAsync(actor, read.Selection, ct);
    }

    private async Task RequireScopeAsync(AuthenticatedActor actor, ReportSelection selection, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("adm-01." + Operation, StringComparer.Ordinal) ||
            selection.Kind != "riders" || !await scope.AllowsAsync(actor, Operation, selection, ct))
            throw AppFault.Forbidden();
    }

    private static AppFault Unavailable() => new(503, "report_source_unavailable", "مصدر بيانات الشكاوى غير جاهز");
}
