using Nuqla.Application.Common;
using Nuqla.Application.Identity;

namespace Nuqla.Application.Reporting;

/// <summary>Opaque revision of a complete, authorized module projection. Revision
/// changes must cover its data and authorization, not just the underlying row version.</summary>
public sealed record ReportSourceRevision(string Source, long Revision);

/// <summary>Evidence returned alongside a composite read, never a permission grant
/// or client-supplied cursor. Null ZoneIds means all authorized enabled zones.
/// For dashboard and forecast the fleet revision must correspond to the MAP
/// reporting aggregate for this exact actor, session, operation and selection.
/// The history revision covers all historical demand/earnings/duty evidence.</summary>
public sealed record ReportCompositeFence(string Operation, Guid ActorId, Guid SessionId, Guid? CityId,
    IReadOnlyList<Guid>? ZoneIds, IReadOnlyList<ReportSourceRevision> Sources)
{
    private static readonly string[] DashboardSources = ["alerts", "captainReviews", "finance", "fleet", "trips"];
    private static readonly string[] ForecastSources = ["fleet", "history"];

    public ReportCompositeFence Validate(AuthenticatedActor actor, string operation, Guid? cityId,
        IEnumerable<Guid>? disclosedZones = null)
    {
        var required = operation switch
        {
            "getDashboard" => DashboardSources,
            "getDemandForecast" => ForecastSources,
            _ => throw Unavailable()
        };
        if (Operation != operation || ActorId != actor.Id || SessionId != actor.SessionId ||
            actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || CityId != cityId || cityId == Guid.Empty ||
            // Only the dashboard may cover every city at once.
            cityId is null && operation != "getDashboard" ||
            Sources is null || Sources.Count != required.Length)
            throw Unavailable();

        var revisions = Sources.ToArray();
        if (revisions.Any(x => x is null || x.Revision < 1) ||
            !revisions.Select(x => x.Source).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(required))
            throw Unavailable();

        Guid[]? zones = null;
        if (ZoneIds is not null)
        {
            if (ZoneIds.Count is < 1 or > 10000) throw Unavailable();
            zones = ZoneIds.OrderBy(x => x).ToArray();
            if (zones.Any(x => x == Guid.Empty) || zones.Distinct().Count() != zones.Length ||
                (disclosedZones is not null && !zones.ToHashSet().SetEquals(disclosedZones)))
                throw Unavailable();
        }
        // Copy mutable input collections before awaiting the final authority check.
        return this with
        {
            ZoneIds = zones is null ? null : Array.AsReadOnly(zones),
            Sources = Array.AsReadOnly(revisions.OrderBy(x => x.Source, StringComparer.Ordinal).ToArray())
        };
    }

    private static AppFault Unavailable() => new(503, "report_source_unavailable", "إصدار بيانات التقرير غير مكتمل");
}
