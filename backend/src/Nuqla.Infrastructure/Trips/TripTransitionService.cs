using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using StoredQuote=Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.Infrastructure.Trips;

/// <summary>One canonical transition boundary for arrive/start/complete.
/// Shares the previously qualified cancellation command's idempotency
/// namespace so a key cannot be reused across actions. Every successful
/// transition and its response commits atomically; rejected code attempts
/// commit an internal outcome, not a successful public Trip response.</summary>
public sealed class TripTransitionService(NuqlaDbContext db,TimeProvider clock,
    IDispatchAcceptanceFence fence,ITripArrivalAuthority arrival,TripStartService start,
    TripCompletionService? completion=null,TripMeteringAuthority? meter=null,TripNoShowService? noShow=null)
{
    // Preserve existing qualification receipts; do not silently change the
    // namespace for cancellation already executed by previous hosts.
    internal const string Operation="trip.cancel.internal.v1";
    private sealed record FailedStart(Guid TripId,long Version,string Error);

    public async Task<Trip> ExecuteAsync(AuthenticatedActor actor,Guid tripId,long version,string key,
        TripAction request,CancellationToken ct)
    {
        if(actor.Role=="control")return await ExecuteStaffAsync(actor,tripId,version,key,request,ct);
        if(actor.Role!="captain"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(tripId==Guid.Empty||version<1||key is null||!Regex.IsMatch(key,@"\A[!-~]{16,128}\z")||
            request.Action is not ("arrive" or "start" or "complete" or "noShow")||request.ReasonCode is not null||
            request.CaptainId is not null||request.CancellationQuoteId is not null||
            (request.Action=="start" ? request.StartCode is not {Length:6}||request.StartCode.Any(c=>c is <'0' or >'9')
                : request.StartCode is not null))
            throw AppFault.Invalid("بيانات انتقال الرحلة غير صحيحة");
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Trip transition owns a clean transaction.");
        db.ChangeTracker.Clear();
        var json=ContractJson.CreateOptions();
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new {tripId,version,request},json);
        string hash;
        try{hash=request.Action=="start"?start.Fingerprint(bytes):Convert.ToHexStringLower(SHA256.HashData(bytes));}
        finally{CryptographicOperations.ZeroMemory(bytes);}
        await using var tx=await new EfUnitOfWork(db).BeginAsync("idempotency:"+actor.Id+":"+Operation+":"+key,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(tripId)},0))",ct);
        // Completion must acquire tariff before fleet; all actor fences
        // remain after the business locks and before any state change.
        if(request.Action=="complete")await new PricingRepository(db).AcquireTariffLockAsync(ct);
        await fence.AcquireFleetAsync(ct);
        var expires=await fence.LockLiveCaptainAsync(actor,ct);
        var trip=await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==tripId&&t.CaptainId==actor.Id,ct)
            ??throw AppFault.Missing();
        var previous=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r=>
            r.ActorId==actor.Id&&r.OperationId==Operation&&r.Key==key,ct);
        if(previous is not null)
        {
            if(previous.RequestHash!=hash)throw new AppFault(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
            RequireSession(expires);
            using var doc=JsonDocument.Parse(previous.AnswerAt(clock.GetUtcNow()));
            if(doc.RootElement.TryGetProperty("error",out _))
            {
                var failed=JsonSerializer.Deserialize<FailedStart>(previous.ResponseJson,json)!;
                if(request.Action!="start"||failed.TripId!=tripId||failed.Version!=trip.Version||
                    trip.Status!=TripLifecycleStatus.Arrived)throw Conflict();
                throw StartFault(failed.Error);
            }
            var replay=JsonSerializer.Deserialize<Trip>(previous.ResponseJson,json)??throw Conflict();
            if(replay.Id!=tripId||replay.Version!=trip.Version||replay.CaptainId!=actor.Id||
                replay.Status!=ExpectedStatus(request.Action)||trip.Version!=version+1||
                trip.Status!=ExpectedState(request.Action))throw Conflict();
            return replay;
        }
        if(trip.Version!=version)throw AppFault.Version();
        // Fail before mutation if the canonical projection cannot be produced.
        var fare=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==trip.QuoteId&&
            q.RiderId==trip.RiderId&&q.ConsumedBookingId==trip.Id,ct);
        var presentation=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==trip.QuoteId,ct);
        var people=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==trip.RiderId||a.Id==actor.Id).ToListAsync(ct);
        var assignment=await db.Set<TripAssignmentPresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.TripId==tripId&&p.OfferId==trip.OfferId,ct);
        _=TripReadService.Project(trip,fare,presentation,people,assignment);
        if(request.Action=="arrive")
            await new TripDispatchParticipant(db,clock).StageArrivedAsync(actor,tripId,version,arrival,ct);
        else if(request.Action=="start")
        {
            var result=await start.StageStartAsync(actor,tripId,version,request.StartCode,ct);
            if(!result.Started)
            {
                // Internal attempt outcome uses the existing successful-command
                // receipt storage. The HTTP response remains a canonical 409.
                // Same-key retry cannot consume another attempt.
                RequireSession(expires);
                Store(actor,key,hash,new FailedStart(tripId,result.Version,result.Error!),json);
                await tx.CommitAsync(ct);
                throw StartFault(result.Error!);
            }
            if(meter is not null)await meter.StageStartAsync(actor,trip,ct);
        }
        else if(request.Action=="noShow")
        {
            if(noShow is null)throw new AppFault(409,"state_conflict","سياسة بلاغ عدم الحضور غير متاحة");
            await noShow.StageAsync(actor,trip,version,ct);
        }
        else
        {
            if(completion is null)throw new AppFault(409,"state_conflict","مصدر قياسات الرحلة المعتمد غير متاح");
            await completion.StageCompleteAsync(actor,tripId,version,ct);
        }
        if(trip.Version!=checked(version+1)||trip.Status!=ExpectedState(request.Action))
            throw new InvalidOperationException("Transition returned inconsistent state.");
        var releases=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>r.TripId==trip.Id).OrderBy(r=>r.ReleasedVersion).ToListAsync(ct);
        var tripMeter=await db.Set<TripMeter>().SingleOrDefaultAsync(m=>m.TripId==trip.Id,ct);
        var response=TripReadService.Project(trip,fare,presentation,people,assignment,releases,tripMeter);
        RequireSession(expires);
        Store(actor,key,hash,response,json);
        await tx.CommitAsync(ct);
        return response;
    }

    /// <summary>Reason a control staff member gives to complete a stuck trip at the booked estimate.</summary>
    public const string MeterUnavailableReason="meter_unavailable";

    // Control staff way out for a stuck in-progress trip: "complete" with reason
    // meter_unavailable, same idempotency namespace, If-Match and response as the
    // other actions. The completion service decides whether the trip is stuck.
    private async Task<Trip> ExecuteStaffAsync(AuthenticatedActor actor,Guid tripId,long version,string key,
        TripAction request,CancellationToken ct)
    {
        if(actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(tripId==Guid.Empty||version<1||key is null||!Regex.IsMatch(key,@"\A[!-~]{16,128}\z")||
            request.Action!="complete"||request.ReasonCode!=MeterUnavailableReason||request.StartCode is not null||
            request.CaptainId is not null||request.CancellationQuoteId is not null)
            throw AppFault.Invalid("بيانات انتقال الرحلة غير صحيحة");
        if(completion is null)throw new AppFault(409,"state_conflict","مصدر قياسات الرحلة المعتمد غير متاح");
        if(db.Database.CurrentTransaction is not null||db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Trip transition owns a clean transaction.");
        db.ChangeTracker.Clear();
        var json=ContractJson.CreateOptions();
        var hash=Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {tripId,version,request},json)));
        await using var tx=await new EfUnitOfWork(db).BeginAsync("idempotency:"+actor.Id+":"+Operation+":"+key,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(tripId)},0))",ct);
        await new PricingRepository(db).AcquireTariffLockAsync(ct);
        await fence.AcquireFleetAsync(ct);
        await StaffSessionAsync(actor,tripId,ct);
        var trip=await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==tripId,ct)??throw AppFault.Missing();
        var previous=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r=>
            r.ActorId==actor.Id&&r.OperationId==Operation&&r.Key==key,ct);
        if(previous is not null)
        {
            if(previous.RequestHash!=hash)throw new AppFault(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
            var replay=JsonSerializer.Deserialize<Trip>(previous.AnswerAt(clock.GetUtcNow()),json)??throw Conflict();
            if(replay.Id!=tripId||replay.Version!=trip.Version||replay.Status!="completed"||
                trip.Status!=TripLifecycleStatus.Completed||trip.Version!=version+1)throw Conflict();
            return replay;
        }
        if(trip.Version!=version)throw AppFault.Version();
        var fare=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==trip.QuoteId&&
            q.RiderId==trip.RiderId&&q.ConsumedBookingId==trip.Id,ct);
        var presentation=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==trip.QuoteId,ct);
        var people=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==trip.RiderId||a.Id==trip.CaptainId).ToListAsync(ct);
        var assignment=await db.Set<TripAssignmentPresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.TripId==tripId&&p.OfferId==trip.OfferId,ct);
        _=TripReadService.Project(trip,fare,presentation,people,assignment);
        await completion.StageStaffCompleteAsync(actor,tripId,version,request.ReasonCode!,ct);
        if(trip.Version!=checked(version+1)||trip.Status!=TripLifecycleStatus.Completed)
            throw new InvalidOperationException("Transition returned inconsistent state.");
        var releases=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>r.TripId==trip.Id).OrderBy(r=>r.ReleasedVersion).ToListAsync(ct);
        var tripMeter=await db.Set<TripMeter>().SingleOrDefaultAsync(m=>m.TripId==trip.Id,ct);
        var response=TripReadService.Project(trip,fare,presentation,people,assignment,releases,tripMeter);
        Store(actor,key,hash,response,json);
        await StaffSessionAsync(actor,tripId,ct);
        await tx.CommitAsync(ct);
        return response;
    }
    // Live account, session and the staff member's city grant, fenced until commit.
    private async Task StaffSessionAsync(AuthenticatedActor actor,Guid tripId,CancellationToken ct)=>
        await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,TripCompletionService.StaffPermission,"trip",tripId,ct);

    private void Store(AuthenticatedActor actor,string key,string hash,object response,JsonSerializerOptions json)
    {
        var now=clock.GetUtcNow();
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor.Id,Operation,key,hash,200,
            JsonSerializer.Serialize(response,json),now,now.AddDays(30)));
    }
    private void RequireSession(DateTimeOffset expires)
    {
        if(clock.GetUtcNow()>=expires)throw new AppFault(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
    }
    private static TripLifecycleStatus ExpectedState(string action)=>action switch
    {
        "arrive"=>TripLifecycleStatus.Arrived,"start"=>TripLifecycleStatus.InProgress,
        "complete"=>TripLifecycleStatus.Completed,"noShow"=>TripLifecycleStatus.NoShow,_=>throw Conflict()
    };
    private static string ExpectedStatus(string action)=>action switch
    {
        "arrive"=>"arrived","start"=>"inProgress","complete"=>"completed","noShow"=>"noShow",_=>throw Conflict()
    };
    private static AppFault StartFault(string error)=>error switch
    {
        "start_code_invalid"=>new(409,error,"رمز الانطلاق غير صحيح"),
        "start_code_expired"=>new(409,error,"انتهت صلاحية رمز الانطلاق"),
        _=>Conflict()
    };
    private static AppFault Conflict()=>new(409,"state_conflict","تغيرت حالة الرحلة؛ حدّث الصفحة");
}
