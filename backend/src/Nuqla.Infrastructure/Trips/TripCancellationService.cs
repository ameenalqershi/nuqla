using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Dispatch;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;
using StoredQuote=Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Opt-in pre-start cancellation. A real configured zero-fee policy
/// is mandatory. Pending offers, busy assignment, trip and response are
/// resolved atomically. No fee, no-show, refund or post-start authority.</summary>
public sealed class TripCancellationService(NuqlaDbContext db,TimeProvider clock,PreStartCancellationPolicy policy,
    IDispatchAcceptanceFence fence,FleetDispatchService fleet)
{
    private const string Operation=TripTransitionService.Operation;
    public async Task<CancellationQuote> QuoteAsync(AuthenticatedActor actor,Guid tripId,
        CancellationRequest request,CancellationToken ct)
    {
        Validate(actor,tripId,request.ReasonCode);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId),ct);
        var expires=await Authorize(actor,tripId,"trp-02.quoteCancellation",ct);
        var trip=await Owned(actor,tripId,ct);
        if(!trip.CanCancelBeforeStart)throw Conflict();
        var now=clock.GetUtcNow();
        if(now>=expires)throw InvalidSession();
        var quote=new TripCancellationQuote(Guid.NewGuid(),trip,actor.Id,actor.Role,request.ReasonCode,
            policy.Id,policy.Version,now,policy.QuoteLifetime);
        db.Add(quote);
        await tx.CommitAsync(ct);
        return new(trip.Id,quote.ReasonCode,new(0,"YER"),"YER",true,quote.ExpiresAt,quote.TripVersion,quote.Id);
    }

    public async Task<Trip> CancelAsync(AuthenticatedActor actor,Guid tripId,long version,string key,
        TripAction request,CancellationToken ct)
    {
        Validate(actor,tripId,request.ReasonCode);
        if(request.Action!="cancel" || request.StartCode is not null || request.CaptainId is not null ||
            request.CancellationQuoteId is not {} quoteId || quoteId==Guid.Empty || version<1 ||
            key is null || !Regex.IsMatch(key,@"\A[!-~]{16,128}\z"))
            throw AppFault.Invalid("بيانات الإلغاء غير صالحة");
        var json=ContractJson.CreateOptions();
        var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new {tripId,version,request},json))));
        await using var tx=await new EfUnitOfWork(db).BeginAsync("idempotency:"+actor.Id+":"+Operation+":"+key,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(tripId)},0))",ct);
        // Acquire business locks before live identity/grant fences.
        var pending=await db.Set<DispatchOffer>().Where(o=>o.TripId==tripId && o.State==DispatchOfferState.Pending)
            .OrderBy(o=>o.Id).ToListAsync(ct);
        if(pending.Count>0)await fence.AcquireOffersAsync(tripId,pending.Select(o=>o.Id).Distinct().Order().ToArray(),ct);
        await fence.AcquireFleetAsync(ct);
        var expires=await Authorize(actor,tripId,"trp-01.transitionTrip",ct);
        var trip=await Owned(actor,tripId,ct);
        var previous=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(
            r=>r.ActorId==actor.Id && r.OperationId==Operation && r.Key==key,ct);
        if(previous is not null)
        {
            if(previous.RequestHash!=hash)throw new AppFault(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
            var response=JsonSerializer.Deserialize<Trip>(previous.AnswerAt(clock.GetUtcNow()),json)!;
            if(response.Id!=trip.Id || trip.Status!=TripLifecycleStatus.Cancelled || response.Version!=trip.Version ||
                trip.CancellationQuoteId!=quoteId)throw Conflict();
            if(clock.GetUtcNow()>=expires)throw InvalidSession();
            return response;
        }
        if(trip.Version!=version)throw AppFault.Version();
        if(!trip.CanCancelBeforeStart)throw Conflict();
        var quote=await db.Set<TripCancellationQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==quoteId &&
            q.TripId==tripId && q.ActorId==actor.Id,ct);
        if(quote is null || !quote.Allows(trip,actor.Id,actor.Role,request.ReasonCode!,policy.Id,policy.Version,clock.GetUtcNow()))
            throw new AppFault(409,"cancellation_quote_expired","عرض الإلغاء غير صالح؛ اطلب عرضاً جديداً");
        if(trip.CaptainId is {} captain)
        {
            var duty=(await new EfFleetDutyStore(db).ReadAsync(captain,ct)).Snapshot;
            if(duty.AssignedTrip!=tripId)throw Conflict();
            await fleet.StageCompletionAsync(captain,tripId,duty.Version,policy.PresenceLimit,ct);
        }
        var now=clock.GetUtcNow();
        if(now>=expires)throw InvalidSession();
        if(!quote.Allows(trip,actor.Id,actor.Role,request.ReasonCode!,policy.Id,policy.Version,now))
            throw new AppFault(409,"cancellation_quote_expired","انتهت صلاحية عرض الإلغاء");
        trip.CancelBeforeStart(version,quote,actor.Id,actor.Role,request.ReasonCode!,policy.Id,policy.Version,now);
        foreach(var offer in pending)offer.Supersede(offer.Version,now);
        // The ride never happened, so the rider may use the coupon again. The trip keeps the promised discount.
        if(trip.DiscountMinor>0)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({Nuqla.Application.Promotions.PromotionCatalogService.CatalogLock},0))",ct);
            await db.Set<Nuqla.Application.Promotions.CouponRedemption>().Where(r=>r.BookingId==tripId).ExecuteDeleteAsync(ct);
        }
        var fare=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==trip.QuoteId &&
            q.RiderId==trip.RiderId && q.ConsumedBookingId==trip.Id,ct);
        var presentation=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==trip.QuoteId,ct);
        var people=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==trip.RiderId || a.Id==trip.CaptainId).ToListAsync(ct);
        var assignment=await db.Set<TripAssignmentPresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.TripId==tripId&&p.OfferId==trip.OfferId,ct);
        var releases=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>r.TripId==trip.Id).OrderBy(r=>r.ReleasedVersion).ToListAsync(ct);
        var result=TripReadService.Project(trip,fare,presentation,people,assignment,releases);
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor.Id,Operation,key,hash,200,
            JsonSerializer.Serialize(result,json),now,now.AddDays(30)));
        if(clock.GetUtcNow()>=expires)throw InvalidSession();
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<TripLifecycle> Owned(AuthenticatedActor actor,Guid id,CancellationToken ct)=>
        await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==id && (actor.Role=="control" ||
            actor.Role=="rider" && t.RiderId==actor.Id || actor.Role=="captain" && t.CaptainId==actor.Id),ct)
        ??throw AppFault.Missing();

    private async Task<DateTimeOffset> Authorize(AuthenticatedActor actor,Guid tripId,string permission,CancellationToken ct)
    {
        if(actor.Role=="control")await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,permission,"trip",tripId,ct);
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var now=clock.GetUtcNow();var session=sessions.SingleOrDefault();
        if(accounts.SingleOrDefault() is not {Status:"active"} account || account.Role!=actor.Role ||
            session is null || session.RevokedAt is not null || session.UsedAt is not null ||
            session.CreatedAt>now || session.AccessExpiresAt<=now)throw InvalidSession();
        return session.AccessExpiresAt;
    }
    private void Validate(AuthenticatedActor actor,Guid tripId,string? reason)
    {
        if(actor.Id==Guid.Empty || actor.SessionId==Guid.Empty || actor.Role is not ("rider" or "captain" or "control"))
            throw AppFault.Forbidden();
        if(tripId==Guid.Empty || reason is null || !policy.Reasons.Contains(reason,StringComparer.Ordinal))
            throw AppFault.Invalid("سبب الإلغاء غير معتمد");
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Cancellation owns a clean transaction.");
        db.ChangeTracker.Clear();
    }
    private static AppFault Conflict()=>new(409,"invalid_trip_transition","لا يمكن إلغاء الرحلة في حالتها الحالية");
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
