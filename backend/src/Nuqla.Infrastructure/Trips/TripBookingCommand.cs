using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Persistence;
using StoredQuote=Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Qualified cash booking candidate. Provider resolution is outside
/// write transactions; replay and the new booking are both reauthorized.
/// A rider lock serializes distinct requests and the quote, trip and replay
/// response commit together. Does not claim a captain has been reserved.</summary>
public sealed class TripBookingCommand(NuqlaDbContext db,TimeProvider clock,
    ITripBookingParticipant participant,ITripBookingPaymentAuthority payments,
    CoordinatedFareContextResolver resolver,IFareRequestPolicyAuthority policy,FareRequestLimits limits)
{
    private const string Operation="bookTrip";
    public async Task<Trip> ExecuteAsync(AuthenticatedActor actor,string key,BookingRequest request,CancellationToken ct)
    {
        if(actor.Role!="rider" || actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(request.QuoteId==Guid.Empty || request.Pickup is null || request.Destination is null ||
            request.PaymentMethodId!=InitialCashPolicy.MethodId || !Regex.IsMatch(key,@"\A[!-~]{16,128}\z"))
            throw AppFault.Invalid("بيانات الحجز النقدي غير صحيحة");
        if((request.CouponCode is null)!=(request.CouponDiscount is null)||request.CouponCode is {} code&&
            (string.IsNullOrWhiteSpace(code)||code.Length>128||request.CouponDiscount is not {Currency:"YER",MinorUnits:>0}))
            throw AppFault.Invalid("بيانات القسيمة غير صحيحة");
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Booking owns a clean transaction.");
        db.ChangeTracker.Clear();
        var json=ContractJson.CreateOptions();
        var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request,json))));
        var lockKey="idempotency:"+actor.Id+":"+Operation+":"+key;
        async Task<Trip?> Replay()
        {
            var record=await db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(
                r=>r.ActorId==actor.Id && r.OperationId==Operation && r.Key==key,ct);
            if(record is null)return null;
            if(record.RequestHash!=hash)throw new AppFault(409,"idempotency_conflict","استُخدم مفتاح الطلب لبيانات مختلفة");
            var response=JsonSerializer.Deserialize<Trip>(record.AnswerAt(clock.GetUtcNow()),json)
                ??throw new InvalidOperationException("Booking replay missing response.");
            if(response.RiderId!=actor.Id || !await db.Set<TripLifecycle>().AnyAsync(t=>t.Id==response.Id && t.RiderId==actor.Id,ct))
                throw AppFault.Missing();
            return response;
        }
        async Task<UserAccount> LiveRider()
        {
            if(!await payments.IsCashMethodAllowedAsync(actor,request.PaymentMethodId,ct))throw AppFault.Forbidden();
            return await db.Set<UserAccount>().AsNoTracking().SingleAsync(a=>a.Id==actor.Id,ct);
        }
        // Cheap authorized replay before calling any maps provider.
        await using(var read=await new EfUnitOfWork(db).BeginAsync(lockKey,ct))
        {
            var profile=await LiveRider();
            if(await Replay() is {} previous)return previous;
            if(string.IsNullOrWhiteSpace(profile.FullName))throw AppFault.Invalid("أكمل الاسم في الملف الشخصي أولاً");
        }
        var quote=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==request.QuoteId && q.RiderId==actor.Id,ct)
            ??throw AppFault.Missing();
        if(quote.ConsumedBookingId is not null || quote.ExpiresAt<=clock.GetUtcNow())
        {
            // A concurrent identical request may have committed since preflight.
            await using var check=await new EfUnitOfWork(db).BeginAsync(lockKey,ct);
            await LiveRider();
            if(await Replay() is {} completed)return completed;
            throw new AppFault(409,"quote_expired","عرض السعر منتهي أو مستخدم");
        }
        var snapshot=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==quote.Id,ct);
        if(snapshot is null || quote.RouteEvidence is null ||
            quote.PickupId!=request.Pickup.Id || quote.DestinationId!=request.Destination.Id)
            throw new AppFault(409,"quote_unavailable","بيانات عرض السعر غير متطابقة");
        var fareRequest=new FareRequest(request.Pickup,request.Destination,quote.CategoryId);
        var currentPolicy=await policy.ResolveAsync(actor,fareRequest,ct);
        if(currentPolicy.Passengers<1 || currentPolicy.Passengers>quote.Seats)
            throw new AppFault(409,"quote_unavailable","تغيرت سعة المركبة");
        var current=await resolver.ResolveAsync(actor,fareRequest,currentPolicy.Passengers,currentPolicy.PeakApplies,
            limits.MaximumRouteAge,limits.PresenceLimit,limits.ScanLimit,ct);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(lockKey,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripBookingTransaction.LockKey(actor.Id)},0))",ct);
        var rider=await LiveRider();
        if(await Replay() is {} duplicate)return duplicate;
        if(string.IsNullOrWhiteSpace(rider.FullName))throw AppFault.Invalid("أكمل الاسم في الملف الشخصي أولاً");
        if(await db.Set<TripLifecycle>().AnyAsync(t=>t.RiderId==actor.Id &&
            (t.Status==TripLifecycleStatus.Searching || t.Status==TripLifecycleStatus.Assigned ||
             t.Status==TripLifecycleStatus.Arriving || t.Status==TripLifecycleStatus.Arrived ||
             t.Status==TripLifecycleStatus.InProgress),ct))
            throw new AppFault(409,"active_trip_exists","لديك رحلة نشطة بالفعل");
        // Revalidate the immutable price against the original distance/time and
        // current peak decision using the booked tariff, not client pricing.
        var tariff=await db.Set<FareTariff>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==quote.TariffId && t.Version==quote.TariffVersion,ct)
            ??throw new AppFault(409,"quote_unavailable","التعرفة غير متاحة");
        var expected=FareCalculator.Issue(actor.Id,quote.PickupId,quote.DestinationId,quote.ZoneId,
            quote.CategoryId,quote.Seats,quote.DistanceMeters,quote.DurationSeconds,currentPolicy.PeakApplies,
            tariff,quote.IssuedAt,quote.ExpiresAt-quote.IssuedAt);
        if(expected.AmountMinorUnits!=quote.AmountMinorUnits || expected.CommissionMinorUnits!=quote.CommissionMinorUnits)
            throw new AppFault(409,"quote_unavailable","تغيرت سياسة الأجرة؛ اطلب عرضاً جديداً");
        var trip=request.CouponCode is {} coupon
            ?await participant.StageCouponBookingAsync(actor,Guid.NewGuid(),quote.Id,request.PaymentMethodId,
                current.Fare,limits.MaximumRouteAge,coupon.Trim(),request.CouponDiscount!.MinorUnits,ct)
            :await participant.StagePlainBookingAsync(actor,Guid.NewGuid(),quote.Id,request.PaymentMethodId,
                current.Fare,limits.MaximumRouteAge,ct);
        if(current.Fare.AvailabilityValidUntil is not {} deadline || deadline<=clock.GetUtcNow())
            throw new AppFault(409,"quote_unavailable","انتهت صلاحية التوفر");
        var consumed=db.Set<StoredQuote>().Local.Single(q=>q.Id==quote.Id);
        var result=TripReadService.Project(trip,consumed,snapshot,[rider]);
        var now=clock.GetUtcNow();
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor.Id,Operation,key,hash,200,
            JsonSerializer.Serialize(result,json),now,now.AddDays(30)));
        await LiveRider();
        if(deadline<=clock.GetUtcNow())throw new AppFault(409,"quote_unavailable","انتهت صلاحية التوفر");
        await tx.CommitAsync(ct);
        return result;
    }
}
