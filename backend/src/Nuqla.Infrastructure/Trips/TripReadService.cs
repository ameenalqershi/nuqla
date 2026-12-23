using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Authorization;
using Nuqla.Infrastructure.Geography;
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
public sealed class TripReadService(NuqlaDbContext db,TimeProvider clock,Nuqla.Application.Payments.IPaymentGateway? gateway=null) : ITripTrackingAuthority
{
    // Resolve the actual owned trip under its lifecycle lock and current
    // account/session/resource grant fence. No tracking before assignment or
    // after termination; phase-specific target comes from the immutable trip.
    public async Task<TripTrackingScope?> ResolveAsync(AuthenticatedActor actor,Guid id,
        string operation,CancellationToken ct)
    {
        if(operation is not ("getTripLocation" or "getTripRoute"))throw AppFault.Forbidden();
        Validate(actor,id);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(id),ct);
        var (trip,session)=await ReadOwnedAsync(actor,id,"map-01."+operation,ct);
        if(trip.CaptainId is not {} captain || trip.AssignedAt is not {} assigned ||
            trip.PaymentMethodId!=InitialCashPolicy.MethodId ||
            trip.Status is not (TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving or
                TripLifecycleStatus.Arrived or TripLifecycleStatus.InProgress))
            return null;
        var target=trip.Status==TripLifecycleStatus.InProgress
            ?new GeoCoordinate(trip.DestinationLatitude,trip.DestinationLongitude)
            :new GeoCoordinate(trip.PickupLatitude,trip.PickupLongitude);
        CheckSession(session);
        return new(trip.Id,trip.RiderId,captain,trip.Version,assigned,true,target);
    }

    /// <summary>What happened to the trip, oldest first, for staff of its city.</summary>
    public async Task<TripStatusEventPage> EventsAsync(AuthenticatedActor actor,Guid id,string? cursor,int limit,CancellationToken ct)
    {
        if(actor.Role!="control")throw AppFault.Forbidden();
        var from=0;
        if(limit is <1 or >100||cursor is not null&&(!int.TryParse(cursor,System.Globalization.NumberStyles.None,null,out from)||from<1))throw AppFault.Invalid("مؤشر الصفحة غير صالح");
        var all=(await GetAsync(actor,id,"adm-02.getTripEvents",ct)).Timeline;
        return new(all.Skip(from).Take(limit).ToArray(),from+limit<all.Count?$"{from+limit}":null);
    }

    public Task<Trip> GetAsync(AuthenticatedActor actor,Guid id,CancellationToken ct)=>GetAsync(actor,id,"trp-01.getTrip",ct);
    private async Task<Trip> GetAsync(AuthenticatedActor actor,Guid id,string permission,CancellationToken ct)
    {
        Validate(actor,id);
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(id),ct);
        var (trip,session)=await ReadOwnedAsync(actor,id,permission,ct);
        var quote=await db.Set<StoredQuote>().AsNoTracking().SingleOrDefaultAsync(q=>q.Id==trip.QuoteId &&
            q.RiderId==trip.RiderId && q.ConsumedBookingId==trip.Id,ct);
        var snapshot=await db.Set<FareQuotePresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.QuoteId==trip.QuoteId,ct);
        var people=await db.Set<UserAccount>().AsNoTracking().Where(a=>a.Id==trip.RiderId ||
            a.Id==trip.CaptainId).ToListAsync(ct);
        var assignment=await db.Set<TripAssignmentPresentation>().AsNoTracking().SingleOrDefaultAsync(p=>p.TripId==id&&p.OfferId==trip.OfferId,ct);
        var releases=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>r.TripId==id)
            .OrderBy(r=>r.ReleasedVersion).ToListAsync(ct);
        var meter=await db.Set<TripMeter>().AsNoTracking().SingleOrDefaultAsync(m=>m.TripId==id,ct);
        var result=(await PaidAsync([Project(trip,quote,snapshot,people,assignment,releases,meter)],ct))[0];
        CheckSession(session);
        return result;
    }

    // Bounded collection read with stable booked-at/id ordering. Each page
    // projects its facts in one SQL statement; no per-trip locks after identity.
    public Task<TripPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,
        string? status,DateTimeOffset? from,DateTimeOffset? to,Guid? cityId,Guid? categoryId,
        Guid? paymentMethodId,Guid? riderId,Guid? captainId,CancellationToken ct)=>
        ListAsync(actor,cursor,limit,status,from,to,cityId,categoryId,paymentMethodId,riderId,captainId,null,ct);

    /// <summary>As above; <paramref name="text"/>, for staff, finds a trip by the start of its reference,
    /// the name or phone of its rider or captain, or the name of its pickup or destination.</summary>
    public async Task<TripPage> ListAsync(AuthenticatedActor actor,string? cursor,int limit,
        string? status,DateTimeOffset? from,DateTimeOffset? to,Guid? cityId,Guid? categoryId,
        Guid? paymentMethodId,Guid? riderId,Guid? captainId,string? text,CancellationToken ct)
    {
        Validate(actor,actor.Id);
        text=string.IsNullOrWhiteSpace(text)?null:text.Trim();
        if(text is {Length:>80})throw AppFault.Invalid("نص البحث طويل");
        if(text is not null&&actor.Role is "rider" or "captain")throw AppFault.Invalid("معايير البحث غير صالحة");
        if(limit is <1 or >100 || from>to || new[]{cityId,categoryId,paymentMethodId,riderId,captainId}.Any(x=>x==Guid.Empty))
            throw AppFault.Invalid("معايير البحث غير صالحة");
        TripLifecycleStatus? state=status switch
        {
            null=>null,"searching"=>TripLifecycleStatus.Searching,"assigned"=>TripLifecycleStatus.Assigned,
            "arriving"=>TripLifecycleStatus.Arriving,"arrived"=>TripLifecycleStatus.Arrived,
            "inProgress"=>TripLifecycleStatus.InProgress,"completed"=>TripLifecycleStatus.Completed,
            "cancelled"=>TripLifecycleStatus.Cancelled,"noShow"=>TripLifecycleStatus.NoShow,_=>throw AppFault.Invalid("حالة الرحلة غير صالحة")
        };
        Guid? anchor=null;
        if(cursor is not null)
        {
            if(!Guid.TryParseExact(cursor,"N",out var id)||id==Guid.Empty)throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            anchor=id;
        }
        if(actor.Role=="rider"&&riderId is {} r&&r!=actor.Id ||
           actor.Role=="captain"&&captainId is {} c&&c!=actor.Id)throw AppFault.Forbidden();
        const string permission="trp-01.listTrips";
        await using var tx=await new EfUnitOfWork(db).BeginAsync("trip-list:"+actor.Id,ct);
        var accounts=await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions=await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id"={actor.SessionId} AND "ActorId"={actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var session=sessions.SingleOrDefault();
        if(accounts.SingleOrDefault() is not {Status:"active"} account||account.Role!=actor.Role||session is null)
            throw InvalidSession();
        CheckSession(session);
        var query=db.Set<TripLifecycle>().AsNoTracking().Where(t=>t.PaymentMethodId==InitialCashPolicy.MethodId);
        if(actor.Role=="rider")query=query.Where(t=>t.RiderId==actor.Id);
        else if(actor.Role=="captain")query=query.Where(t=>t.CaptainId==actor.Id);
        else
        {
            if(!account.Permissions.Contains(permission,StringComparer.Ordinal))throw AppFault.Forbidden();
            var now=clock.GetUtcNow();
            var grants=StaffScope.Resources(db,actor.Id,permission,"trip",now);
            query=query.Where(t=>grants.Contains(t.Id));
        }
        if(state is {} st)query=query.Where(t=>t.Status==st);
        if(from is {} f)query=query.Where(t=>t.BookedAt>=f);
        if(to is {} end)query=query.Where(t=>t.BookedAt<=end);
        if(cityId is {} city)query=query.Where(t=>db.Set<ServiceZoneRow>().Any(z=>z.Id==t.ZoneId&&z.CityId==city));
        if(categoryId is {} cat)query=query.Where(t=>t.CategoryId==cat);
        if(paymentMethodId is {} method)query=query.Where(t=>t.PaymentMethodId==method);
        if(riderId is {} riderFilter)query=query.Where(t=>t.RiderId==riderFilter);
        if(captainId is {} captainFilter)query=query.Where(t=>t.CaptainId==captainFilter);
        if(text is not null)query=Matching(query,text);
        var authz=new PostgresResourceAuthorization(db,clock);
        if(anchor is {} previous)
        {
            var prior=await query.SingleOrDefaultAsync(t=>t.Id==previous,ct)??throw AppFault.Invalid("مؤشر الصفحة غير صالح");
            if(actor.Role=="control")await authz.RequireAsync(actor,permission,"trip",prior.Id,ct);
            query=query.Where(t=>t.BookedAt<prior.BookedAt||t.BookedAt==prior.BookedAt&&t.Id.CompareTo(prior.Id)<0);
        }
        var rows=await (from trip in query
            join quote in db.Set<StoredQuote>().AsNoTracking() on trip.QuoteId equals quote.Id into quotes
            from quote in quotes.DefaultIfEmpty()
            join presentation in db.Set<FareQuotePresentation>().AsNoTracking() on trip.QuoteId equals presentation.QuoteId into presentations
            from presentation in presentations.DefaultIfEmpty()
            join rider in db.Set<UserAccount>().AsNoTracking() on trip.RiderId equals rider.Id into riders
            from rider in riders.DefaultIfEmpty()
            join captain in db.Set<UserAccount>().AsNoTracking() on trip.CaptainId equals (Guid?)captain.Id into captains
            from captain in captains.DefaultIfEmpty()
            join assignment in db.Set<TripAssignmentPresentation>().AsNoTracking() on new {TripId=trip.Id,trip.OfferId} equals new {assignment.TripId,OfferId=(Guid?)assignment.OfferId} into assignments
            from assignment in assignments.DefaultIfEmpty()
            orderby trip.BookedAt descending,trip.Id descending
            select new {trip,quote,presentation,rider,captain,assignment}).Take(limit+1).ToListAsync(ct);
        var pageIds=rows.Take(limit).Select(r=>r.trip.Id).ToArray();
        var releaseRows=await db.Set<TripAssignmentRelease>().AsNoTracking().Where(r=>pageIds.Contains(r.TripId))
            .OrderBy(r=>r.ReleasedVersion).ToListAsync(ct);
        var meters=await db.Set<TripMeter>().AsNoTracking().Where(m=>pageIds.Contains(m.TripId)).ToDictionaryAsync(m=>m.TripId,ct);
        var items=new List<Trip>();
        foreach(var row in rows.Take(limit))
        {
            if(actor.Role=="control")await authz.RequireAsync(actor,permission,"trip",row.trip.Id,ct);
            if(row.quote is null||row.quote.RiderId!=row.trip.RiderId||row.quote.ConsumedBookingId!=row.trip.Id)
                throw Incomplete();
            var people=new[]{row.rider,row.captain}.OfType<UserAccount>().ToArray();
            items.Add(Project(row.trip,row.quote,row.presentation,people,row.assignment,releaseRows.Where(r=>r.TripId==row.trip.Id&&r.ReleasedVersion<=row.trip.Version).ToArray(),
                meters.GetValueOrDefault(row.trip.Id)));
        }
        items=await PaidAsync(items,ct);
        CheckSession(session);
        return new(items,rows.Count>limit?rows[limit-1].trip.Id.ToString("N"):null);
    }

    /// <summary>The trips whose reference starts with the typed letters (as the apps show it, with or without
    /// «#NU-»), or whose rider, captain, pickup or destination has the typed words in its name, or whose
    /// rider or captain has the typed digits in their phone.</summary>
    private IQueryable<TripLifecycle> Matching(IQueryable<TripLifecycle> trips,string text)
    {
        var pattern="%"+text.Replace("\\","\\\\").Replace("%","\\%").Replace("_","\\_")+"%";
        var bare=text.TrimStart('#').Trim();
        if(bare.StartsWith("NU-",StringComparison.OrdinalIgnoreCase))bare=bare[3..];
        bare=bare.Replace("-","").ToLowerInvariant();
        var reference=bare.Length>=4&&bare.All(char.IsAsciiHexDigit)?bare:"none";
        var digits=new string(text.Where(char.IsAsciiDigit).ToArray());
        var phone=digits.Length>=6&&text.All(c=>char.IsAsciiDigit(c)||c is '+' or ' ' or '-')?"%"+digits+"%":"none";
        var people=db.Set<UserAccount>().AsNoTracking()
            .Where(u=>EF.Functions.ILike(u.FullName,pattern,"\\")||EF.Functions.Like(u.Phone,phone)).Select(u=>u.Id);
        var places=db.Set<FareQuotePresentation>().AsNoTracking()
            .Where(p=>EF.Functions.ILike(p.PickupLabel,pattern,"\\")||EF.Functions.ILike(p.DestinationLabel,pattern,"\\"))
            .Select(p=>p.QuoteId);
        return trips.Where(t=>t.Id.ToString().Replace("-","").StartsWith(reference)||people.Contains(t.RiderId)||
            t.CaptainId!=null&&people.Contains(t.CaptainId.Value)||places.Contains(t.QuoteId));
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
        if(await FareAsync(id,ct) is {Status:PaymentStatus.Succeeded} paid&&trip.FinalFareMinor is {} fare)
        {
            var tip=await db.Set<PaymentOperation>().AsNoTracking().Where(p=>p.TripId==id&&p.Kind==PaymentKind.Tip&&p.Status==PaymentStatus.Succeeded).SumAsync(p=>p.AmountMinor,ct);
            CheckSession(session);
            return new TripReceipt(id,"NU-R-"+id.ToString("N"),new(fare,"YER"),new(0,"YER"),new(tip,"YER"),
                new(trip.AppliedDiscountMinor,"YER"),new(paid.AmountMinor+tip,"YER"),Method(paid.ProviderId),paid.UpdatedAt);
        }
        if(trip.Status!=TripLifecycleStatus.Completed||trip.PaymentMethodId!=InitialCashPolicy.MethodId||
            trip.CashConfirmedAt is not {} confirmed||trip.FinalFareMinor is not {} amount||
            trip.FinalCommissionMinor is not {} commission||amount<=0||commission<0||commission>amount||
            trip.CompletedAt is null||confirmed<trip.CompletedAt||
            await db.Set<PaymentOperation>().AnyAsync(p=>p.TripId==id&&p.Kind==PaymentKind.Fare&&p.Status!=PaymentStatus.Failed,ct))
            throw new AppFault(409,"state_conflict","إيصال التحصيل النقدي غير متاح");
        // This path is restricted to the plain cash completion policy:
        // there is no tip, waiting surcharge or external collection.
        CheckSession(session);
        return new TripReceipt(id,"NU-R-"+id.ToString("N"),new(amount,"YER"),
            new(0,"YER"),new(0,"YER"),new(trip.AppliedDiscountMinor,"YER"),new(trip.AmountDueMinor!.Value,"YER"),
            new(InitialCashPolicy.MethodId,"cash","نقداً",true),confirmed);
    }

    /// <summary>What one finished cash trip left the captain. The company bears any coupon discount,
    /// so the net never depends on it.</summary>
    public async Task<TripFinancialSummary> GetFinancialSummaryAsync(AuthenticatedActor actor,Guid id,CancellationToken ct)
    {
        Validate(actor,id);
        if(actor.Role is not ("captain" or "control"))throw AppFault.Forbidden();
        await using var tx=await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(id),ct);
        var (trip,session)=await ReadOwnedAsync(actor,id,"fin-01.getTripFinancialSummary",ct);
        if(trip.Status!=TripLifecycleStatus.Completed||trip.PaymentMethodId!=InitialCashPolicy.MethodId||
            trip.FinalFareMinor is not {} fare||trip.FinalCommissionMinor is not {} commission||
            trip.ActualDistanceMeters is not {} distance||trip.ActualDurationSeconds is not {} duration)
            throw new AppFault(409,"state_conflict","الملخص المالي يظهر بعد انتهاء الرحلة");
        CheckSession(session);
        return new(id,new(fare,"YER"),new(commission,"YER"),new(fare-commission,"YER"),
            new(trip.CashConfirmedAt is null?0:trip.AmountDueMinor!.Value,"YER"),distance,duration);
    }

    /// <summary>A fare paid electronically replaces the cash the trip was booked with.</summary>
    private async Task<List<Trip>> PaidAsync(List<Trip> trips,CancellationToken ct)
    {
        var waiting=trips.Where(t=>t.Status=="completed"&&t.PaymentStatus=="pending").Select(t=>t.Id).ToArray();
        if(waiting.Length==0)return trips;
        var paid=await db.Set<PaymentOperation>().AsNoTracking().Where(p=>waiting.Contains(p.TripId)&&p.Kind==PaymentKind.Fare&&p.Status==PaymentStatus.Succeeded)
            .Select(p=>new{p.TripId,p.ProviderId,p.AmountMinor,Back=db.Set<PaymentOperation>().Where(r=>r.ParentId==p.Id&&r.Status==PaymentStatus.Succeeded).Sum(r=>r.AmountMinor)}).ToDictionaryAsync(p=>p.TripId,ct);
        return trips.Select(t=>paid.TryGetValue(t.Id,out var p)?t with{PaymentMethod=Method(p.ProviderId),PaymentStatus=p.Back>=p.AmountMinor?"refunded":"succeeded"}:t).ToList();
    }
    private Task<PaymentOperation?> FareAsync(Guid trip,CancellationToken ct)=>db.Set<PaymentOperation>().AsNoTracking()
        .SingleOrDefaultAsync(p=>p.TripId==trip&&p.Kind==PaymentKind.Fare&&p.Status!=PaymentStatus.Failed,ct);
    private PaymentMethod Method(Guid provider)
    {
        if(provider==Nuqla.Infrastructure.Payments.PaymentSettlement.WalletProvider)
            return new(provider,"wallet",gateway?.Mode=="sandbox"?"محفظة نقلة (تجريبية)":"محفظة نقلة",true);
        var name=gateway?.Providers.FirstOrDefault(p=>p.Id==provider)?.Name??"دفع إلكتروني";
        return new(provider,"provider",name,true,provider,name);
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
        IReadOnlyList<UserAccount> people,TripAssignmentPresentation? assignment=null,IReadOnlyList<TripAssignmentRelease>? releases=null,
        TripMeter? meter=null)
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
        foreach(var release in releases??[])
        {
            timeline.Add(new("assigned",release.AssignedAt));
            timeline.Add(new("searching",release.ReleasedAt,"assignment_released"));
        }
        if(trip.AssignedAt is {} assigned)timeline.Add(new("assigned",assigned));
        if(trip.Status==TripLifecycleStatus.Arriving)timeline.Add(new("arriving",trip.UpdatedAt));
        if(trip.ArrivedAt is {} arrived)timeline.Add(new("arrived",arrived));
        if(trip.StartedAt is {} started)timeline.Add(new("inProgress",started));
        // The meter crossed a GPS gap by billing the straight line between two fixes.
        if(meter is {BridgedGaps:>0,LastGapBridgedAt:{} bridged}&&meter.TripId==trip.Id)
            timeline.Add(new("inProgress",bridged,"meter_gap_bridged"));
        if(trip.CompletedAt is {} completed)
            timeline.Add(new("completed",completed,trip.FareBasis==TripFareBasis.Estimated?"estimated_fare":null));
        if(trip.CancelledAt is {} cancelled)timeline.Add(new("cancelled",cancelled));
        if(trip.Status==TripLifecycleStatus.NoShow)timeline.Add(new("noShow",trip.UpdatedAt));
        var status=trip.Status switch
        {
            TripLifecycleStatus.Searching=>"searching",
            TripLifecycleStatus.Assigned=>"assigned",
            TripLifecycleStatus.Arriving=>"arriving",
            TripLifecycleStatus.Arrived=>"arrived",
            TripLifecycleStatus.InProgress=>"inProgress",
            TripLifecycleStatus.Completed=>"completed",
            TripLifecycleStatus.Cancelled=>"cancelled",
            TripLifecycleStatus.NoShow=>"noShow",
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
            ArrivedAt:trip.ArrivedAt,StartedAt:trip.StartedAt,CancellationReasonCode:trip.Status==TripLifecycleStatus.NoShow?"rider_no_show_reported":trip.CancellationReasonCode,
            Discount:trip.AppliedDiscountMinor>0?new Money(trip.AppliedDiscountMinor,"YER"):null,
            FareBasis:trip.FareBasis switch{TripFareBasis.Metered=>"metered",TripFareBasis.Estimated=>"estimated",_=>null});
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
