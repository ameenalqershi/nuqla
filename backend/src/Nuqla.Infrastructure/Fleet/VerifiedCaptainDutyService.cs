using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Fleet;

/// <summary>Owned captain projection and availability mutation. A persisted
/// composite version prevents stale duty changes after account, review,
/// document eligibility, vehicle/category or duty revisions. The public
/// projection version is never substituted for the internal duty version.</summary>
public sealed class VerifiedCaptainDutyService(NuqlaDbContext db,TimeProvider clock,
    IDispatchAcceptanceFence fence,IFleetDutyStore duties,IFleetCatalogStore catalog,
    IFleetEligibilitySource eligibility,DocumentRequirements documents,FleetDutyService dutyService)
{
    private sealed record Projection(Captain Captain,long DutyVersion,bool VehicleEligible);

    public async Task<Captain> ReadAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        Validate(actor);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var expires=await fence.LockLiveCaptainAsync(actor,ct);
        var result=await ObserveAsync(actor.Id,ct);
        RequireLive(expires);
        await tx.CommitAsync(ct);
        return result.Captain;
    }

    public async Task<Captain> SetAvailabilityAsync(AuthenticatedActor actor,Availability request,long version,CancellationToken ct)
    {
        Validate(actor);
        if(version<1)throw AppFault.Invalid("إصدار البيانات غير صالح");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var expires=await fence.LockLiveCaptainAsync(actor,ct);
        var before=await ObserveAsync(actor.Id,ct);
        if(before.Captain.Version!=version)throw AppFault.Version();
        // Real duty mutation with the duty version, not the projection token.
        await dutyService.StageAvailabilityAsync(actor,request,before.DutyVersion,ct);
        await db.SaveChangesAsync(ct);
        var after=await ObserveAsync(actor.Id,ct);
        if(after.Captain.Version!=checked(before.Captain.Version+1)||
            after.DutyVersion!=checked(before.DutyVersion+1)||
            (request.State=="online"&&!after.VehicleEligible))
            throw new AppFault(409,"state_conflict","تغيرت أهلية الكابتن أثناء الإجراء");
        RequireLive(expires);
        await tx.CommitAsync(ct);
        return after.Captain;
    }

    private async Task<Projection> ObserveAsync(Guid captain,CancellationToken ct)
    {
        await duties.RequireDispatchTransactionAsync(ct);
        await catalog.FenceCategoriesAsync(ct);
        var account=await db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==captain,ct);
        var review=await db.Set<CaptainReviewRevision>().AsNoTracking().SingleOrDefaultAsync(r=>r.CaptainId==captain,ct);
        var current=await eligibility.GetAsync(captain,ct);
        var duty=(await duties.ReadAsync(captain,ct)).Snapshot;
        var vehicle=await catalog.ReadVehicleForCaptainAsync(captain,ct);
        var category=vehicle is null?null:await catalog.ReadCategoryAsync(vehicle.CategoryId,ct);
        var approved=current is {CaptainApproved:true};
        var eligible=approved&&current?.Vehicle is {Approval:VehicleApproval.Approved} verified&&verified.Id==vehicle?.Id;
        var fingerprint=Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            AccountVersion=account.Version,ReviewVersion=review?.Version??0,
            DocumentPolicyId=documents.Id,DocumentPolicyVersion=documents.Version,
            VehicleId=vehicle?.Id,VehicleVersion=vehicle?.Version,CategoryId=category?.Id,CategoryVersion=category?.Version,
            DutyVersion=duty.Version,approved,eligible
        })));
        var stamp=await db.Set<CaptainProjectionStamp>().SingleOrDefaultAsync(x=>x.CaptainId==captain,ct);
        if(stamp is null){stamp=new CaptainProjectionStamp(captain,fingerprint);db.Add(stamp);}
        else stamp.Observe(fingerprint);
        Vehicle? wireVehicle=vehicle is null?null:new(vehicle.Id,vehicle.CaptainId,vehicle.CategoryId,
            vehicle.Make,vehicle.Model,vehicle.Plate,vehicle.Color,vehicle.Seats,
            vehicle.Approval.ToString().ToLowerInvariant(),vehicle.Version,vehicle.ManufactureYear);
        return new(new Captain(captain,account.FullName,account.Phone,approved?"approved":"pending",
            duty.State.ToString().ToLowerInvariant(),stamp.Version,wireVehicle),duty.Version,eligible);
    }

    private void Validate(AuthenticatedActor actor)
    {
        if(actor.Role!="captain"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Captain projection requires a clean transaction.");
        db.ChangeTracker.Clear();
    }
    private void RequireLive(DateTimeOffset expires)
    {
        if(clock.GetUtcNow()>=expires)throw new AppFault(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
    }
}
