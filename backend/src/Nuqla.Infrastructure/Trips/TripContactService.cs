using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Trips;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Safety;

namespace Nuqla.Infrastructure.Trips;

/// <summary>The number to call during a trip. A rider reaches only their captain and a captain only their
/// rider, from the assignment until the trip ends. Staff need the permission for that trip, and every
/// number they open is in the audit log. Nothing about it is stored on the phone. The same key sent again
/// answers with the same contact until it expires, and opens nothing new; the number itself is never
/// kept with the key, so it is read again each time.</summary>
public sealed class TripContactService(NuqlaDbContext db, TimeProvider clock)
{
    private const string Permission = "saf-01.createTripContact", Operation = "createTripContact";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public async Task<ContactSession> OpenAsync(AuthenticatedActor actor, Guid id, string? key, ContactTarget target, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty) throw AppFault.Forbidden();
        key = IdempotencyKeys.Require(key);
        if (target.Party is not ("rider" or "captain")) throw AppFault.Invalid("حدد الطرف المطلوب");
        if (actor.Role is not ("rider" or "captain" or "control") || actor.Role == target.Party ||
            actor.Role == "control" && !actor.Permissions.Contains(Permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
        var hash = IdempotencyKeys.Hash(new { id, target.Party });
        await using var tx = await new EfUnitOfWork(db).BeginAsync($"idempotency:{actor.Id}:{Operation}:{key}", ct);
        // Nothing is read before every lock is held. The trip, the account, the session and the staff scope then stay
        // as they are until the number is given, so a right taken away meanwhile gives none.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({TripTransaction.LockKey(id)}, 0))", ct);
        await HoldAsync(actor, id, ct);
        await SafetyActor.RequireAsync(db, clock, actor, ct);
        var now = clock.GetUtcNow();
        var trips = db.Set<TripLifecycle>().AsNoTracking().Where(t => t.Id == id);
        if (actor.Role == "rider") trips = trips.Where(t => t.RiderId == actor.Id);
        else if (actor.Role == "captain") trips = trips.Where(t => t.CaptainId == actor.Id);
        else
        {
            await SafetyActor.RequireAsync(db, clock, actor, ct, Permission);
            var scope = StaffScope.Resources(db, actor.Id, Permission, "trip", now);
            trips = trips.Where(t => scope.Contains(t.Id));
        }
        var trip = await trips.Select(t => new { t.RiderId, t.CaptainId, t.Status }).SingleOrDefaultAsync(ct) ?? throw AppFault.Missing();
        if (trip.Status is not (TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving or TripLifecycleStatus.Arrived or TripLifecycleStatus.InProgress))
            throw new AppFault(409, "state_conflict", "الاتصال متاح أثناء الرحلة فقط. بعد انتهائها تواصل مع الدعم");
        var person = target.Party == "rider" ? trip.RiderId : trip.CaptainId;
        var phone = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == person && a.Role == target.Party).Select(a => a.Phone).SingleOrDefaultAsync(ct);
        if (phone is not ['+', ..]) throw AppFault.Missing();
        var saved = await db.IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(r => r.ActorId == actor.Id && r.OperationId == Operation && r.Key == key, ct);
        if (saved is not null)
        {
            if (saved.RequestHash != hash) throw IdempotencyKeys.Reused();
            var opened = JsonSerializer.Deserialize<Opened>(saved.AnswerAt(now), ContractJson.CreateOptions())!;
            if (opened.ExpiresAt <= now) throw new AppFault(409, "state_conflict", "انتهت مدة رقم الاتصال؛ اطلبه من جديد");
            return new("tel:" + phone, opened.ExpiresAt);
        }
        var at = now.AddTicks(-(now.UtcTicks % 10));
        var expires = at + Lifetime;
        if (actor.Role == "control")
            db.Add(new AuditEntry(actor.Id, "trip.contact", "trip", id, null, target.Party == "rider" ? "رقم الراكب" : "رقم الكابتن", at));
        db.IdempotencyRecords.Add(new IdempotencyRecord(actor.Id, Operation, key, hash, 200,
            JsonSerializer.Serialize(new Opened(expires), ContractJson.CreateOptions()), at, at.AddDays(30)));
        await tx.CommitAsync(ct);
        return new("tel:" + phone, expires);
    }

    /// <summary>Keeps what the right to the number rests on, in the order every other command takes it.</summary>
    private async Task HoldAsync(AuthenticatedActor actor, Guid trip, CancellationToken ct)
    {
        await db.Database.SqlQuery<Guid>($"""SELECT "Id" AS "Value" FROM identity.accounts WHERE "Id" = {actor.Id} FOR SHARE""").ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""SELECT "Id" AS "Value" FROM identity.sessions WHERE "Id" = {actor.SessionId} FOR SHARE""").ToListAsync(ct);
        if (actor.Role != "control") return;
        await db.Database.SqlQuery<Guid>($"""
            SELECT "ResourceId" AS "Value" FROM "authorization".resource_grants
            WHERE "ActorId" = {actor.Id} AND "Permission" = {Permission} AND "ResourceKind" = 'trip' AND "ResourceId" = {trip} FOR SHARE
            """).ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""SELECT "ActorId" AS "Value" FROM "authorization".staff_assignments WHERE "ActorId" = {actor.Id} FOR SHARE""").ToListAsync(ct);
    }

    private sealed record Opened(DateTimeOffset ExpiresAt);
}
