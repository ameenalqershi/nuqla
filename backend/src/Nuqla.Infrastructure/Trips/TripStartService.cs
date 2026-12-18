using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Application.Fleet;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Fleet;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Trips;

/// <summary>Explicit internal service; no default secret or policy, no public
/// registration. Secret must be stable, provisioned separately from database.
/// Code never stored in plaintext, a receipt, or an idempotency payload.</summary>
public sealed class TripStartService
{
    private readonly NuqlaDbContext db;
    private readonly TimeProvider clock;
    private readonly byte[] key;
    private readonly TimeSpan lifetime;
    private readonly int attemptLimit;

    public TripStartService(NuqlaDbContext db, TimeProvider clock, byte[] secret,
        TimeSpan lifetime, int attemptLimit)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Length < 32 || lifetime < TimeSpan.FromMinutes(1) ||
            lifetime > TimeSpan.FromMinutes(15) || attemptLimit is < 1 or > 10)
            throw new ArgumentException("Explicit start-code policy and secret required.");
        this.db = db; this.clock = clock; key = secret.ToArray();
        this.lifetime = lifetime; this.attemptLimit = attemptLimit;
    }

    public sealed class IssuedCode(string code, DateTimeOffset expiresAt)
    {
        public string Code { get; } = code;
        public DateTimeOffset ExpiresAt { get; } = expiresAt;
        public override string ToString() => "Trip start code [redacted]";
    }

    public sealed record StartResult(bool Started, string? Error, long Version);

    // One deterministic six-digit code per nonce and trip revision, protected
    // by the deployment secret. Database disclosure alone cannot derive it.
    private string Code(TripStartChallenge c)
    {
        var input = Encoding.UTF8.GetBytes("nuqla-trip-start-v1:" + c.TripId.ToString("N") +
            ":" + c.TripVersion.ToString(CultureInfo.InvariantCulture) + ":" + Convert.ToHexString(c.Nonce));
        var digest = HMACSHA256.HashData(key, input);
        return (System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(digest) % 1000000)
            .ToString("D6", CultureInfo.InvariantCulture);
    }

    public async Task<IssuedCode> IssueAsync(AuthenticatedActor actor, Guid tripId, CancellationToken ct)
    {
        Validate(actor, tripId, "rider");
        RequireCleanContext();
        await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId), ct);
        var session = await RequireSession(actor, ct);
        var trip = await db.Set<TripLifecycle>().SingleOrDefaultAsync(t => t.Id == tripId && t.RiderId == actor.Id, ct)
            ?? throw AppFault.Missing();
        RequireArrived(trip);
        var now = clock.GetUtcNow();
        RequireCurrent(session, now);
        var c = await db.Set<TripStartChallenge>().SingleOrDefaultAsync(x => x.TripId == tripId, ct);
        if (c is null)
        {
            c = new(tripId, trip.Version, RandomNumberGenerator.GetBytes(32), now, lifetime, attemptLimit);
            db.Add(c);
        }
        else
        {
            // Wrong codes are never forgiven, or the six digits could be guessed; the trip can still be cancelled.
            if (c.Exhausted)
                throw new AppFault(409, "state_conflict", "تجاوزت محاولات رمز الانطلاق الحد المسموح؛ ألغِ الرحلة واطلب رحلة جديدة");
            if (c.ConsumedAt is not null || c.TripVersion != trip.Version)
                throw new AppFault(409, "state_conflict", "رمز الانطلاق غير متاح");
            if (now >= c.ExpiresAt)
                c.Renew(trip.Version, RandomNumberGenerator.GetBytes(32), now, lifetime);
            else if (!c.IsUsable(trip.Version, now))
                throw new AppFault(409, "state_conflict", "رمز الانطلاق غير متاح");
        }
        var result = new IssuedCode(Code(c), c.ExpiresAt);
        RequireCurrent(session, clock.GetUtcNow());
        await tx.CommitAsync(ct);
        return result;
    }

    /// <summary>Commit failed attempts as outcomes, not exceptions that would
    /// roll back the attempt counter. Successful consumption and trip update
    /// commit together. Caller must not wrap in another transaction.</summary>
    public async Task<StartResult> StartAsync(AuthenticatedActor actor, Guid tripId,
        long expectedVersion, string? suppliedCode, CancellationToken ct)
    {
        Validate(actor, tripId, "captain");
        RequireCleanContext();
        if (expectedVersion < 1 || suppliedCode is null ||
            suppliedCode.Length != 6 || suppliedCode.Any(ch => ch is < '0' or > '9'))
            throw AppFault.Invalid("بيانات بدء الرحلة غير صحيحة");
        await using var tx = await new EfUnitOfWork(db).BeginAsync(TripTransaction.LockKey(tripId), ct);
        var result=await StageStartAsync(actor,tripId,expectedVersion,suppliedCode,ct);
        await tx.CommitAsync(ct);
        return result;
    }

    // Caller holds the trip lock and owns the exact response/failed attempt
    // transaction. No nested commit and no plaintext code in replay storage.
    internal async Task<StartResult> StageStartAsync(AuthenticatedActor actor,Guid tripId,
        long expectedVersion,string? suppliedCode,CancellationToken ct)
    {
        Validate(actor,tripId,"captain");
        if(expectedVersion<1||suppliedCode is null||suppliedCode.Length!=6||suppliedCode.Any(ch=>ch is <'0' or >'9'))
            throw AppFault.Invalid("بيانات بدء الرحلة غير صحيحة");
        await new TripDispatchParticipant(db,clock).RequireTripLockAsync(tripId,ct);
        // Preserve trip -> fleet -> live account/session lock ordering.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({FleetTransaction.LockKey}, 0))", ct);
        var session = await RequireSession(actor, ct);
        var trip = await db.Set<TripLifecycle>().SingleOrDefaultAsync(t => t.Id == tripId && t.CaptainId == actor.Id, ct)
            ?? throw AppFault.Missing();
        if (trip.Version != expectedVersion) throw AppFault.Version();
        RequireArrived(trip);
        var duty = (await new EfFleetDutyStore(db).ReadAsync(actor.Id, ct)).Snapshot;
        if (duty.State != DutyState.Busy || duty.AssignedTrip != tripId || duty.VehicleId is null)
            throw new AppFault(409, "state_conflict", "إسناد الرحلة غير صالح");
        var c = await db.Set<TripStartChallenge>().SingleOrDefaultAsync(x => x.TripId == tripId, ct);
        var now = clock.GetUtcNow();
        RequireCurrent(session, now);
        if (c is null || c.Exhausted || c.ConsumedAt is not null || c.TripVersion != trip.Version || now < c.IssuedAt)
            return new(false, "start_code_invalid", trip.Version);
        if (now >= c.ExpiresAt) return new(false, "start_code_expired", trip.Version);
        var correct = CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Code(c)), Encoding.ASCII.GetBytes(suppliedCode));
        if (!correct)
        {
            c.Fail(trip.Version, now);
            return new(false, "start_code_invalid", trip.Version);
        }
        c.Consume(trip.Version, now);
        trip.MarkStarted(expectedVersion, actor.Id, now);
        return new(true, null, trip.Version);
    }

    // A public start replay fingerprint must be keyed: a database reader
    // cannot brute-force the six digit code from an ordinary SHA-256 hash.
    internal string Fingerprint(ReadOnlySpan<byte> canonicalRequest)
    {
        var domain=Encoding.UTF8.GetBytes("nuqla-trip-start-command-v1:");
        var payload=new byte[domain.Length+canonicalRequest.Length];
        domain.CopyTo(payload,0);
        canonicalRequest.CopyTo(payload.AsSpan(domain.Length));
        try{return Convert.ToHexStringLower(HMACSHA256.HashData(key,payload));}
        finally{CryptographicOperations.ZeroMemory(payload);}
    }

    private void RequireCleanContext()
    {
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Start verification owns a clean transaction.");
        db.ChangeTracker.Clear();
    }

    private static void Validate(AuthenticatedActor actor, Guid tripId, string role)
    {
        if (actor.Role != role || actor.Id == Guid.Empty || actor.SessionId == Guid.Empty)
            throw AppFault.Forbidden();
        if (tripId == Guid.Empty) throw AppFault.Invalid("معرف الرحلة غير صحيح");
    }

    private static void RequireArrived(TripLifecycle trip)
    {
        if (trip.Status != TripLifecycleStatus.Arrived || trip.ArrivedAt is null)
            throw new AppFault(409, "invalid_trip_transition", "الرحلة ليست بانتظار الانطلاق");
    }

    private async Task<LoginSession> RequireSession(AuthenticatedActor actor, CancellationToken ct)
    {
        var accounts = await db.Set<UserAccount>().FromSqlInterpolated($"""
            SELECT * FROM identity.accounts WHERE "Id" = {actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var sessions = await db.Set<LoginSession>().FromSqlInterpolated($"""
            SELECT * FROM identity.sessions WHERE "Id" = {actor.SessionId} AND "ActorId" = {actor.Id} FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        var account = accounts.SingleOrDefault();
        var session = sessions.SingleOrDefault();
        if (account is null || account.Status != "active" || account.Role != actor.Role || session is null)
            throw InvalidSession();
        RequireCurrent(session, clock.GetUtcNow());
        return session;
    }

    private static void RequireCurrent(LoginSession session, DateTimeOffset now)
    {
        if (session.RevokedAt is not null || session.UsedAt is not null ||
            session.CreatedAt > now || session.AccessExpiresAt <= now) throw InvalidSession();
    }

    private static AppFault InvalidSession() =>
        new(401, "invalid_or_expired_token", "انتهت الجلسة؛ سجّل الدخول مجددًا");
}
