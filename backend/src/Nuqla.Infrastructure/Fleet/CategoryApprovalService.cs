using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Fleet;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Fleet;

/// <summary>Two-person control of vehicle categories. A category serves every city, so
/// one of the two people must work for all cities. Approved vehicles that still meet
/// the category keep their approval; the others return to review.</summary>
public sealed class CategoryApprovalService(NuqlaDbContext db, IFleetCatalogStore catalog, IIdempotentCommand commands,
    TimeProvider clock) : IFleetCategoryAdministrationAuthority
{
    private const string Kind = "category", Permission = "cap-02.updateCategory", Request = "cap-02.requestCategoryApproval";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(3);

    public Task<Approval> RequestAsync(AuthenticatedActor actor, Guid id, VehicleCategoryInput input, long version, string key, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(Request, StringComparer.Ordinal)) throw AppFault.Forbidden();
        if (id == Guid.Empty || version < 1) throw AppFault.Invalid("بيانات الفئة غير صالحة");
        return commands.ExecuteAsync(actor.Id, "requestCategoryApproval", key, new { id, version, input }, FleetTransaction.LockKey,
            () => new PostgresResourceAuthorization(db, clock).RequireAsync(actor, Request, Kind, id, ct), async () =>
        {
            var current = await catalog.ReadCategoryAsync(id, ct) ?? throw AppFault.Missing();
            if (current.Version != version) throw AppFault.Version();
            FleetCategory next;
            try { next = new(id, input.Name, input.Seats, input.Enabled, input.VehicleRequirements); }
            catch (ArgumentException) { throw AppFault.Invalid("بيانات الفئة غير صالحة"); }
            var change = new FleetCategoryChange(id, version, Values(current), Values(next));
            if (change.Before == change.After) throw AppFault.Invalid("لم تتغير أي قيمة");
            var now = clock.GetUtcNow();
            now = now.AddTicks(-(now.UtcTicks % 10)); // Stored instants have microsecond precision.
            var proposal = await db.Set<ChangeProposal>().SingleOrDefaultAsync(p => p.Kind == Kind && p.ResourceId == id, ct);
            if (proposal is null) db.Add(proposal = new ChangeProposal(Kind, id));
            var made = proposal.NotBefore(now);
            proposal.Propose(actor.Id, version, Digest(change), JsonSerializer.Serialize(change.After, ContractJson.CreateOptions()), made, made + Lifetime);
            db.Add(new AuditEntry(actor.Id, "category.propose", Kind, id, Describe(change.Before), Describe(change.After), now));
            await db.SaveChangesAsync(ct);
            return new Approval(proposal.ProposalId, "updateCategory", id, actor.Id, "pending", 1, proposal.Digest, proposal.ExpiresAt, version);
        }, ct);
    }

    public async Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid categoryId, CancellationToken ct)
    {
        try { await new PostgresResourceAuthorization(db, clock).RequireAsync(actor, Permission, Kind, categoryId, ct); return true; }
        catch (AppFault fault) when (fault.Status == 403) { return false; }
    }

    public async Task<bool> AuthorizeAndStageAuditAsync(AuthenticatedActor actor, FleetCategoryChange change, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var proposal = await db.Set<ChangeProposal>().SingleOrDefaultAsync(p => p.Kind == Kind && p.ResourceId == change.CategoryId, ct);
        if (proposal is null || !proposal.ApprovableBy(actor.Id, change.ExpectedVersion, Digest(change), now)) return false;
        if (!await db.Set<StaffAssignment>().AnyAsync(a => a.CityId == null && (a.ActorId == actor.Id || a.ActorId == proposal.RequesterId), ct))
            return false;
        // A searching trip is bound to the category revision it was booked with.
        if (await db.Set<TripLifecycle>().AnyAsync(t => t.CategoryId == change.CategoryId && t.Status == TripLifecycleStatus.Searching, ct))
            throw new AppFault(409, "state_conflict", "توجد رحلة تبحث عن كابتن في هذه الفئة. أعد المحاولة بعد لحظات");
        var review = await Losing(change).CountAsync(ct);
        var lost = Losing(change).Select(v => v.Id);
        await CategoryChangeNotices.StageAsync(db, change.Before.Enabled, change.After.Enabled, change.After.Name,
            Approved(change).Where(v => !lost.Contains(v.Id)), Losing(change), now, ct);
        await Approved(change).Where(v => !lost.Contains(v.Id)).ExecuteUpdateAsync(set => set
            .SetProperty(v => v.ApprovedCategoryVersion, change.ExpectedVersion + 1).SetProperty(v => v.Version, v => v.Version + 1), ct);
        // Staff can only review a waiting vehicle, so the others go back to them instead of staying approved for rules that ended.
        await Approved(change).ExecuteUpdateAsync(set => set.SetProperty(v => v.Approval, VehicleApproval.Pending)
            .SetProperty(v => v.ApprovedCategoryVersion, (long?)null).SetProperty(v => v.Version, v => v.Version + 1), ct);
        db.Add(new AuditEntry(actor.Id, "category.update", Kind, change.CategoryId, Describe(change.Before),
            Describe(change.After) + (review == 0 ? "" : $" • مركبات تحتاج مراجعة: {review}"), now));
        db.Remove(proposal);
        return true;
    }

    /// <summary>Adds the waiting change to each category for staff who may edit it.</summary>
    public async Task<VehicleCategoryPage> DescribeAsync(AuthenticatedActor actor, VehicleCategoryPage page, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(Permission, StringComparer.Ordinal) &&
            !actor.Permissions.Contains(Request, StringComparer.Ordinal)) return page;
        var now = clock.GetUtcNow();
        var ids = page.Items.Select(c => c.Id).ToArray();
        var scope = StaffScope.Resources(db, actor.Id, Permission, Kind, now);
        var pending = await db.Set<ChangeProposal>().AsNoTracking().Where(p => p.Kind == Kind && ids.Contains(p.ResourceId) &&
            p.CreatedAt <= now && p.ExpiresAt > now && scope.Contains(p.ResourceId)).ToListAsync(ct);
        var items = page.Items.ToArray();
        foreach (var p in pending)
        {
            var index = Array.FindIndex(items, c => c.Id == p.ResourceId && c.Version == p.ResourceVersion);
            if (index < 0) continue;
            var after = JsonSerializer.Deserialize<VehicleCategoryInput>(p.Payload, ContractJson.CreateOptions())!;
            var c = items[index];
            var review = await Losing(new(c.Id, c.Version, new(c.Name, c.Seats, c.Enabled, c.VehicleRequirements), after)).CountAsync(ct);
            var name = await db.Set<UserAccount>().AsNoTracking().Where(a => a.Id == p.RequesterId).Select(a => a.FullName).SingleAsync(ct);
            items[index] = c with { PendingChange = new(p.ProposalId, p.RequesterId, after, p.ExpiresAt, review, name.Length == 0 ? null : name) };
        }
        return page with { Items = items };
    }

    private IQueryable<RegisteredVehicle> Approved(FleetCategoryChange change) => db.Set<RegisteredVehicle>().AsNoTracking().Where(v =>
        v.CategoryId == change.CategoryId && v.Approval == VehicleApproval.Approved && v.ApprovedCategoryVersion == change.ExpectedVersion);

    // New requirements were never checked on any vehicle; more seats only exclude the small ones.
    private IQueryable<RegisteredVehicle> Losing(FleetCategoryChange change)
    {
        var requirements = change.Before.VehicleRequirements != change.After.VehicleRequirements;
        var seats = change.After.Seats;
        return Approved(change).Where(v => requirements || v.Seats < seats);
    }

    private static VehicleCategoryInput Values(FleetCategory c) => new(c.Name, c.Seats, c.Enabled, c.Requirements);

    private static string Digest(FleetCategoryChange change) => Convert.ToHexStringLower(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { Operation = "updateCategory", change }, ContractJson.CreateOptions())));

    private static string Describe(VehicleCategoryInput c) =>
        $"{c.Name} • {c.Seats} ركاب • {(c.Enabled ? "مفعلة" : "متوقفة")} • {c.VehicleRequirements ?? "دون متطلبات إضافية"}";
}
