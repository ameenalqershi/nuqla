using System.Data;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.CaptainOnboarding;

/// <summary>A vehicle is reviewed under its captain's exact live grant. Approval
/// additionally needs verified vehicle documents, checked by the participant.</summary>
public sealed class LiveVehicleReviewAuthority(NuqlaDbContext db,TimeProvider clock,DocumentRejectionReasons reasons)
    :IFleetVehicleDecisionAuthority
{
    private const string Permission="cap-02.reviewVehicle";

    public async Task<bool> CanAccessAsync(AuthenticatedActor actor,Guid vehicleId,CancellationToken ct)
    {
        if(db.Database.CurrentTransaction is not null)return await GrantedAsync(actor,vehicleId,ct);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        var allowed=await GrantedAsync(actor,vehicleId,ct);
        await tx.CommitAsync(ct);
        return allowed;
    }

    public async Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor,FleetVehicleReviewFacts facts,CancellationToken ct)
    {
        if(!await GrantedAsync(actor,facts.VehicleId,ct))return false;
        if(facts.Notes is not null||(facts.Approve?facts.ReasonCode is not null:
           facts.ReasonCode is not {} code||!reasons.Codes.Contains(code,StringComparer.Ordinal)))
            throw AppFault.Invalid("سبب قرار المركبة غير صالح");
        db.Add(new VehicleDecisionRecord(facts.VehicleId,facts.CaptainId,actor.Id,facts.VehicleVersion,
            facts.DetailsVersion,facts.CategoryVersion,facts.Approve,facts.ReasonCode,clock.GetUtcNow()));
        db.Add(new AuditEntry(actor.Id,facts.Approve?"vehicle.approve":"vehicle.reject","captain",facts.CaptainId,null,facts.ReasonCode,clock.GetUtcNow()));
        return true;
    }

    private async Task<bool> GrantedAsync(AuthenticatedActor actor,Guid vehicleId,CancellationToken ct)
    {
        var captain=await db.Set<RegisteredVehicle>().AsNoTracking().Where(v=>v.Id==vehicleId)
            .Select(v=>(Guid?)v.CaptainId).SingleOrDefaultAsync(ct);
        if(captain is not {} id)return false;
        try{await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,Permission,"captain",id,ct);return true;}
        catch(AppFault fault) when(fault.Status==403){return false;}
    }
}
