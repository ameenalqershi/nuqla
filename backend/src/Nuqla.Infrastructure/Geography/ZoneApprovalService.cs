using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Geography;

/// <summary>Two-person control of service zones inside the staff member's city. One person
/// proposes a new zone or new values, a different one applies exactly those. A new zone
/// starts with the prices of its city, because a zone without prices cannot be booked.</summary>
public sealed class ZoneApprovalService(NuqlaDbContext db, IZoneRepository zones, IIdempotentCommand commands,
    CaptainRegistrationPolicy places, TimeProvider clock) : IZoneAdministrationAuthority
{
    private const string Existing = "zone", New = "zone-new", Request = "map-01.requestZoneApproval", List = "map-01.listZoneRequests";
    private const int Neutral = 10_000;
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(3);

    public async Task<Approval> RequestAsync(AuthenticatedActor actor, ZoneChangeRequest request, string key, CancellationToken ct)
    {
        Require(actor, Request);
        if (request.ZoneId is null != request.ZoneVersion is null || request.ZoneId == Guid.Empty || request.ZoneVersion is < 1 or long.MaxValue)
            throw AppFault.Invalid("بيانات المنطقة غير صالحة");
        ZoneAdministrationScope scope = null!;
        var response = await commands.ExecuteAsync(actor.Id, "requestZoneApproval", key, request, ZoneCatalogTransaction.LockKey, async () =>
        {
            scope = await LockedScopeAsync(actor, Request, ct) ?? throw AppFault.Forbidden();
            if (!scope.CityIds.Contains(request.Input.CityId)) throw AppFault.Forbidden();
        }, async () =>
        {
            var input = request.Input;
            ServiceZone? current = null;
            if (request.ZoneId is { } id)
            {
                current = await zones.GetAsync(id, ct);
                if (current is null || !scope.CityIds.Contains(current.CityId)) throw AppFault.Missing();
                if (current.Version != request.ZoneVersion) throw AppFault.Version();
            }
            ServiceZone next;
            try
            {
                next = new(current?.Id ?? Guid.NewGuid(), input.CityId, input.Name, input.Polygon.Select(p => new GeoCoordinate(p.Latitude, p.Longitude)),
                    input.Enabled, input.PriceMultiplierBasisPoints, (current?.Version ?? 0) + 1);
            }
            catch (ArgumentException) { throw AppFault.Invalid("اسم المنطقة أو حدودها غير صالحة"); }
            if (current is not null && Same(current, next)) throw AppFault.Invalid("لم تتغير أي قيمة");
            await CheckAsync(current, next, ct);
            var operation = current is null ? "createZone" : "updateZone";
            var digest = ScopedZoneAdministrationService.ComputeDigest(operation, current is null ? null : Map(current), Map(next));
            var now = clock.GetUtcNow();
            now = now.AddTicks(-(now.UtcTicks % 10)); // Stored instants have microsecond precision.
            await db.Set<ChangeProposal>().Where(p => p.Kind == New && p.ExpiresAt <= now).ExecuteDeleteAsync(ct);
            var kind = current is null ? New : Existing;
            if (current is null && await db.Set<ChangeProposal>().AnyAsync(p => p.Kind == New && p.Digest == digest, ct))
                throw new AppFault(409, "state_conflict", "هذه المنطقة مقترحة من قبل وتنتظر الاعتماد");
            var proposal = await db.Set<ChangeProposal>().SingleOrDefaultAsync(p => p.Kind == kind && p.ResourceId == next.Id, ct);
            if (proposal is null) db.Add(proposal = new ChangeProposal(kind, next.Id));
            var version = current?.Version ?? 1;
            var made = proposal.NotBefore(now);
            proposal.Propose(actor.Id, version, digest, JsonSerializer.Serialize(Input(next), ContractJson.CreateOptions()), made, made + Lifetime);
            db.Add(new AuditEntry(actor.Id, "zone.propose", "zone", next.Id, current is null ? null : Describe(current), Describe(next), now));
            await db.SaveChangesAsync(ct);
            return new Approval(proposal.ProposalId, operation, next.Id, actor.Id, "pending", 1, digest, proposal.ExpiresAt, version);
        }, ct);
        return response;
    }

    /// <summary>The changes of the staff member's cities that wait for a second person.</summary>
    public async Task<ZoneProposalPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        Require(actor, List);
        Guid after = default;
        if (limit is < 1 or > 100 || cursor is not null && (!Guid.TryParseExact(cursor, "N", out after) || after == Guid.Empty)) throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
        var scope = await ReadScopeAsync(actor, "listZoneRequests", ct) ?? throw AppFault.Forbidden();
        var now = clock.GetUtcNow();
        // Few rows wait at any time, and the city of a new zone is only inside its proposal.
        var waiting = await db.Set<ChangeProposal>().AsNoTracking().Where(p => (p.Kind == Existing || p.Kind == New) && p.CreatedAt <= now && p.ExpiresAt > now)
            .OrderBy(p => p.ProposalId).ToListAsync(ct);
        var ids = waiting.Where(p => p.Kind == Existing).Select(p => p.ResourceId).ToArray();
        var current = await db.Set<ServiceZoneRow>().AsNoTracking().Where(z => ids.Contains(z.Id)).ToDictionaryAsync(z => z.Id, z => new { z.CityId, z.Version }, ct);
        var people = waiting.Select(p => p.RequesterId).Distinct().ToArray();
        var names = await db.Set<UserAccount>().AsNoTracking().Where(a => people.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName, ct);
        var rows = new List<ZoneProposal>();
        foreach (var p in waiting)
        {
            var input = JsonSerializer.Deserialize<ZoneInput>(p.Payload, ContractJson.CreateOptions())!;
            var known = current.GetValueOrDefault(p.ResourceId);
            if (!scope.CityIds.Contains(input.CityId) || p.ProposalId.CompareTo(after) <= 0 ||
                p.Kind == Existing && (known is null || known.Version != p.ResourceVersion || !scope.CityIds.Contains(known.CityId))) continue;
            rows.Add(new(p.ProposalId, p.RequesterId, input, p.ExpiresAt, p.Kind == New ? null : p.ResourceId, p.Kind == New ? null : p.ResourceVersion,
                names.GetValueOrDefault(p.RequesterId) is { Length: > 0 } name ? name : null));
        }
        return new(rows.Take(limit).ToArray(), rows.Count > limit ? rows[limit - 1].Id.ToString("N") : null);
    }

    public async Task<ZoneAdministrationScope?> ReadScopeAsync(AuthenticatedActor actor, string operation, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var permission = "map-01." + operation;
        var live = await (from account in db.Set<UserAccount>().AsNoTracking()
            join session in db.Set<LoginSession>().AsNoTracking() on account.Id equals session.ActorId
            where account.Id == actor.Id && account.Role == "control" && account.Status == "active" && account.Permissions.Contains(permission) &&
                session.Id == actor.SessionId && session.RevokedAt == null && session.UsedAt == null && session.CreatedAt <= now && session.AccessExpiresAt > now
            select account.Id).AnyAsync(ct);
        if (!live) return null;
        var staff = await db.Set<StaffAssignment>().AsNoTracking().Where(a => a.ActorId == actor.Id).Select(a => new { a.CityId, a.Version }).SingleOrDefaultAsync(ct);
        if (staff is null) return null;
        var cities = places.Cities.Where(c => c.Enabled && (staff.CityId is null || staff.CityId == c.Id)).Select(c => c.Id).Order().ToArray();
        return new(staff.Version, cities);
    }

    public async Task<ZoneApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor, ZoneAdministrationChange change, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Zone approval requires the caller's transaction.");
        var scope = await LockedScopeAsync(actor, "map-01." + change.Operation, ct);
        if (scope is null || !scope.CityIds.Contains(change.After.CityId) || change.Before is { } old && !scope.CityIds.Contains(old.CityId)) return null;
        var now = clock.GetUtcNow();
        var proposals = db.Set<ChangeProposal>();
        var proposal = change.Before is { } b
            ? await proposals.SingleOrDefaultAsync(p => p.Kind == Existing && p.ResourceId == b.Id, ct)
            : await proposals.Where(p => p.Kind == New && p.Digest == change.Digest).OrderBy(p => p.ProposalId).FirstOrDefaultAsync(ct);
        if (proposal is null || !proposal.ApprovableBy(actor.Id, change.Before?.Version ?? 1, change.Digest, now)) return null;
        var before = change.Before is null ? null : Domain(change.Before);
        var next = Domain(change.After);
        await CheckAsync(before, next, ct);
        var copied = before is null ? await CopyPricesAsync(next, now, ct) : 0;
        var audit = new AuditEntry(actor.Id, before is null ? "zone.create" : "zone.update", "zone", next.Id, before is null ? null : Describe(before),
            Describe(next) + (copied == 0 ? "" : $" • أسعار منسوخة: {copied}"), now);
        db.Add(audit);
        db.Remove(proposal);
        return new(proposal.ProposalId, proposal.RequesterId, actor.Id, proposal.Digest, proposal.ExpiresAt, audit.Id);
    }

    private async Task CheckAsync(ServiceZone? before, ServiceZone next, CancellationToken ct)
    {
        // A fare accepts only the neutral multiplier; every zone already has prices of its own.
        if (next.PriceMultiplierBasisPoints != Neutral) throw AppFault.Invalid("سعر المنطقة يُضبط من شاشة التسعير، ويبقى المعامل 1.0");
        if (next.Enabled)
            foreach (var row in await db.Set<ServiceZoneRow>().AsNoTracking().Where(z => z.Enabled && z.Id != next.Id).ToListAsync(ct))
                if (row.ToDomain().Overlaps(next)) throw new AppFault(409, "state_conflict", $"حدود المنطقة تتداخل مع {row.Name}");
        if (before is null)
        {
            await PricesOfAsync(next.CityId, clock.GetUtcNow(), ct);
            return;
        }
        // Who sees a trip, its money and its reports follows the city of its zone, so a zone with any trip stays where it is.
        if (before.CityId != next.CityId && await db.Set<TripLifecycle>().AnyAsync(t => t.ZoneId == next.Id, ct))
            throw new AppFault(409, "state_conflict", "سُجّلت رحلات في هذه المنطقة، فلا تنتقل إلى مدينة أخرى. أنشئ منطقة جديدة في المدينة الأخرى");
        // Before the trip starts, its pickup must stay inside an enabled zone.
        if ((before.Enabled && !next.Enabled || !before.Polygon.SequenceEqual(next.Polygon)) && await db.Set<TripLifecycle>().AnyAsync(t => t.ZoneId == next.Id &&
                (t.Status == TripLifecycleStatus.Searching || t.Status == TripLifecycleStatus.Assigned || t.Status == TripLifecycleStatus.Arriving ||
                t.Status == TripLifecycleStatus.Arrived), ct))
            throw new AppFault(409, "state_conflict", "توجد رحلات لم تبدأ بعد في هذه المنطقة. أعد المحاولة بعد لحظات");
    }

    /// <summary>What a new zone of this city charges: the prices in force now in its open zones. The zone with the most
    /// prices is the model, its identity deciding a tie, and the others add the services it lacks. Only when no open zone has
    /// a price do the closed ones serve. Both the proposal and its approval need at least one price.</summary>
    private async Task<IReadOnlyList<FareTariff>> PricesOfAsync(Guid city, DateTimeOffset now, CancellationToken ct)
    {
        var zones = await db.Set<ServiceZoneRow>().AsNoTracking().Where(z => z.CityId == city).ToDictionaryAsync(z => z.Id, z => z.Enabled, ct);
        var all = await db.Set<FareTariff>().AsNoTracking().Where(t => t.EffectiveFrom <= now && db.Set<ServiceZoneRow>()
            .Any(z => z.Id == t.ZoneId && z.CityId == city)).ToListAsync(ct);
        var current = all.GroupBy(t => t.Id).Select(g => g.MaxBy(t => t.Version)!).Where(t => t.Enabled && zones.ContainsKey(t.ZoneId)).ToArray();
        if (current.Any(t => zones[t.ZoneId])) current = [.. current.Where(t => zones[t.ZoneId])];
        var prices = new List<FareTariff>();
        foreach (var zone in current.GroupBy(t => t.ZoneId).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
        {
            var known = prices.Select(t => t.CategoryId).ToHashSet();
            prices.AddRange(zone.Where(t => !known.Contains(t.CategoryId)));
        }
        return prices.Count > 0 ? prices : throw new AppFault(409, "state_conflict", "لا توجد أسعار سارية في هذه المدينة لتبدأ بها المنطقة الجديدة");
    }

    private async Task<int> CopyPricesAsync(ServiceZone zone, DateTimeOffset now, CancellationToken ct)
    {
        now = now.AddTicks(-(now.UtcTicks % 10)); // Copied prices apply from this very moment.
        var prices = await PricesOfAsync(zone.CityId, now, ct);
        foreach (var t in prices)
            db.Add(new FareTariff(Guid.NewGuid(), zone.Id, t.CategoryId, 1, t.BaseFare, t.PerKilometer, t.PerMinute, t.MinimumFare, t.WaitingPerMinute,
                t.PeakMultiplierBasisPoints, t.CommissionBasisPoints, now, true));
        return prices.Count;
    }

    /// <summary>The same scope, held against a concurrent revocation until the caller commits.</summary>
    private async Task<ZoneAdministrationScope?> LockedScopeAsync(AuthenticatedActor actor, string permission, CancellationToken ct)
    {
        await db.Database.SqlQuery<Guid>($"""SELECT "Id" AS "Value" FROM identity.accounts WHERE "Id" = {actor.Id} FOR SHARE""").ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""SELECT "Id" AS "Value" FROM identity.sessions WHERE "Id" = {actor.SessionId} FOR SHARE""").ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"""SELECT "ActorId" AS "Value" FROM "authorization".staff_assignments WHERE "ActorId" = {actor.Id} FOR SHARE""").ToListAsync(ct);
        return await ReadScopeAsync(actor, permission["map-01.".Length..], ct);
    }

    private static void Require(AuthenticatedActor actor, string permission)
    {
        if (actor.Role != "control" || actor.Id == Guid.Empty || actor.SessionId == Guid.Empty ||
            !actor.Permissions.Contains(permission, StringComparer.Ordinal)) throw AppFault.Forbidden();
    }

    private static bool Same(ServiceZone a, ServiceZone b) => a.CityId == b.CityId && a.Name == b.Name && a.Enabled == b.Enabled &&
        a.PriceMultiplierBasisPoints == b.PriceMultiplierBasisPoints && a.Polygon.SequenceEqual(b.Polygon);
    private static GeoPoint[] Points(ServiceZone z) => z.Polygon.Select(p => new GeoPoint(p.Latitude, p.Longitude)).ToArray();
    private static ZoneInput Input(ServiceZone z) => new(z.Name, Points(z), z.Enabled, z.CityId, z.PriceMultiplierBasisPoints);
    private static Zone Map(ServiceZone z) => new(z.Id, z.Name, Points(z), z.Enabled, z.Version, z.CityId, z.PriceMultiplierBasisPoints);
    private static ServiceZone Domain(Zone z) => new(z.Id, z.CityId, z.Name, z.Polygon.Select(p => new GeoCoordinate(p.Latitude, p.Longitude)),
        z.Enabled, z.PriceMultiplierBasisPoints, z.Version);
    private static string Describe(ServiceZone z) => string.Create(CultureInfo.InvariantCulture,
        $"{z.Name} • {(z.Enabled ? "مفعلة" : "متوقفة")} • حدود من {z.Polygon.Count} نقطة: {string.Join(" ", z.Polygon.Select(p => $"{p.Latitude:0.######},{p.Longitude:0.######}"))}");
}
