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
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using StoredQuote=Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.Infrastructure.Dispatch;

/// <summary>Canonical opt-in offer HTTP boundary. Only the owned, live offer
/// is returned. Acceptance always re-measures and fences actual eligibility;
/// the stored display metrics are never authorization. Replays are fenced
/// against changed assignment and revoked sessions.</summary>
public sealed class DispatchOfferCommands(NuqlaDbContext db,TimeProvider clock,
    IDispatchCommandSession sessions,IDispatchAcceptanceFence fence,
    IFleetEligibilitySource eligibility,IFleetGeography geography,
    DispatchAcceptanceParticipant accept,DispatchRejectionParticipant reject,DispatchBatchPolicy policy)
{
    public async Task<TripOfferPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,CancellationToken ct)
    {
        Validate(actor);
        if(limit is <1 or >100)throw AppFault.Invalid("حجم الصفحة غير صحيح");
        Guid? after=null;
        if(cursor is not null)
        {
            if(!Guid.TryParseExact(cursor,"N",out var parsed)||parsed==Guid.Empty)throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            after=parsed;
        }
        await using var tx=await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey,ct);
        var expires=await fence.LockLiveCaptainAsync(actor,ct);
        if(after is {} id && !await db.Set<DispatchOffer>().AnyAsync(o=>o.Id==id&&o.CaptainId==actor.Id,ct))
            throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        var duty=(await new EfFleetDutyStore(db).ReadAsync(actor.Id,ct)).Snapshot;
        var current=await eligibility.GetAsync(actor.Id,ct);
        var now=clock.GetUtcNow();
        if(now>=expires)throw ExpiredSession();
        if(duty.State!=DutyState.Online || duty.LastHeartbeat is not {} heartbeat ||
            heartbeat>now || now-heartbeat>=policy.Issuance.PresenceLimit ||
            current is not {CaptainApproved:true,Vehicle:{} vehicle} ||
            duty.VehicleId!=vehicle.Id || vehicle.Approval!=VehicleApproval.Approved)
            return new([]);
        var rows=await (from o in db.Set<DispatchOffer>().AsNoTracking()
            join t in db.Set<TripLifecycle>().AsNoTracking() on o.TripId equals t.Id
            join p in db.Set<FareQuotePresentation>().AsNoTracking() on t.QuoteId equals p.QuoteId
            where o.CaptainId==actor.Id && o.VehicleId==vehicle.Id && o.CategoryId==vehicle.CategoryId &&
                o.Passengers<=vehicle.Seats && o.DutyVersion==duty.ChangedVersion &&
                o.State==DispatchOfferState.Pending && o.IssuedAt<=now && o.ExpiresAt>now &&
                o.PickupDistanceMeters!=null && o.PickupEtaSeconds!=null &&
                t.Status==TripLifecycleStatus.Searching && t.PaymentMethodId==InitialCashPolicy.MethodId &&
                t.RiderId==o.RiderId && t.Version==o.TripVersion && t.CategoryVersion==o.CategoryVersion &&
                t.CategoryId==o.CategoryId && t.Passengers==o.Passengers &&
                t.PickupLatitude==o.PickupLatitude && t.PickupLongitude==o.PickupLongitude &&
                (after==null || o.Id.CompareTo(after.Value)>0)
            orderby o.Id
            select new {Offer=o,Trip=t,Presentation=p}).Take(limit+1).ToListAsync(ct);
        now=clock.GetUtcNow();
        if(now>=expires)throw ExpiredSession();
        if(now-heartbeat>=policy.Issuance.PresenceLimit)return new([]);
        var visible=rows.Take(limit).Where(r=>r.Offer.ExpiresAt>now).Select(r=>new TripOffer(
            r.Offer.Id,r.Trip.Id,
            new Address(r.Trip.PickupId,r.Presentation.PickupLabel,r.Presentation.PickupAddress,
                new(r.Trip.PickupLatitude,r.Trip.PickupLongitude)),
            new Address(r.Trip.DestinationId,r.Presentation.DestinationLabel,r.Presentation.DestinationAddress,
                new(r.Trip.DestinationLatitude,r.Trip.DestinationLongitude)),
            r.Presentation.CategoryName,r.Offer.PickupDistanceMeters!.Value,r.Offer.PickupEtaSeconds!.Value,
            new Money(r.Trip.QuotedFareMinor-r.Trip.QuotedCommissionMinor,"YER"),
            r.Offer.ExpiresAt,r.Offer.Version)).ToArray();
        return new(visible,rows.Count>limit?rows[limit-1].Offer.Id.ToString("N"):null);
    }

    public async Task<Trip> AcceptAsync(AuthenticatedActor actor,Guid id,long version,string key,CancellationToken ct)
    {
        ValidateCommand(actor,id,version,key);
        await sessions.RequireLiveAsync(actor,ct);
        var owned=await ReadOwned(actor,id,ct);
        var hash=Hash(new {id,version});
        var lockKey=Key(actor,"acceptOffer",key);
        // Authorize and check exact replay without needing an available maps provider.
        await using(var preflight=await new EfUnitOfWork(db).BeginAsync(lockKey,ct))
        {
            await LockTrip(owned.TripId,ct);
            await fence.AcquireFleetAsync(ct);
            var expires=await fence.LockLiveCaptainAsync(actor,ct);
            if(await ReplayAccept(actor,owned,id,key,hash,ct) is {} previous)
            {
                if(clock.GetUtcNow()>=expires)throw ExpiredSession();
                return previous;
            }
            var current=await ReadOwned(actor,id,ct);
            RequirePending(current,version);
            var duty=(await new EfFleetDutyStore(db).ReadAsync(actor.Id,ct)).Snapshot;
            var actual=await eligibility.GetAsync(actor.Id,ct);
            var now=clock.GetUtcNow();
            if(now>=expires)throw ExpiredSession();
            if(duty.State!=DutyState.Online || duty.ChangedVersion!=current.DutyVersion ||
                duty.VehicleId!=current.VehicleId || duty.LastHeartbeat is not {} heartbeat ||
                heartbeat>now || now-heartbeat>=policy.Issuance.PresenceLimit ||
                actual is not {CaptainApproved:true,Vehicle:{} vehicle} ||
                vehicle.Id!=current.VehicleId || !vehicle.IsEligible(actor.Id,current.CategoryId,current.Passengers))
                throw Unavailable();
        }
        var estimate=await geography.GetPickupEstimateAsync(actor.Id,owned.Pickup,ct)??throw Unavailable();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(lockKey,ct);
        await LockTrip(owned.TripId,ct);
        // A concurrent identical request may have committed while routing.
        var saved=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r=>
            r.ActorId==actor.Id&&r.OperationId=="acceptOffer"&&r.Key==key,ct);
        if(saved is not null)
        {
            await fence.AcquireFleetAsync(ct);
            var expires=await fence.LockLiveCaptainAsync(actor,ct);
            var previous=await ReplayAccept(actor,owned,id,key,hash,ct)??throw Conflict();
            if(clock.GetUtcNow()>=expires)throw ExpiredSession();
            return previous;
        }
        var offer=await ReadOwned(actor,id,ct);
        RequirePending(offer,version);
        DispatchAcceptance receipt;
        try{receipt=await accept.StageAcceptAsync(actor,owned.TripId,id,version,estimate,policy.Issuance.PresenceLimit,ct);}
        catch(AppFault fault) when(fault.Status==409 && fault.Code=="state_conflict"){throw Unavailable();}
        var trip=db.Set<TripLifecycle>().Local.Single(t=>t.Id==receipt.TripId);
        var quote=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==trip.QuoteId&&
            q.RiderId==trip.RiderId&&q.ConsumedBookingId==trip.Id,ct);
        var presentation=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==trip.QuoteId,ct);
        var people=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==trip.RiderId||a.Id==actor.Id).ToListAsync(ct);
        // The staged accepted offer and actual registered vehicle are read
        // under the same trip/fleet/eligibility fence. Freeze public facts
        // before releasing the assignment transaction.
        var accepted=db.Set<DispatchOffer>().Local.Single(o=>o.Id==id);
        var registered=await db.Set<RegisteredVehicle>().AsNoTracking().SingleAsync(v=>v.Id==accepted.VehicleId&&v.CaptainId==actor.Id,ct);
        var assignment=new TripAssignmentPresentation(trip,accepted,registered,presentation??throw Conflict());
        db.Add(assignment);
        var releases=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>r.TripId==trip.Id).OrderBy(r=>r.ReleasedVersion).ToListAsync(ct);
        var result=TripReadService.Project(trip,quote,presentation,people,assignment,releases);
        await sessions.RequireLiveAsync(actor,ct);
        Store(actor,"acceptOffer",key,hash,result);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task RejectAsync(AuthenticatedActor actor,Guid id,long version,string key,Reason reason,CancellationToken ct)
    {
        ValidateCommand(actor,id,version,key);
        if(string.IsNullOrWhiteSpace(reason.ReasonCode)||reason.ReasonCode.Length>128||
            reason.ReasonCode.Any(char.IsControl)||reason.Notes is {Length:>500}||
            (reason.Notes is {} notes&&notes.Any(char.IsControl)))
            throw AppFault.Invalid("سبب الرفض غير صالح");
        await sessions.RequireLiveAsync(actor,ct);
        var owned=await ReadOwned(actor,id,ct);
        var hash=Hash(new {id,version,reason});
        await using var tx=await new EfUnitOfWork(db).BeginAsync(Key(actor,"rejectOffer",key),ct);
        await LockTrip(owned.TripId,ct);
        var record=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r=>
            r.ActorId==actor.Id&&r.OperationId=="rejectOffer"&&r.Key==key,ct);
        if(record is not null)
        {
            await fence.AcquireFleetAsync(ct);
            var expires=await fence.LockLiveCaptainAsync(actor,ct);
            if(record.RequestHash!=hash)throw Mismatch();
            _=record.AnswerAt(clock.GetUtcNow());
            var current=await ReadOwned(actor,id,ct);
            if(current.State!=DispatchOfferState.Rejected||current.Version!=version+1)throw Conflict();
            if(clock.GetUtcNow()>=expires)throw ExpiredSession();
            return;
        }
        await reject.StageRejectAsync(actor,owned.TripId,id,version,ct);
        await sessions.RequireLiveAsync(actor,ct);
        // Internal response record retains the bounded rejection reason; the
        // public transport returns 204 with no body.
        Store(actor,"rejectOffer",key,hash,new {offerId=id,version=checked(version+1),reason});
        await tx.CommitAsync(ct);
    }
    private async Task<Trip?> ReplayAccept(AuthenticatedActor actor,DispatchOffer owned,Guid id,string key,string hash,CancellationToken ct)
    {
        var record=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r=>
            r.ActorId==actor.Id&&r.OperationId=="acceptOffer"&&r.Key==key,ct);
        if(record is null)return null;
        if(record.RequestHash!=hash)throw Mismatch();
        var previous=JsonSerializer.Deserialize<Trip>(record.AnswerAt(clock.GetUtcNow()),ContractJson.CreateOptions())??throw Conflict();
        var offer=await ReadOwned(actor,id,ct);
        if(previous.Id!=owned.TripId||offer.State!=DispatchOfferState.Accepted||
            offer.AssignedTripVersion!=previous.Version||previous.CaptainId!=actor.Id||
            !await db.Set<TripLifecycle>().AnyAsync(t=>t.Id==owned.TripId&&t.CaptainId==actor.Id&&
                t.OfferId==id&&t.Version==previous.Version&&t.Status==TripLifecycleStatus.Assigned,ct))
            throw Conflict();
        return previous;
    }
    private async Task<DispatchOffer> ReadOwned(AuthenticatedActor actor,Guid id,CancellationToken ct)=>
        await db.Set<DispatchOffer>().AsNoTracking().SingleOrDefaultAsync(o=>o.Id==id&&o.CaptainId==actor.Id,ct)??throw AppFault.Missing();
    private void RequirePending(DispatchOffer offer,long version)
    {
        if(offer.Version!=version)throw AppFault.Version();
        if(offer.State!=DispatchOfferState.Pending)throw new AppFault(409,"offer_already_taken","لم يعد العرض متاحًا");
        if(!offer.IsAvailableTo(offer.CaptainId,clock.GetUtcNow()))throw new AppFault(409,"offer_expired","انتهت صلاحية العرض");
        if(offer.PickupCalculatedAt is null)throw Unavailable();
    }
    private Task LockTrip(Guid id,CancellationToken ct)=>db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(id)},0))",ct);
    private static string Key(AuthenticatedActor actor,string operation,string key)=>"idempotency:"+actor.Id+":"+operation+":"+key;
    private static string Hash(object payload)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(payload,ContractJson.CreateOptions()))));
    private void Store(AuthenticatedActor actor,string operation,string key,string hash,object result)
    {
        var now=clock.GetUtcNow();
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor.Id,operation,key,hash,operation=="rejectOffer"?204:200,
            JsonSerializer.Serialize(result,ContractJson.CreateOptions()),now,now.AddDays(30)));
    }
    private void Validate(AuthenticatedActor actor)
    {
        policy.Validate();
        if(actor.Role!="captain"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Offer command owns a clean transaction.");
        db.ChangeTracker.Clear();
    }
    private void ValidateCommand(AuthenticatedActor actor,Guid id,long version,string key)
    {
        Validate(actor);
        if(id==Guid.Empty||version<1||key is null||!Regex.IsMatch(key,@"\A[!-~]{16,128}\z"))
            throw AppFault.Invalid("بيانات العرض غير صالحة");
    }
    private static AppFault Conflict()=>new(409,"state_conflict","تغيرت حالة العرض أو الرحلة");
    private static AppFault Unavailable()=>new(409,"captain_unavailable","لم يعد الكابتن مؤهلاً لهذا العرض");
    private static AppFault Mismatch()=>new(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
    private static AppFault ExpiredSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
