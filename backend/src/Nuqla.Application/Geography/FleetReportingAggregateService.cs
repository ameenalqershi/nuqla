using Nuqla.Application.Common;
using Nuqla.Application.Identity;

namespace Nuqla.Application.Geography;

/// <summary>Internal boundary for ADM-01, not a public MAP endpoint. The caller
/// still owns report-specific authorization, historical samples and final
/// response assembly. Recheck the returned revision after other source reads
/// with RequireCurrentAsync before disclosing a composite report.</summary>
public sealed class FleetReportingAggregateService
{
    private readonly IFleetReportingAggregateAuthority authority;
    private readonly TimeProvider clock;
    private readonly TimeSpan maxAge;
    private readonly int maxZones;

    public FleetReportingAggregateService(IFleetReportingAggregateAuthority authority,
        TimeProvider clock,TimeSpan maxAge,int maxZones)
    {
        if(maxAge<=TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maxAge));
        if(maxZones is <1 or >10000) throw new ArgumentOutOfRangeException(nameof(maxZones));
        this.authority=authority;
        this.clock=clock;
        this.maxAge=maxAge;
        this.maxZones=maxZones;
    }

    public async Task<FleetReportingAggregate> ReadAsync(AuthenticatedActor actor,
        FleetReportingSelection selection,CancellationToken ct)
    {
        var request=Normalize(actor,selection);
        var facts=await authority.ReadAsync(actor,request,ct)??throw Unavailable();
        var snapshot=Validate(request,facts);
        await CheckCurrent(actor,request,snapshot,ct);
        return snapshot with { ReadStamp=new(actor.Id,actor.SessionId,request,snapshot with{ReadStamp=null}) };
    }

    public async Task RequireCurrentAsync(AuthenticatedActor actor,FleetReportingSelection selection,
        FleetReportingAggregate facts,CancellationToken ct)
    {
        var request=Normalize(actor,selection);
        var snapshot=Validate(request,facts);
        // Revisions may be local to a scope: matching revision numbers alone
        // do not prove that a snapshot belongs to this actor or selection.
        var stamp=facts.ReadStamp;
        if(stamp is null || stamp.ActorId!=actor.Id || stamp.SessionId!=actor.SessionId ||
            stamp.Selection.Operation!=request.Operation || stamp.Selection.CityId!=request.CityId ||
            !SameZones(stamp.Selection.ZoneIds,request.ZoneIds) ||
            !SameFacts(stamp.Original,snapshot)) throw Unavailable();
        await CheckCurrent(actor,request,snapshot,ct);
    }

    private static bool SameZones(IReadOnlyList<Guid>? a,IReadOnlyList<Guid>? b) =>
        a is null ? b is null : b is not null && a.SequenceEqual(b);

    private static bool SameFacts(FleetReportingAggregate a,FleetReportingAggregate b) =>
        a.CityId==b.CityId && a.Revision==b.Revision && a.ObservedAt==b.ObservedAt &&
        a.Complete==b.Complete && a.AvailableCaptains==b.AvailableCaptains &&
        a.PendingTrips==b.PendingTrips && a.Zones.SequenceEqual(b.Zones);

    private FleetReportingSelection Normalize(AuthenticatedActor actor,FleetReportingSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if(actor.Id==Guid.Empty||actor.SessionId==Guid.Empty||actor.Role!="control"||
            selection.Operation is not ("getDashboard" or "getDemandForecast")||
            !actor.Permissions.Contains("adm-01."+selection.Operation,StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if(selection.CityId==Guid.Empty)throw AppFault.Invalid("معرف المدينة مطلوب");
        var ids=selection.ZoneIds?.ToArray();
        if(ids is not null&&(ids.Length==0||ids.Length>maxZones||
            ids.Any(id=>id==Guid.Empty)||ids.Distinct().Count()!=ids.Length))
            throw AppFault.Invalid("نطاق المناطق غير صحيح");
        return new(selection.Operation,selection.CityId,ids is null?null:Array.AsReadOnly(ids.OrderBy(x=>x).ToArray()));
    }

    private FleetReportingAggregate Validate(FleetReportingSelection selection,FleetReportingAggregate facts)
    {
        if(facts is null||!facts.Complete||facts.CityId!=selection.CityId||facts.Revision<1||
            !Fresh(facts.ObservedAt)||facts.AvailableCaptains<0||facts.PendingTrips<0||
            facts.Zones is null||facts.Zones.Count>maxZones) throw Unavailable();
        var rows=facts.Zones.ToArray();
        var seen=new HashSet<Guid>();
        long available=0,pending=0;
        foreach(var zone in rows)
        {
            if(zone is null||zone.ZoneId==Guid.Empty||zone.CityId!=selection.CityId||
                zone.ZoneVersion<1||!seen.Add(zone.ZoneId)||
                string.IsNullOrWhiteSpace(zone.ZoneName)||zone.ZoneName.Length>200||
                zone.ZoneName.Any(char.IsControl)||zone.AvailableCaptains<0||zone.PendingTrips<0)
                throw Unavailable();
            available+=zone.AvailableCaptains;
            pending+=zone.PendingTrips;
        }
        if(available!=facts.AvailableCaptains||pending!=facts.PendingTrips||
            (selection.ZoneIds is not null&&!seen.SetEquals(selection.ZoneIds)))throw Unavailable();
        return facts with{Zones=Array.AsReadOnly(rows.OrderBy(z=>z.ZoneId).ToArray())};
    }

    private async Task CheckCurrent(AuthenticatedActor actor,FleetReportingSelection request,
        FleetReportingAggregate facts,CancellationToken ct)
    {
        if(!await authority.IsCurrentAsync(actor,request,facts.Revision,ct)||!Fresh(facts.ObservedAt))
            throw Unavailable();
    }
    private bool Fresh(DateTimeOffset at)
    {
        var now=clock.GetUtcNow();
        return at<=now&&now-at<=maxAge;
    }
    private static AppFault Unavailable()=>new(503,"report_source_unavailable","مصدر بيانات الأسطول غير جاهز");
}
