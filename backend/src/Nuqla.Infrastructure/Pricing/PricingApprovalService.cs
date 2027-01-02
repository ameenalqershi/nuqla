using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Pricing;

/// <summary>Two-person control of prices and commission. One staff member proposes
/// exact values; a different one applies exactly those values within the period.</summary>
public sealed class PricingApprovalService(NuqlaDbContext db, IPricingRepository tariffs, IIdempotentCommand commands,
    TimeProvider clock) : IPricingAdministrationAuthority
{
    private const string Kind = "tariff", Permission = "prc-01.updatePricing", Request = "prc-01.requestPricingApproval";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(3);

    public Task<Approval> RequestAsync(AuthenticatedActor actor, Guid id, PricingRuleInput input, long version, string key, CancellationToken ct)
    {
        if (actor.Role != "control" || !actor.Permissions.Contains(Request, StringComparer.Ordinal)) throw AppFault.Forbidden();
        if (id == Guid.Empty || version < 1) throw AppFault.Invalid("معرف التعرفة أو إصدارها غير صحيح");
        return commands.ExecuteAsync(actor.Id, "requestPricingApproval", key, new { id, version, input }, PricingService.TariffLock,
            () => new PostgresResourceAuthorization(db, clock).RequireAsync(actor, Request, Kind, id, ct), async () =>
        {
            var current = await tariffs.LatestAsync(id, ct) ?? throw AppFault.Missing();
            if (current.Version != version) throw AppFault.Version();
            var now = Now();
            var (_, change) = PricingService.Revise(current, input, now);
            if (Same(change)) throw AppFault.Invalid("لم تتغير أي قيمة");
            var proposal = await db.Set<ChangeProposal>().SingleOrDefaultAsync(p => p.Kind == Kind && p.ResourceId == id, ct);
            var made = proposal?.NotBefore(now) ?? now;
            var expires = input.EffectiveFrom < made + Lifetime ? input.EffectiveFrom : made + Lifetime;
            if (expires <= made) throw AppFault.Invalid("تاريخ سريان التعرفة غير صحيح");
            if (proposal is null) db.Add(proposal = new ChangeProposal(Kind, id));
            proposal.Propose(actor.Id, version, change.Digest, JsonSerializer.Serialize(input, ContractJson.CreateOptions()), made, expires);
            db.Add(new AuditEntry(actor.Id, "tariff.propose", Kind, id, Describe(change.Before), Describe(change.After), now));
            await db.SaveChangesAsync(ct);
            return new Approval(proposal.ProposalId, "updatePricing", id, actor.Id, "pending", 1, proposal.Digest, proposal.ExpiresAt, version);
        }, ct);
    }

    public async Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid tariffId, CancellationToken ct)
    {
        try { await new PostgresResourceAuthorization(db, clock).RequireAsync(actor, Permission, Kind, tariffId, ct); return true; }
        catch (AppFault fault) when (fault.Status == 403) { return false; }
    }

    public async Task<PricingApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor, PricingChange change, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var proposal = await db.Set<ChangeProposal>().SingleOrDefaultAsync(p => p.Kind == Kind && p.ResourceId == change.Before.Id, ct);
        if (proposal is null || !proposal.ApprovableBy(actor.Id, change.Before.Version, change.Digest, now)) return null;
        var audit = new AuditEntry(actor.Id, "tariff.update", Kind, change.Before.Id, Describe(change.Before), Describe(change.After), now);
        db.Add(audit);
        db.Remove(proposal);
        return new(proposal.ProposalId, audit.Id, proposal.RequesterId, actor.Id, proposal.Digest, proposal.ExpiresAt);
    }

    /// <summary>Adds the zone name to each rule, and the waiting change where this
    /// staff member may edit it.</summary>
    public async Task<PricingRulePage> DescribeAsync(AuthenticatedActor actor, PricingRulePage page, CancellationToken ct)
    {
        if (page.Items.Count == 0) return page;
        var now = clock.GetUtcNow();
        var ids = page.Items.Select(r => r.Id).ToArray();
        var zoneIds = page.Items.Select(r => r.ZoneId).Distinct().ToArray();
        var zones = await db.Set<ServiceZoneRow>().AsNoTracking().Where(z => zoneIds.Contains(z.Id)).ToDictionaryAsync(z => z.Id, z => z.Name, ct);
        var pending = new Dictionary<Guid, ChangeProposal>();
        if (actor.Permissions.Contains(Permission, StringComparer.Ordinal) || actor.Permissions.Contains(Request, StringComparer.Ordinal))
        {
            var scope = StaffScope.Resources(db, actor.Id, Permission, Kind, now);
            pending = await db.Set<ChangeProposal>().AsNoTracking().Where(p => p.Kind == Kind && ids.Contains(p.ResourceId) &&
                p.CreatedAt <= now && p.ExpiresAt > now && scope.Contains(p.ResourceId)).ToDictionaryAsync(p => p.ResourceId, ct);
        }
        var people = pending.Values.Select(p => p.RequesterId).Distinct().ToArray();
        var names = await db.Set<UserAccount>().AsNoTracking().Where(a => people.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName, ct);
        return page with
        {
            Items = page.Items.Select(r => r with
            {
                ZoneName = zones.GetValueOrDefault(r.ZoneId),
                PendingChange = pending.TryGetValue(r.Id, out var p) && p.ResourceVersion == r.Version
                    ? new(p.ProposalId, p.RequesterId, JsonSerializer.Deserialize<PricingRuleInput>(p.Payload, ContractJson.CreateOptions())!,
                        p.ExpiresAt, names.GetValueOrDefault(p.RequesterId) is { Length: > 0 } name ? name : null)
                    : null,
            }).ToArray(),
        };
    }

    // Stored instants have microsecond precision.
    private DateTimeOffset Now() { var now = clock.GetUtcNow(); return now.AddTicks(-(now.UtcTicks % 10)); }

    private static bool Same(PricingChange change) =>
        change.After with { Version = change.Before.Version, EffectiveFrom = change.Before.EffectiveFrom } == change.Before;

    // Read by people in the audit log, so the amounts are in riyals.
    private static string Describe(PricingRule r) => string.Create(CultureInfo.InvariantCulture,
        $"بداية {r.BaseFare.MinorUnits / 100m:0.##} • كم {r.PerKm.MinorUnits / 100m:0.##} • دقيقة {r.PerMinute.MinorUnits / 100m:0.##} • أدنى {r.MinimumFare.MinorUnits / 100m:0.##} • انتظار {r.WaitingPerMinute.MinorUnits / 100m:0.##} • ذروة {r.PeakMultiplierBasisPoints / 10000m:0.####} • عمولة {r.CommissionBasisPoints / 100m:0.##}% • {(r.Enabled ? "مفعلة" : "متوقفة")} • من {r.EffectiveFrom.UtcDateTime:yyyy-MM-dd HH:mm} UTC");
}
