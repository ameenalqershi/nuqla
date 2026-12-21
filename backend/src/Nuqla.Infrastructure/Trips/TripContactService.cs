using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;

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
        var now = clock.GetUtcNow();
        var trips = db.Set<TripLifecycle>().AsNoTracking().Where(t => t.Id == id);
        switch (actor.Role)
        {
            case "rider" when target.Party == "captain": trips = trips.Where(t => t.RiderId == actor.Id); break;
            case "captain" when target.Party == "rider": trips = trips.Where(t => t.CaptainId == actor.Id); break;
            case "control" when actor.Permissions.Contains(Permission, StringComparer.Ordinal):
                var scope = StaffScope.Resources(db, actor.Id, Permission, "trip", now);
                trips = trips.Where(t => scope.Contains(t.Id)); break;
            default: throw AppFault.Forbidden();
        }
        var trip = await trips.Select(t => new { t.RiderId, t.CaptainId, t.Status }).SingleOrDefaultAsync(ct) ?? throw AppFault.Missing();
        if (trip.Status is not (TripLifecycleStatus.Assigned or TripLifecycleStatus.Arriving or TripLifecycleStatus.Arrived or TripLifecycleStatus.InProgress))
            throw new AppFault(409, "state_conflict", "الاتصال متاح أثناء الرحلة فقط. بعد انتهائها تواصل مع الدعم");
        var person = target.Party == "rider" ? trip.RiderId : trip.CaptainId;
        var phone = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == person && a.Role == target.Party).Select(a => a.Phone).SingleOrDefaultAsync(ct);
        if (phone is not ['+', ..]) throw AppFault.Missing();
        var hash = IdempotencyKeys.Hash(new { id, target.Party });
        await using var tx = await new EfUnitOfWork(db).BeginAsync($"idempotency:{actor.Id}:{Operation}:{key}", ct);
        var saved = await db.IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(r => r.ActorId == actor.Id && r.OperationId == Operation && r.Key == key, ct);
        if (saved is not null)
        {
            if (saved.RequestHash != hash) throw IdempotencyKeys.Reused();
            var opened = JsonSerializer.Deserialize<Opened>(saved.ResponseJson, ContractJson.CreateOptions())!;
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

    private sealed record Opened(DateTimeOffset ExpiresAt);
}
