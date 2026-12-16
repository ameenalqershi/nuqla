using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;
using StoredQuote=Nuqla.Domain.Pricing.FareQuote;
using WireQuote=Nuqla.Contracts.V1.FareQuote;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Exact participant or scoped control read. No external maps calls,
/// guessed addresses, phone disclosure or fake timeline/vehicle information.
/// Historical incomplete snapshots are rejected rather than manufactured.</summary>
public sealed class TripReadService(NuqlaDbContext db,TimeProvider clock)
{
    public async Task<Trip> GetAsync(AuthenticatedActor actor,Guid id,CancellationToken ct)
    {
        Validate(actor,id);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(id),ct);
        var (trip,session)=await ReadOwnedAsync(actor,id,"trp-01.getTrip",ct);
        var quote=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==trip.QuoteId &&
            q.RiderId==trip.RiderId && q.ConsumedBookingId==trip.Id,ct);
        var snapshot=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==trip.QuoteId,ct);
        var people=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==trip.RiderId ||
            a.Id==trip.CaptainId).ToListAsync(ct);
        var assignment=await db.Set<TripAssignmentPresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.TripId==id,ct);
        var result=Project(trip,quote,snapshot,people,assignment);
        CheckSession(session);
        return result;
    }

    // A receipt is a distinct protected resource operation. It attests to
    // cash reported received by the captain, never a provider settlement.
    public async Task<TripReceipt> GetCashReceiptAsync(AuthenticatedActor actor,Guid id,CancellationToken ct)
    {
        Validate(actor,id);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(id),ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({Nuqla.Infrastructure.Payments.PaymentService.LockKey},0))",ct);
        var (trip,session)=await ReadOwnedAsync(actor,id,"trp-02.getReceipt",ct);
        if(trip.Status!=TripLifecycleStatus.Completed||trip.PaymentMethodId!=InitialCashPolicy.MethodId||
            trip.CashConfirmedAt is not {} confirmed||trip.FinalFareMinor is not {} amount||
            trip.FinalCommissionMinor is not {} commission||amount<=0||commission<0||commission>amount||
            trip.CompletedAt is null||confirmed<trip.CompletedAt||
            await db.Set<PaymentOperation>().AnyAsync(p=>p.TripId==id&&p.Kind==PaymentKind.Fare&&p.Status!=PaymentStatus.Failed,ct)||
            await db.Set<Nuqla.Application.Promotions.QuotedCoupon>().AnyAsync(q=>q.QuoteId==trip.QuoteId,ct))
            throw new AppFault(409,"state_conflict","إيصال التحصيل النقدي غير متاح");
        // This path is restricted to the plain cash completion policy:
        // there is no tip, waiting surcharge, coupon or external collection.
        CheckSession(session);
        return new TripReceipt(id,"NU-R-"+id.ToString("N"),new(amount,"YER"),
            new(0,"YER"),new(0,"YER"),new(0,"YER"),new(amount,"YER"),
            new(InitialCashPolicy.MethodId,"cash","نقداً",true),confirmed);
    }

    private void Validate(AuthenticatedActor actor,Guid id)
    {
        if(actor.Role is not ("rider" or "captain" or "control") ||
            actor.Id==Guid.Empty || actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(id==Guid.Empty)throw AppFault.Invalid("معرف الرحلة غير صحيح");
        if(db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Trip read owns a clean transaction.");
    }

    private async Task<(TripLifecycle Trip,LoginSession Session)> ReadOwnedAsync(
        AuthenticatedActor actor,Guid id,string permission,CancellationToken ct)
    {
        if(actor.Role=="control")
            await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,permission,"trip",id,ct);
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var session=sessions.SingleOrDefault();
        if(accounts.SingleOrDefault() is not {Status:"active"} account || account.Role!=actor.Role || session is null)
            throw InvalidSession();
        CheckSession(session);
        var trip=await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t=>t.Id==id &&
            (actor.Role=="control" || actor.Role=="rider" && t.RiderId==actor.Id ||
                actor.Role=="captain" && t.CaptainId==actor.Id),ct)??throw AppFault.Missing();
        CheckSession(session);
        return (trip,session);
    }

    internal static Trip Project(TripLifecycle trip,StoredQuote? quote,FareQuotePresentation? snapshot,
        IReadOnlyList<UserAccount> people,TripAssignmentPresentation? assignment=null)
    {
        if(quote is null || snapshot is null || quote.RouteEvidence is not {} route ||
            trip.PaymentMethodId!=InitialCashPolicy.MethodId || quote.CategoryId!=trip.CategoryId ||
            quote.TariffVersion!=trip.TariffVersion || quote.AmountMinorUnits!=trip.QuotedFareMinor ||
            quote.PickupId!=trip.PickupId || quote.DestinationId!=trip.DestinationId ||
            route.PickupLatitude!=trip.PickupLatitude || route.PickupLongitude!=trip.PickupLongitude ||
            route.DestinationLatitude!=trip.DestinationLatitude || route.DestinationLongitude!=trip.DestinationLongitude)
            throw Incomplete();
        TripParty Party(Guid person,string role)
        {
            var profile=people.SingleOrDefault(a=>a.Id==person && a.Role==role);
            if(profile is null || string.IsNullOrWhiteSpace(profile.FullName))throw Incomplete();
            return new(person,profile.FullName);
        }
        var rider=Party(trip.RiderId,"rider");
        var captain=trip.CaptainId is {} captainId?Party(captainId,"captain"):null;
        TripVehicle? vehicle=null;
        if(assignment is not null)
        {
            if(assignment.TripId!=trip.Id||assignment.OfferId!=trip.OfferId||assignment.CaptainId!=trip.CaptainId||
                assignment.CategoryId!=trip.CategoryId||assignment.AssignedAt!=trip.AssignedAt||
                assignment.CategoryName!=snapshot.CategoryName||assignment.Seats<trip.Passengers)throw Incomplete();
            vehicle=new(assignment.Make,assignment.Model,assignment.Color,assignment.Plate,
                assignment.CategoryName,assignment.Seats);
        }
        // Known durable timestamps only. Previously unrecorded intermediate
        // arriving events cannot be reconstructed once the state advances.
        var timeline=new List<TripStatusEvent>{new("searching",trip.BookedAt)};
        if(trip.AssignedAt is {} assigned)timeline.Add(new("assigned",assigned));
        if(trip.Status==TripLifecycleStatus.Arriving)timeline.Add(new("arriving",trip.UpdatedAt));
        if(trip.ArrivedAt is {} arrived)timeline.Add(new("arrived",arrived));
        if(trip.StartedAt is {} started)timeline.Add(new("inProgress",started));
        if(trip.CompletedAt is {} completed)timeline.Add(new("completed",completed));
        if(trip.CancelledAt is {} cancelled)timeline.Add(new("cancelled",cancelled));
        var status=trip.Status switch
        {
            TripLifecycleStatus.Searching=>"searching",
            TripLifecycleStatus.Assigned=>"assigned",
            TripLifecycleStatus.Arriving=>"arriving",
            TripLifecycleStatus.Arrived=>"arrived",
            TripLifecycleStatus.InProgress=>"inProgress",
            TripLifecycleStatus.Completed=>"completed",
            TripLifecycleStatus.Cancelled=>"cancelled",
            _=>throw Incomplete()
        };
        var wireQuote=new WireQuote(quote.Id,quote.CategoryId,snapshot.CategoryName,quote.Seats,
            new Money(quote.AmountMinorUnits,"YER"),quote.DistanceMeters,quote.DurationSeconds,
            snapshot.PickupEtaMinSeconds,snapshot.PickupEtaMaxSeconds,true,quote.ExpiresAt,quote.TariffVersion);
        // Full UUID-derived reference is collision-free and stable, not a
        // synthetic short number that might refer to another trip.
        return new Trip(trip.Id,"NU-"+trip.Id.ToString("N"),trip.RiderId,rider,
            new PaymentMethod(InitialCashPolicy.MethodId,"cash","نقداً",true),timeline,trip.BookedAt,status,
            new Address(trip.PickupId,snapshot.PickupLabel,snapshot.PickupAddress,new(trip.PickupLatitude,trip.PickupLongitude)),
            new Address(trip.DestinationId,snapshot.DestinationLabel,snapshot.DestinationAddress,new(trip.DestinationLatitude,trip.DestinationLongitude)),
            wireQuote,trip.CashConfirmedAt is null?"pending":"succeeded",trip.Version,trip.UpdatedAt,
            CaptainId:trip.CaptainId,Captain:captain,Vehicle:vehicle,CompletedAt:trip.CompletedAt,
            FinalFare:trip.FinalFareMinor is {} fare?new Money(fare,"YER"):null,
            ActualDistanceMeters:trip.ActualDistanceMeters,ActualDurationSeconds:trip.ActualDurationSeconds,
            ArrivedAt:trip.ArrivedAt,StartedAt:trip.StartedAt,CancellationReasonCode:trip.CancellationReasonCode);
    }
    private void CheckSession(LoginSession s)
    {
        var now=clock.GetUtcNow();
        if(s.RevokedAt is not null || s.UsedAt is not null || s.CreatedAt>now || s.AccessExpiresAt<=now)
            throw InvalidSession();
    }
    private static AppFault Incomplete()=>new(409,"state_conflict","بيانات الرحلة الموثوقة غير مكتملة");
    private static AppFault InvalidSession()=>new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
