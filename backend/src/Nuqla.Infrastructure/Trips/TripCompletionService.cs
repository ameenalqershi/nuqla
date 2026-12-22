using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Internal completion boundary. No public route or default
/// measurement/payment/eligibility policy. Final fare is not collected revenue.</summary>
public sealed class TripCompletionService(NuqlaDbContext db, TimeProvider clock,
    ITripCompletionAuthority authority, IFleetEligibilitySource eligibility, TimeSpan presenceLimit)
{
    public sealed record CompletionReceipt(Guid TripId, long Version, DateTimeOffset CompletedAt,
        long DistanceMeters, int DurationSeconds, long FinalFareMinor, long FinalCommissionMinor,
        Guid? EvidenceId, Guid? PolicyId, TripFareBasis FareBasis);

    public async Task<CompletionReceipt> CompleteAsync(AuthenticatedActor actor, Guid tripId,
        long expectedVersion, CancellationToken ct)
    {
        if (actor.Role != "captain" || actor.Id == Guid.Empty || actor.SessionId == Guid.Empty)
            throw AppFault.Forbidden();
        if (tripId == Guid.Empty || expectedVersion < 1 || presenceLimit <= TimeSpan.Zero)
            throw AppFault.Invalid("بيانات إكمال الرحلة غير صحيحة");
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Completion requires a clean owned transaction.");
        db.ChangeTracker.Clear();
        await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId), ct);
        var receipt=await StageCompleteAsync(actor,tripId,expectedVersion,ct);
        await tx.CommitAsync(ct);
        return receipt;
    }

    internal async Task<CompletionReceipt> StageCompleteAsync(AuthenticatedActor actor,Guid tripId,
        long expectedVersion,CancellationToken ct)
    {
        if(actor.Role!="captain"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(tripId==Guid.Empty||expectedVersion<1||presenceLimit<=TimeSpan.Zero)throw AppFault.Invalid("بيانات إكمال الرحلة غير صحيحة");
        await new TripDispatchParticipant(db,clock).RequireTripLockAsync(tripId,ct);
        await new PricingRepository(db).AcquireTariffLockAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))", ct);
        var accounts = await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id" = {actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions = await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id" = {actor.SessionId} AND "ActorId" = {actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var login = sessions.SingleOrDefault();
        if (accounts.SingleOrDefault() is not { Status: "active", Role: "captain" } || login is null)
            throw InvalidSession();
        CheckSession(login,clock.GetUtcNow());
        var trip = await db.Set<TripLifecycle>().SingleOrDefaultAsync(t => t.Id == tripId && t.CaptainId == actor.Id,ct)
            ?? throw AppFault.Missing();
        // Bounded internal retry: same preceding version and still-current owner.
        // Canonical public idempotency/replay is a separate contract gate.
        if (trip.Status == TripLifecycleStatus.Completed && trip.Version - 1 == expectedVersion)
            return Receipt(trip);
        if (trip.Version != expectedVersion) throw AppFault.Version();
        if (trip.Status != TripLifecycleStatus.InProgress)
            throw new AppFault(409,"invalid_trip_transition","الرحلة ليست قيد التنفيذ");
        var duties = new EfFleetDutyStore(db);
        await duties.RequireDispatchTransactionAsync(ct);
        var duty = (await duties.ReadAsync(actor.Id,ct)).Snapshot;
        if (duty.State != DutyState.Busy || duty.AssignedTrip != tripId || duty.VehicleId is not { } vehicle)
            throw new AppFault(409,"state_conflict","إسناد الرحلة غير صالح");
        // At the destination, a trustworthy meter prices the trip; an invalidated one
        // gives way to the booked estimate rather than trapping the trip.
        var evidence = await authority.ReadCompletionAsync(actor,tripId,expectedVersion,vehicle,ct);
        if (evidence is null)
            throw new AppFault(409,"state_conflict","لا يمكن إنهاء الرحلة هنا. تابع إلى الوجهة وموقعك مفعّل، أو تواصل مع الدعم");
        var tariff = await db.Set<FareTariff>().AsNoTracking().SingleOrDefaultAsync(t =>
            t.Id == trip.TariffId && t.Version == trip.TariffVersion,ct)
            ?? throw new AppFault(409,"state_conflict","تعرفة الرحلة غير متاحة");
        var now = clock.GetUtcNow();
        CheckSession(login,now);
        try
        {
            if (evidence.Metered is { } metered) trip.MarkCompleted(expectedVersion,actor.Id,metered,tariff,now);
            else trip.MarkCompletedAtEstimate(expectedVersion,actor.Id,evidence,now);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or OverflowException)
        { throw new AppFault(409,"state_conflict","بيانات إكمال الرحلة غير صالحة"); }
        // Same transaction and fleet lock; revoked/missing approval leaves
        // captain offline, never invents a new eligibility grant.
        var fleet = new FleetDispatchService(new EfFleetCatalogStore(db),duties,eligibility,clock);
        await fleet.StageCompletionAsync(actor.Id,tripId,duty.Version,presenceLimit,ct);
        CheckSession(login,clock.GetUtcNow());
        return Receipt(trip);
    }

    /// <summary>Control staff way out for a stuck in-progress trip: completes at exactly the
    /// booked estimate only when the authority finds the trip stuck (meter invalidated or the
    /// captain silent longer than the policy allows). Releases the captain's duty exactly as
    /// the captain's own completion does and writes an audit entry. Cash collection stays
    /// with the captain. Caller holds the trip lock and owns idempotency and the transaction;
    /// the staff member's city grant is checked here, after the business locks.</summary>
    internal async Task<CompletionReceipt> StageStaffCompleteAsync(AuthenticatedActor actor,Guid tripId,
        long expectedVersion,string reasonCode,CancellationToken ct)
    {
        if(actor.Role!="control"||actor.Id==Guid.Empty||actor.SessionId==Guid.Empty)throw AppFault.Forbidden();
        if(tripId==Guid.Empty||expectedVersion<1||presenceLimit<=TimeSpan.Zero)throw AppFault.Invalid("بيانات إكمال الرحلة غير صحيحة");
        await new TripDispatchParticipant(db,clock).RequireTripLockAsync(tripId,ct);
        await new PricingRepository(db).AcquireTariffLockAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))", ct);
        await new PostgresResourceAuthorization(db,clock).RequireAsync(actor,StaffPermission,"trip",tripId,ct);
        var trip=await db.Set<TripLifecycle>().SingleOrDefaultAsync(t=>t.Id==tripId,ct)??throw AppFault.Missing();
        if(trip.Version!=expectedVersion)throw AppFault.Version();
        if(trip.Status!=TripLifecycleStatus.InProgress||trip.CaptainId is not {} captain)
            throw new AppFault(409,"invalid_trip_transition","الرحلة ليست قيد التنفيذ");
        var duties=new EfFleetDutyStore(db);
        await duties.RequireDispatchTransactionAsync(ct);
        var duty=(await duties.ReadAsync(captain,ct)).Snapshot;
        if(duty.State!=DutyState.Busy||duty.AssignedTrip!=tripId)
            throw new AppFault(409,"state_conflict","إسناد الرحلة غير صالح");
        var evidence=await authority.ReadStuckAsync(tripId,expectedVersion,captain,ct)
            ?? throw new AppFault(409,"state_conflict","عدّاد الرحلة يعمل وموقع الكابتن حديث؛ لا يُنهي الموظف الرحلة إلا إذا تعطّل العدّاد أو انقطع موقع الكابتن");
        var now=clock.GetUtcNow();
        try{trip.MarkCompletedAtEstimate(expectedVersion,null,evidence,now);}
        catch(Exception ex) when(ex is InvalidOperationException or ArgumentException or OverflowException)
        {throw new AppFault(409,"state_conflict","بيانات إكمال الرحلة غير صالحة");}
        var fleet=new FleetDispatchService(new EfFleetCatalogStore(db),duties,eligibility,clock);
        await fleet.StageCompletionAsync(captain,tripId,duty.Version,presenceLimit,ct);
        db.Add(new AuditEntry(actor.Id,"trip.complete_at_estimate","trip",tripId,"inProgress",
            reasonCode+":"+trip.FinalFareMinor!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),now));
        return Receipt(trip);
    }
    internal const string StaffPermission="trp-01.transitionTrip";

    private static CompletionReceipt Receipt(TripLifecycle trip) =>
        new(trip.Id,trip.Version,trip.CompletedAt!.Value,trip.ActualDistanceMeters!.Value,
            trip.ActualDurationSeconds!.Value,trip.FinalFareMinor!.Value,trip.FinalCommissionMinor!.Value,
            trip.CompletionEvidenceId,trip.CompletionPolicyId,trip.FareBasis!.Value);

    private static void CheckSession(LoginSession login,DateTimeOffset now)
    {
        if (login.RevokedAt is not null || login.UsedAt is not null ||
            login.CreatedAt > now || login.AccessExpiresAt <= now) throw InvalidSession();
    }
    private static AppFault InvalidSession() =>
        new(401,"invalid_or_expired_token","انتهت الجلسة؛ سجّل الدخول مجددًا");
}
