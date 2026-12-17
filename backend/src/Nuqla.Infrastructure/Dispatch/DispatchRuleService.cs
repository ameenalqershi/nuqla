using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Dispatch;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Dispatch;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Dispatch;

/// <summary>The dispatch rules of the original control screens 14 and 31. Until the
/// first change the deployment's values apply. The rules serve every city, so only
/// staff who work for all cities may change them.</summary>
public sealed class DispatchRuleService(NuqlaDbContext db, DispatchBatchPolicy policy, TimeProvider clock)
{
    private const string Read = "dsp-01.listDispatchRules", Change = "dsp-01.updateDispatch";

    public async Task<(DispatchRuleValues Values, long Version)> CurrentAsync(CancellationToken ct)
    {
        var row = await db.Set<DispatchRuleSet>().AsNoTracking().SingleOrDefaultAsync(ct);
        return row is null ? (Initial(), 1) : (row.Values, row.Version);
    }

    public async Task<DispatchRulePage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        if (limit is < 1 or > 100 || cursor is not null) throw AppFault.Invalid("معاملات الصفحة غير صالحة");
        if (!May(actor, Read) || !await Staff(actor).AnyAsync(ct)) throw AppFault.Forbidden();
        var (values, version) = await CurrentAsync(ct);
        return new([Wire(values, version)]);
    }

    public async Task<DispatchRule> UpdateAsync(AuthenticatedActor actor, Guid id, DispatchRuleInput input, long version, CancellationToken ct)
    {
        if (!May(actor, Change)) throw AppFault.Forbidden();
        if (id != DispatchRuleSet.SingleId) throw AppFault.Missing();
        var next = new DispatchRuleValues(input.RadiusMeters, input.OfferTimeoutSeconds, input.MaxAttempts, input.EtaWeightBasisPoints,
            input.DistanceWeightBasisPoints, input.RatingWeightBasisPoints, input.FairnessWeightBasisPoints);
        if (!next.IsValid) throw AppFault.Invalid("مجموع الأوزان يجب أن يكون 100%، والنطاق من 0.5 إلى 50 كم، والمهلة من 10 إلى 120 ثانية");
        await using var tx = await new EfUnitOfWork(db).BeginAsync("dispatch:rules", ct);
        if (!await Staff(actor).AnyAsync(a => a.CityId == null, ct))
            throw new AppFault(403, "forbidden", "قواعد التوزيع تشمل كل المدن، ويعدلها من يعمل على كل المدن");
        var row = await db.Set<DispatchRuleSet>().SingleOrDefaultAsync(ct);
        if ((row?.Version ?? 1) != version) throw AppFault.Version();
        var before = row?.Values ?? Initial();
        if (before == next) throw AppFault.Invalid("لم تتغير أي قيمة");
        var now = clock.GetUtcNow();
        now = now.AddTicks(-(now.UtcTicks % 10)); // Stored instants have microsecond precision.
        if (row is null) db.Add(row = new DispatchRuleSet(next, now, version + 1));
        else row.Change(next, now);
        db.Add(new AuditEntry(actor.Id, "dispatch.update", "dispatch", id, Describe(before), Describe(next), now));
        await tx.CommitAsync(ct);
        return Wire(row.Values, row.Version);
    }

    private DispatchRuleValues Initial() =>
        DispatchRuleValues.Initial((int)policy.Issuance.OfferLifetime.TotalSeconds, policy.MaximumOffersPerRevision);
    private static bool May(AuthenticatedActor actor, string permission) =>
        actor.Role == "control" && actor.Permissions.Contains(permission, StringComparer.Ordinal);
    private IQueryable<StaffAssignment> Staff(AuthenticatedActor actor) => db.Set<StaffAssignment>().AsNoTracking().Where(a => a.ActorId == actor.Id);

    private static DispatchRule Wire(DispatchRuleValues v, long version) => new(Id: DispatchRuleSet.SingleId, RadiusMeters: v.RadiusMeters,
        OfferTimeoutSeconds: v.OfferTimeoutSeconds, MaxAttempts: v.MaxAttempts, Version: version, EtaWeightBasisPoints: v.EtaWeight,
        DistanceWeightBasisPoints: v.DistanceWeight, RatingWeightBasisPoints: v.RatingWeight, FairnessWeightBasisPoints: v.FairnessWeight);
    private static string Describe(DispatchRuleValues v) => FormattableString.Invariant(
        $"الوصول {v.EtaWeight / 100m:0.##}% • المسافة {v.DistanceWeight / 100m:0.##}% • التقييم {v.RatingWeight / 100m:0.##}% • العدالة {v.FairnessWeight / 100m:0.##}% • {v.RadiusMeters / 1000m:0.###} كم • {v.OfferTimeoutSeconds} ثانية • {v.MaxAttempts} كباتن");
}
