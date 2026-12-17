using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Promotions;

namespace Nuqla.Application.Promotions;

/// <summary>Storage must filter by riderVisibleAt before paging, order by ID ascending,
/// enforce unique exact code and version concurrency; writes use the unit of work.</summary>
public interface IPromotionCatalogRepository
{
    Task<IReadOnlyList<VersionedPromotion>> ListAsync(DateTimeOffset? riderVisibleAt, Guid? after, int take, CancellationToken ct, Guid? rider = null);
    Task<VersionedPromotion?> GetAsync(Guid id, CancellationToken ct);
    Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct);
    void Add(VersionedPromotion promotion);
}

/// <summary>Quota policy is configured by the owner, not invented from missing transport fields.
/// A null quota explicitly means unlimited for that dimension.</summary>
public sealed record PromotionQuotaPolicy(int? TotalQuota, int? PerActorQuota);

public sealed class PromotionCatalogService(IPromotionCatalogRepository repository, IUnitOfWork work,
    IIdempotentCommand commands, TimeProvider clock, PromotionQuotaPolicy creationQuota)
{
    // Serialize exact-code changes across promotions, including creation and update.
    public const string CatalogLock = "promotions:catalog";

    public async Task<PromotionPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        RequireId(actor);
        DateTimeOffset? visibleAt;
        if (actor.Role == "rider") visibleAt = clock.GetUtcNow();
        else { RequirePermission(actor, "eng-01.listPromotions"); visibleAt = null; }
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var parsed) || parsed == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = parsed;
        }
        var items = await repository.ListAsync(visibleAt, after, limit + 1, ct, actor.Role == "rider" ? actor.Id : null);
        // Fail closed if a storage implementation breaches the visibility boundary.
        if (visibleAt is DateTimeOffset at && items.Any(p => !p.Terms.Enabled ||
            p.Terms.ValidFrom > at || p.Terms.ValidTo <= at || p.OwnerId is { } owner && owner != actor.Id))
            throw new AppFault(503, "storage_unavailable", "تعذر قراءة العروض");
        return new PromotionPage(items.Take(limit).Select(Map).ToArray(),
            items.Count > limit ? items[limit - 1].Id.ToString("N") : null);
    }

    public Task<Promotion> CreateAsync(AuthenticatedActor actor, PromotionInput input, string key, CancellationToken ct)
    {
        RequirePermission(actor, "eng-01.createPromotion");
        return commands.ExecuteAsync(actor.Id, "createPromotion", key, input, CatalogLock, async () =>
        {
            var terms = Parse(Guid.NewGuid(), input, creationQuota);
            await EnsureCodeUnique(terms.Code, null, ct);
            var promotion = new VersionedPromotion(terms);
            repository.Add(promotion);
            return Map(promotion);
        }, ct);
    }

    public async Task<Promotion> UpdateAsync(AuthenticatedActor actor, Guid id, PromotionInput input,
        long expectedVersion, CancellationToken ct)
    {
        RequirePermission(actor, "eng-01.updatePromotion");
        if (id == Guid.Empty || expectedVersion < 1) throw AppFault.Invalid("بيانات العرض غير صحيحة");
        await using var transaction = await work.BeginAsync(CatalogLock, ct);
        var current = await repository.GetAsync(id, ct) ?? throw AppFault.Missing();
        if (current.Version != expectedVersion) throw AppFault.Version();
        var terms = Parse(id, input, new PromotionQuotaPolicy(current.Terms.TotalQuota, current.Terms.PerActorQuota));
        await EnsureCodeUnique(terms.Code, id, ct);
        current.Update(terms, expectedVersion);
        await transaction.CommitAsync(ct);
        return Map(current);
    }

    private async Task EnsureCodeUnique(string code, Guid? exceptId, CancellationToken ct)
    {
        if (await repository.CodeExistsAsync(code, exceptId, ct))
            throw new AppFault(409, "state_conflict", "رمز العرض مستخدم بالفعل");
    }

    private static PromotionTerms Parse(Guid id, PromotionInput input, PromotionQuotaPolicy quota)
    {
        if ((input.DiscountAmount is not null && input.DiscountAmount.Currency != "YER") ||
            (input.MaximumDiscount is not null && input.MaximumDiscount.Currency != "YER"))
            throw AppFault.Invalid("عملة العرض غير صحيحة");
        var kind = input.DiscountKind switch
        {
            "percentage" => DiscountKind.Percentage, "fixed" => DiscountKind.Fixed,
            _ => throw AppFault.Invalid("نوع الخصم غير صحيح")
        };
        var eligibility = input.Eligibility switch
        {
            "all" => PromotionEligibility.All, "firstTrip" => PromotionEligibility.FirstTrip,
            _ => throw AppFault.Invalid("أهلية العرض غير صحيحة")
        };
        try
        {
            return new PromotionTerms(id, input.Code, input.Title, input.ValidFrom, input.ValidTo,
                input.Enabled, kind, eligibility, input.DiscountBasisPoints, input.DiscountAmount?.MinorUnits,
                input.MaximumDiscount?.MinorUnits, quota.TotalQuota, quota.PerActorQuota);
        }
        catch (ArgumentException) { throw AppFault.Invalid("شروط العرض غير صحيحة"); }
    }

    private static Promotion Map(VersionedPromotion promotion)
    {
        var t = promotion.Terms;
        return new Promotion(t.Id, t.Code, t.Title, t.ValidFrom, t.ValidTo, t.Enabled,
            promotion.Version, t.Kind == DiscountKind.Fixed ? "fixed" : "percentage",
            t.Eligibility == PromotionEligibility.FirstTrip ? "firstTrip" : "all",
            t.BasisPoints, t.FixedMinor is long fixedAmount ? new Money(fixedAmount, "YER") : null,
            t.MaximumMinor is long maximum ? new Money(maximum, "YER") : null);
    }

    private static void RequireId(AuthenticatedActor actor)
    { if (actor.Id == Guid.Empty) throw AppFault.Forbidden(); }

    private static void RequirePermission(AuthenticatedActor actor, string permission)
    {
        RequireId(actor);
        if (actor.Role != "control" || !actor.Permissions.Contains(permission, StringComparer.Ordinal))
            throw AppFault.Forbidden();
    }
}
