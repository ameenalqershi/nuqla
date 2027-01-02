using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Dispatch;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;
using StoredQuote=Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Release and issue, never forcibly assign. The old accepted offer
/// is historical evidence; the replacement must accept its own live offer.</summary>
public sealed class TripReassignmentService(NuqlaDbContext db,TimeProvider clock,
    TripReassignmentPolicy policy,DispatchBatchPolicy dispatch,IDispatchAcceptanceFence fence,
    FleetDispatchService fleet,IFleetEligibilitySource eligibility,IFleetGeography geography,
    IPickupLocationCommitGuard pickupGuard)
{
    private const string Operation="reassignTrip",Permission="dsp-01.reassignTrip";
    public async Task<Trip> ExecuteAsync(AuthenticatedActor actor,Guid id,long version,string key,
        TripReassignment request,CancellationToken ct)
    {
        policy.Validate();dispatch.Validate();
        if(actor.Role!="control"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(id==Guid.Empty||version<1||request.CaptainId==Guid.Empty||key is null||
            !Regex.IsMatch(key,@"\A[!-~]{16,128}\z")||
            !policy.Reasons.Contains(request.ReasonCode,StringComparer.Ordinal)||
            request.Notes is {Length:>500}||request.Notes?.Any(char.IsControl)==true)
            throw AppFault.Invalid("بيانات إعادة الإسناد غير صحيحة");
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Reassignment owns clean transactions.");
        db.ChangeTracker.Clear();
        var json=ContractJson.CreateOptions();
        var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{id,version,request},json))));
        var lockKey="idempotency:"+actor.Id+":"+Operation+":"+key;
        TripLifecycle prepared;
        // Authorize before provider IO; exact replay needs no provider.
        await using(var preflight=await new EfUnitOfWork(db).BeginAsync(lockKey,ct))
        {
            await LockTrip(id,ct);
            await Authorize(actor,id,ct);
            if(await Replay(actor,id,key,hash,ct) is {} replay)return replay;
            prepared=await Read(id,ct);
            RequireRelease(prepared,version,request.CaptainId);
        }
        // No database/business lock over the external route provider.
        PickupEstimate estimate;
        try{estimate=await geography.GetPickupEstimateAsync(request.CaptainId,prepared.PickupPoint,ct)??throw Conflict();}
        catch(AppFault fault) when(fault.Status==503)
        {
            throw new AppFault(409,"state_conflict","تعذر التحقق من موقع الكابتن البديل؛ لم يتغير الإسناد");
        }
        await using var tx=await new EfUnitOfWork(db).BeginAsync(lockKey,ct);
        await LockTrip(id,ct);
        var pending=await db.Set<DispatchOffer>().Where(o=>o.TripId==id&&o.State==DispatchOfferState.Pending).ToListAsync(ct);
        var newOfferId=Guid.NewGuid();
        await fence.AcquireOffersAsync(id,pending.Select(o=>o.Id).Append(newOfferId).Distinct().Order().ToArray(),ct);
        await fence.AcquireFleetAsync(ct);
        await Authorize(actor,id,ct);
        if(await Replay(actor,id,key,hash,ct) is {} previous)return previous;
        var trip=await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==id,ct)??throw AppFault.Missing();
        RequireRelease(trip,version,request.CaptainId);
        if(await db.Set<TripStartChallenge>().AnyAsync(c=>c.TripId==id,ct)||
            await db.Set<TripMeter>().AnyAsync(m=>m.TripId==id,ct)||
            await db.Set<TripAssignmentRelease>().CountAsync(r=>r.TripId==id,ct)>=policy.MaximumReleases||
            !await ReassignmentOfferGuard.AllowsAsync(db,id,version,request.CaptainId,clock.GetUtcNow(),ct))
            throw Conflict();
        var old=await db.Set<TripAssignmentPresentation>().AsNoTracking().SingleOrDefaultAsync(
            p=>p.TripId==id&&p.OfferId==trip.OfferId&&p.CaptainId==trip.CaptainId,ct)??throw Conflict();
        if(!await db.Set<DispatchOffer>().AnyAsync(o=>o.Id==old.OfferId&&o.TripId==id&&o.CaptainId==old.CaptainId&&o.State==DispatchOfferState.Accepted,ct))
            throw Conflict();
        await fleet.RequireCurrentCategoryAsync(trip.CategoryId,trip.Passengers,trip.CategoryVersion,ct);
        var target=await new EfFleetDutyStore(db).ReadAsync(request.CaptainId,ct);
        var evidence=await eligibility.GetAsync(request.CaptainId,ct);
        if(evidence is not {CaptainApproved:true,Vehicle:{} vehicle}||
            !target.CanAccept(true,vehicle,trip.CategoryId,trip.Passengers,clock.GetUtcNow(),dispatch.Issuance.PresenceLimit))
            throw Conflict();
        var duty=(await new EfFleetDutyStore(db).ReadAsync(old.CaptainId,ct)).Snapshot;
        if(duty.State!=DutyState.Busy||duty.AssignedTrip!=id||duty.VehicleId!=old.VehicleId)throw Conflict();
        await fleet.StageCompletionAsync(old.CaptainId,id,duty.Version,dispatch.Issuance.PresenceLimit,ct);
        await fence.AcquireLocationAsync(request.CaptainId,ct);
        await pickupGuard.RequireCurrentAsync(estimate,trip.PickupPoint,ct);
        var now=clock.GetUtcNow();
        if(!target.CanAccept(true,vehicle,trip.CategoryId,trip.Passengers,now,dispatch.Issuance.PresenceLimit))throw Conflict();
        // The same waiting time staff set for every other offer.
        var wait=TimeSpan.FromSeconds((await new Nuqla.Infrastructure.Dispatch.DispatchRuleService(db,dispatch,clock).CurrentAsync(ct)).Values.OfferTimeoutSeconds);
        trip.ReleaseForReassignment(version,old.CaptainId,old.OfferId,now);
        var offer=new DispatchOffer(newOfferId,id,trip.RiderId,request.CaptainId,vehicle.Id,trip.CategoryId,
            trip.Version,trip.CategoryVersion,target.Snapshot.ChangedVersion,trip.Passengers,trip.PickupPoint,now,now.Add(wait));
        offer.BindPickupMetrics(estimate.DistanceMeters,estimate.DurationSeconds,estimate.CalculatedAt);
        foreach(var prior in pending)prior.Supersede(prior.Version,now);
        var release=new TripAssignmentRelease(trip,old,offer,actor.Id,policy.Id,policy.Version,request.ReasonCode,request.Notes);
        db.AddRange(offer,release);
        db.Add(new AuditEntry(actor.Id,"trip.reassign","trip",id,null,request.ReasonCode,now));
        var quote=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==trip.QuoteId&&q.RiderId==trip.RiderId&&q.ConsumedBookingId==id,ct);
        var presentation=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==trip.QuoteId,ct);
        var people=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==trip.RiderId).ToListAsync(ct);
        var history=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>r.TripId==id).OrderBy(r=>r.ReleasedVersion).ToListAsync(ct);
        history.Add(release);
        var result=TripReadService.Project(trip,quote,presentation,people,releases:history);
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor.Id,Operation,key,hash,200,JsonSerializer.Serialize(result,json),now,now.AddDays(30)));
        await Authorize(actor,id,ct);
        await tx.CommitAsync(ct);
        return result;
    }
    private async Task<Trip?> Replay(AuthenticatedActor actor,Guid id,string key,string hash,CancellationToken ct)
    {
        var record=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r=>r.ActorId==actor.Id&&r.OperationId==Operation&&r.Key==key,ct);
        if(record is null)return null;
        if(record.RequestHash!=hash)throw new AppFault(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
        var result=JsonSerializer.Deserialize<Trip>(record.AnswerAt(clock.GetUtcNow()),ContractJson.CreateOptions())??throw Conflict();
        if(result.Id!=id||!await db.Set<TripLifecycle>().AnyAsync(t=>t.Id==id&&t.Version==result.Version&&t.Status==TripLifecycleStatus.Searching,ct))throw Conflict();
        return result;
    }
    private async Task<TripLifecycle> Read(Guid id,CancellationToken ct)=>await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id,ct)??throw AppFault.Missing();
    private static void RequireRelease(TripLifecycle trip,long version,Guid target)
    {
        if(trip.Version!=version)throw AppFault.Version();
        if(!Releasable(trip)||trip.CaptainId==target||trip.RiderId==target)throw Conflict();
    }
    // Shared with the candidate read so both offer exactly the same trips.
    internal static bool Releasable(TripLifecycle trip)=>trip.PaymentMethodId==InitialCashPolicy.MethodId&&
        trip.Status is TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving&&
        trip.CaptainId is not null&&trip.OfferId is not null&&trip.ArrivedAt is null;
    private Task LockTrip(Guid id,CancellationToken ct)=>db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(id)},0))",ct);
    private Task<long> Authorize(AuthenticatedActor actor,Guid id,CancellationToken ct)=>new PostgresResourceAuthorization(db,clock).RequireAsync(actor,Permission,"trip",id,ct);
    private static AppFault Conflict()=>new(409,"state_conflict","لا يمكن إعادة إسناد الرحلة في حالتها الحالية أو الكابتن البديل غير مؤهل");
}
