using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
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
    public async Task<Captain> ReadAsync(AuthenticatedActor actor,CancellationToken ct)
    {
        Validate(actor);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var expires=await fence.LockLiveCaptainAsync(actor,ct);
        var result=await ObserveAsync(actor.Id,ct);
        RequireLive(expires);
        await tx.CommitAsync(ct);
        return Own(result);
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
        return Own(after);
    }

    /// <summary>Sends the captain only trips that bring them closer to a chosen place, until
    /// the given time, the next accepted trip, or the end of work.</summary>
    public async Task<Captain> SetHomewardAsync(AuthenticatedActor actor,HomewardMode request,long version,CancellationToken ct)
    {
        Validate(actor);
        if(version<1)throw AppFault.Invalid("إصدار البيانات غير صالح");
        var now=clock.GetUtcNow();
        if(request.Enabled&&(request.Until<=now||request.Until>now.AddHours(12)))
            throw AppFault.Invalid("اختر وقتًا خلال 12 ساعة");
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var expires=await fence.LockLiveCaptainAsync(actor,ct);
        var before=await ObserveAsync(actor.Id,ct);
        if(before.Captain.Version!=version)throw AppFault.Version();
        if(before.Captain.Availability!="online")throw new AppFault(409,"state_conflict","ابدأ العمل أولًا ثم فعّل وضع العودة");
        await dutyService.StageHomewardAsync(actor,request,before.DutyVersion,ct);
        await db.SaveChangesAsync(ct);
        var after=await ObserveAsync(actor.Id,ct);
        RequireLive(expires);
        await tx.CommitAsync(ct);
        return Own(after);
    }

    private Captain Own(CaptainProjection value)=>value.Homeward is {} home&&home.Until>clock.GetUtcNow()
        ?value.Captain with{Homeward=new HomewardMode(Destination:new GeoPoint(home.Latitude,home.Longitude),Until:home.Until,Enabled:true)}:value.Captain;

    private Task<CaptainProjection> ObserveAsync(Guid captain,CancellationToken ct)=>
        new CaptainProjectionReader(db,duties,catalog,eligibility,documents).ObserveAsync(captain,ct);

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
