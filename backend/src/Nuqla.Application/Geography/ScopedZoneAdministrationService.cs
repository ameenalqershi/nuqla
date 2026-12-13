using System.Security.Cryptography;
using System.Text.Json;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

/// <summary>Production-intended boundary. Actual durable authority must be
/// provided explicitly; the earlier ZoneService is for isolated qualification.</summary>
public sealed class ScopedZoneAdministrationService(IZoneRepository repository,
    IUnitOfWork work, IIdempotentCommand commands, IZoneAdministrationAuthority authority, TimeProvider clock)
{
    public async Task<ZonePage> ListAsync(AuthenticatedActor actor, Guid? cityId, string? cursor, int limit, CancellationToken ct)
    {
        const string op = "listZones";
        Require(actor,op);
        if (limit is < 1 or > 100 || cityId == Guid.Empty) throw AppFault.Invalid("مرشحات المناطق غير صحيحة");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor,"N",out var id) || id == Guid.Empty) throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after=id;
        }
        var scope=await Scope(actor,op,ct);
        if (cityId.HasValue && !scope.CityIds.Contains(cityId.Value)) throw AppFault.Forbidden();
        var rows=new List<ServiceZone>();
        // Scope before paging: query only explicitly authorized cities.
        foreach(var city in cityId.HasValue ? new[]{cityId.Value} : scope.CityIds)
        {
            var page=await repository.ListAsync(city,after,limit+1,ct);
            Guid? previous=after;
            if(page.Count>limit+1) throw Conflict();
            foreach(var row in page)
            {
                if(row.CityId!=city || (previous is {} last && row.Id.CompareTo(last)<=0)) throw Conflict();
                previous=row.Id;
                rows.Add(row);
            }
        }
        if(rows.Select(x=>x.Id).Distinct().Count()!=rows.Count) throw Conflict();
        await Recheck(actor,op,scope,ct);
        var ordered=rows.OrderBy(x=>x.Id).Take(limit+1).ToArray();
        return new(ordered.Take(limit).Select(Map).ToArray(),ordered.Length>limit?ordered[limit-1].Id.ToString("N"):null);
    }

    public async Task<Zone> CreateAsync(AuthenticatedActor actor, ZoneInput input, string key, CancellationToken ct)
    {
        const string op="createZone";
        Require(actor,op);
        var zone=Build(Guid.NewGuid(),input,1);
        var initial=await Scope(actor,op,ct);
        RequireCity(initial,zone.CityId);
        var response=await commands.ExecuteAsync(actor.Id,op,key,input,ZoneCatalogTransaction.LockKey,async () =>
        {
            var current=await Scope(actor,op,ct);
            RequireCity(current,zone.CityId);
            await Approve(actor,op,null,zone,current,ct);
            repository.Add(zone);
            return Map(zone);
        },ct);
        // Idempotent replay must not disclose a formerly authorized city.
        RequireCity(await Scope(actor,op,ct),response.CityId);
        return response;
    }

    public async Task<Zone> UpdateAsync(AuthenticatedActor actor,Guid id,ZoneInput input,long version,CancellationToken ct)
    {
        const string op="updateZone";
        Require(actor,op);
        if(id==Guid.Empty||version<1||version==long.MaxValue) throw AppFault.Invalid("معرف المنطقة أو الإصدار غير صحيح");
        var proposed=Build(id,input,version+1);
        var initial=await Scope(actor,op,ct);
        RequireCity(initial,proposed.CityId);
        await using var tx=await work.BeginAsync(ZoneCatalogTransaction.LockKey,ct);
        var scope=await Scope(actor,op,ct);
        RequireCity(scope,proposed.CityId);
        var old=await repository.GetAsync(id,ct)??throw AppFault.Missing();
        if(!scope.CityIds.Contains(old.CityId)) throw AppFault.Missing();
        if(old.Version!=version) throw AppFault.Version();
        await Approve(actor,op,old,proposed,scope,ct);
        repository.Replace(proposed);
        await tx.CommitAsync(ct);
        return Map(proposed);
    }

    private async Task Approve(AuthenticatedActor actor,string op,ServiceZone? old,ServiceZone next,
        ZoneAdministrationScope scope,CancellationToken ct)
    {
        var before=old is null?null:Map(old);
        var after=Map(next);
        var digest=ComputeDigest(op,before,after);
        var receipt=await authority.StageApprovedChangeAsync(actor,new(op,digest,before,after),ct);
        if(receipt is null || receipt.ProposalId==Guid.Empty || receipt.AuditId==Guid.Empty ||
            receipt.RequesterId==Guid.Empty || receipt.ApproverId!=actor.Id ||
            receipt.RequesterId==receipt.ApproverId || receipt.Digest!=digest ||
            receipt.ExpiresAt<=clock.GetUtcNow()) throw AppFault.Forbidden();
        await Recheck(actor,op,scope,ct);
        if(receipt.ExpiresAt<=clock.GetUtcNow()) throw AppFault.Forbidden();
    }

    /// <summary>Canonical command digest for ID-02 proposal creation and consumption.
    /// Zone DTOs must already have passed domain normalization.</summary>
    public static string ComputeDigest(string operation,Zone? before,Zone after)
    {
        var payload=new {Operation=operation, TargetId=before?.Id,ExpectedVersion=before?.Version,
            after.CityId,after.Name,after.Polygon,after.Enabled,after.PriceMultiplierBasisPoints};
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload,ContractJson.CreateOptions())));
    }
    private async Task<ZoneAdministrationScope> Scope(AuthenticatedActor actor,string op,CancellationToken ct)
    {
        var value=await authority.ReadScopeAsync(actor,op,ct)??throw AppFault.Forbidden();
        if(value.Revision<1 || value.CityIds is null || value.CityIds.Count>100 ||
            value.CityIds.Any(x=>x==Guid.Empty) || value.CityIds.Distinct().Count()!=value.CityIds.Count) throw Conflict();
        return new(value.Revision,value.CityIds.ToArray());
    }
    private async Task Recheck(AuthenticatedActor actor,string op,ZoneAdministrationScope before,CancellationToken ct)
    {
        var after=await Scope(actor,op,ct);
        if(after.Revision!=before.Revision || !after.CityIds.ToHashSet().SetEquals(before.CityIds)) throw Conflict();
    }
    private static void RequireCity(ZoneAdministrationScope scope,Guid city)
    {if(!scope.CityIds.Contains(city)) throw AppFault.Forbidden();}
    private static void Require(AuthenticatedActor actor,string op)
    {
        if(actor.Id==Guid.Empty||actor.SessionId==Guid.Empty||actor.Role!="control"||
            !actor.Permissions.Contains("map-01."+op,StringComparer.Ordinal)) throw AppFault.Forbidden();
    }
    private static ServiceZone Build(Guid id,ZoneInput input,long version)
    {
        if(input is null||input.Polygon is null||input.Polygon.Any(x=>x is null)) throw AppFault.Invalid("حدود المنطقة مطلوبة");
        try{return new(id,input.CityId,input.Name,input.Polygon.Select(x=>new GeoCoordinate(x.Latitude,x.Longitude)),
            input.Enabled,input.PriceMultiplierBasisPoints,version);}
        catch(ArgumentException){throw AppFault.Invalid("بيانات منطقة الخدمة غير صحيحة");}
    }
    private static Zone Map(ServiceZone z)=>new(z.Id,z.Name,z.Polygon.Select(x=>new GeoPoint(x.Latitude,x.Longitude)).ToArray(),
        z.Enabled,z.Version,z.CityId,z.PriceMultiplierBasisPoints);
    private static AppFault Conflict()=>new(409,"state_conflict","تغير نطاق إدارة المناطق؛ أعد المحاولة");
}
