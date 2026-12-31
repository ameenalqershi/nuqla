using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Pricing;
using DomainQuote = Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.Application.Pricing;

/// <summary>Internal trusted context from routing, service zone and fleet services, never a public DTO.</summary>
public sealed record ResolvedFareContext(Guid PickupId, Guid DestinationId, Guid ZoneId, Guid CategoryId,
    int Seats, long DistanceMeters, int DurationSeconds, bool PeakApplies, FareRouteEvidence? Evidence = null,
    DateTimeOffset? AvailabilityValidUntil = null, VerifiedFarePresentation? Presentation = null);

public sealed class PricingService(IPricingRepository repository, IUnitOfWork work, TimeProvider clock,
    IPricingBookingCouponGuard? couponGuard = null, IPricingZoneCommitGuard? zoneGuard = null, IPricingFleetCommitGuard? fleetGuard = null)
{
    // Serialize tariff selection, revisions and quote persistence on the same lock.
    // Booking must independently lock its trip/quote and revalidate against the current tariff.
    public const string TariffLock = "pricing:tariffs";

    public async Task<PricingRulePage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        RequireControl(actor, "prc-01.listPricing");
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id)) throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = id;
        }
        var rules = await repository.ListLatestAsync(actor.Id, "prc-01.listPricing", clock.GetUtcNow(), after, limit + 1, ct);
        return new(rules.Take(limit).Select(Map).ToArray(), rules.Count > limit ? rules[limit - 1].Id.ToString("N") : null);
    }

    // All tariff revisions require an independent, scoped approval.
    internal async Task<PricingRule> ReviseApprovedAsync(AuthenticatedActor actor, Guid id, long expectedVersion,
        PricingRuleInput input, IPricingAdministrationAuthority authority, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(authority);
        RequireControl(actor, "prc-01.updatePricing");
        if (id == Guid.Empty || expectedVersion < 1) throw AppFault.Invalid("معرف التعرفة أو إصدارها غير صحيح");
        if (actor.SessionId == Guid.Empty) throw AppFault.Forbidden();
        await using var tx = await work.BeginAsync(TariffLock, ct);
        if (!await authority.CanAccessAsync(actor, id, ct))
            throw AppFault.Forbidden();
        var previous = await repository.LatestAsync(id, ct) ?? throw AppFault.Missing();
        if (previous.Version != expectedVersion) throw AppFault.Version();
        var (next, change) = Revise(previous, input, clock.GetUtcNow());
        var digest = change.Digest;
        var receipt = await authority.StageApprovedChangeAsync(actor, change, ct);
        if (receipt is null || receipt.ProposalId == Guid.Empty || receipt.AuditId == Guid.Empty ||
            receipt.RequesterId == Guid.Empty || receipt.RequesterId == actor.Id ||
            receipt.ApproverId != actor.Id || receipt.Digest != digest ||
            receipt.ExpiresAt <= clock.GetUtcNow() ||
            !await authority.CanAccessAsync(actor, id, ct) || receipt.ExpiresAt <= clock.GetUtcNow())
            throw AppFault.Forbidden();
        if (next.EffectiveFrom < clock.GetUtcNow())
            throw AppFault.Invalid("تاريخ سريان التعرفة لم يعد صالحًا");
        repository.AddTariff(next);
        await tx.CommitAsync(ct);
        return Map(next);
    }

    /// <summary>The exact next revision and its approval digest. Requesting and
    /// approving a change both use it, so they always describe the same values.</summary>
    public static (FareTariff Next, PricingChange Change) Revise(FareTariff previous, PricingRuleInput input, DateTimeOffset now)
    {
        // PostgreSQL stores microseconds; reject rather than silently backdate
        // an approved tariff by truncating a sub-microsecond timestamp.
        if (input.EffectiveFrom.UtcTicks % 10 != 0)
            throw AppFault.Invalid("دقة تاريخ سريان التعرفة تتجاوز دقة التخزين");
        // An effective revision cannot be backdated or precede the prior revision.
        if (input.EffectiveFrom < now || input.EffectiveFrom < previous.EffectiveFrom)
            throw AppFault.Invalid("تاريخ سريان التعرفة غير صحيح");
        FareTariff next;
        try
        {
            next = new(previous.Id, previous.ZoneId, previous.CategoryId, checked(previous.Version + 1),
                Minor(input.BaseFare), Minor(input.PerKm), Minor(input.PerMinute), Minor(input.MinimumFare),
                Minor(input.WaitingPerMinute), input.PeakMultiplierBasisPoints, input.CommissionBasisPoints,
                input.EffectiveFrom, input.Enabled);
        }
        catch (ArgumentException) { throw AppFault.Invalid("قيم التعرفة غير صحيحة"); }
        catch (OverflowException) { throw AppFault.Version(); }
        var before = Map(previous);
        var after = Map(next);
        return (next, new(ScopedPricingAdministration.ComputeDigest(before, after), before, after));
    }

    public async Task<DomainQuote> IssueResolvedAsync(AuthenticatedActor actor, ResolvedFareContext context,
        TimeSpan lifetime, CancellationToken ct)
        => await IssueCoreAsync(actor, context, lifetime, null, ct);

    public Task<DomainQuote> IssueVerifiedAsync(AuthenticatedActor actor, ResolvedFareContext context,
        TimeSpan lifetime, TimeSpan maximumRouteAge, CancellationToken ct) =>
        IssueCoreAsync(actor, context, lifetime, maximumRouteAge, ct);

    private async Task<DomainQuote> IssueCoreAsync(AuthenticatedActor actor, ResolvedFareContext context,
        TimeSpan lifetime, TimeSpan? maximumRouteAge, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        await using var tx = await work.BeginAsync(TariffLock, ct);
        var quote = await StageIssueAsync(actor, context, lifetime, maximumRouteAge, ct);
        if (maximumRouteAge is { } age)
            await FinalizeVerifiedIssueAsync([quote], [context], age, ct);
        await tx.CommitAsync(ct);
        return quote;
    }

    // Used by the idempotent command; the caller owns the transaction and replay record.
    internal async Task<DomainQuote> StageVerifiedIssueAsync(AuthenticatedActor actor, ResolvedFareContext context,
        TimeSpan lifetime, TimeSpan maximumRouteAge, CancellationToken ct)
    {
        await repository.AcquireTariffLockAsync(ct);
        var quote = await StageIssueAsync(actor, context, lifetime, maximumRouteAge, ct);
        await FinalizeVerifiedIssueAsync([quote], [context], maximumRouteAge, ct);
        return quote;
    }

    // Coupon binding must stage before zone fencing (pricing -> promotions -> fleet -> zones).
    // The caller must roll back the entire transaction on any failure.
    internal async Task<(DomainQuote Quote, T Binding)> StageVerifiedIssueWithCouponAsync<T>(
        AuthenticatedActor actor, ResolvedFareContext context, TimeSpan lifetime,
        TimeSpan maximumRouteAge, Func<DomainQuote, Task<T>> stageBinding, CancellationToken ct)
    {
        await repository.AcquireTariffLockAsync(ct);
        var quote = await StageIssueAsync(actor, context, lifetime, maximumRouteAge, ct);
        var binding = await stageBinding(quote);
        await FinalizeVerifiedIssueAsync([quote], [context], maximumRouteAge, ct);
        return (quote, binding);
    }

    // Resolve external providers before opening this transaction. All options use
    // one tariff snapshot instant and commit together; never return unpersisted IDs.
    internal async Task<IReadOnlyList<DomainQuote>> IssueVerifiedBatchAsync(AuthenticatedActor actor,
        IReadOnlyList<ResolvedFareContext> contexts, TimeSpan lifetime, TimeSpan maximumRouteAge,
        CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        await using var tx = await work.BeginAsync(TariffLock, ct);
        var now = clock.GetUtcNow();
        var quotes = new List<DomainQuote>(contexts.Count);
        foreach (var context in contexts)
            quotes.Add(await StageIssueAsync(actor, context, lifetime, maximumRouteAge, ct, now));
        await FinalizeVerifiedIssueAsync(quotes, contexts, maximumRouteAge, ct);
        await tx.CommitAsync(ct);
        return quotes;
    }

    private async Task FinalizeVerifiedIssueAsync(IReadOnlyList<DomainQuote> quotes,
        IReadOnlyList<ResolvedFareContext> contexts, TimeSpan maximumRouteAge, CancellationToken ct)
    {
        foreach (var context in contexts)
            await RequireCurrentFleetAsync(context, ct);
        foreach (var context in contexts)
            await RequireCurrentZonesAsync(context.Evidence!, ct);
        var finalTime = clock.GetUtcNow();
        if (quotes.Any(q => q.ExpiresAt <= finalTime) ||
            contexts.Any(c => c.Evidence is not { } evidence || !evidence.IsFresh(finalTime, maximumRouteAge) ||
                (c.AvailabilityValidUntil is { } deadline && deadline <= finalTime)))
            throw new AppFault(409, "state_conflict", "انتهت صلاحية بيانات التقدير");
        foreach (var quote in quotes)
        {
            var effective = await repository.EffectiveAsync(quote.ZoneId, quote.CategoryId, finalTime, ct);
            if (effective is null || !effective.Enabled ||
                effective.Id != quote.TariffId || effective.Version != quote.TariffVersion)
                throw new AppFault(409, "state_conflict", "تغيرت التعرفة أثناء التقدير");
        }
    }

    private Task RequireCurrentFleetAsync(ResolvedFareContext context, CancellationToken ct) =>
        fleetGuard is null
            ? throw new AppFault(503, "storage_unavailable", "تعذر التحقق النهائي من فئة المركبة")
            : fleetGuard.RequireCurrentAsync(context.CategoryId, context.Evidence!.CategoryVersion, context.Seats, ct);

    private Task RequireCurrentZonesAsync(FareRouteEvidence evidence, CancellationToken ct) =>
        zoneGuard is null
            ? throw new AppFault(503, "storage_unavailable", "تعذر التحقق النهائي من مناطق الخدمة")
            : zoneGuard.RequireCurrentAsync(evidence, ct);

    private async Task<DomainQuote> StageIssueAsync(AuthenticatedActor actor, ResolvedFareContext context,
        TimeSpan lifetime, TimeSpan? maximumRouteAge, CancellationToken ct, DateTimeOffset? snapshotTime = null)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        var now = snapshotTime ?? clock.GetUtcNow();
        if (maximumRouteAge is { } age)
            ValidateEvidence(context, now, age);
        else if (context.Evidence is not null)
            throw AppFault.Invalid("يلزم مسار التحقق المعتمد لبيانات الطريق");
        var tariff = await repository.EffectiveAsync(context.ZoneId, context.CategoryId, now, ct);
        if (tariff is null || !tariff.Enabled)
            throw new AppFault(409, "state_conflict", "لا تتوفر تعرفة سارية لهذه الفئة");
        DomainQuote quote;
        try
        {
            quote = FareCalculator.Issue(actor.Id, context.PickupId, context.DestinationId, context.ZoneId,
                context.CategoryId, context.Seats, context.DistanceMeters, context.DurationSeconds,
                context.PeakApplies, tariff, now, lifetime);
        }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات تقدير الأجرة غير صحيحة"); }
        catch (OverflowException) { throw AppFault.Invalid("قيمة الأجرة خارج النطاق"); }
        if (context.Evidence is { } evidence) quote.BindRouteEvidence(evidence);
        // Store canonical labels and the issued ETA in the same transaction.
        // Legacy/internal evidence without presentation stays explicitly incomplete.
        FareQuotePresentation? presentation = null;
        if (context.Presentation is { } facts)
        {
            try { presentation = new FareQuotePresentation(quote, facts); }
            catch (ArgumentException) { throw AppFault.Invalid("بيانات عرض الرحلة غير صحيحة"); }
        }
        repository.AddQuote(quote);
        if (presentation is not null) repository.AddPresentation(presentation);
        return quote;
    }

    public async Task<DomainQuote> GetOwnedQuoteAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        return await repository.FindQuoteAsync(actor.Id, id, ct) ?? throw AppFault.Missing();
    }

    /// <summary>
    /// Booking module integration boundary. The caller must own a database transaction and commit
    /// the real booking and quote consumption together; this method never creates a trip or commits.
    /// Context must be re-resolved by authoritative route/zone/fleet services, not copied from the request.
    /// </summary>
    public async Task<DomainQuote> ConsumeForBookingAsync(AuthenticatedActor actor, Guid quoteId,
        Guid bookingId, ResolvedFareContext current, int requestedSeats, CancellationToken ct) =>
        (await ConsumeCoreAsync(actor, quoteId, bookingId, current, requestedSeats, null, false, ct)).Quote;

    public async Task<DomainQuote> ConsumeVerifiedForBookingAsync(AuthenticatedActor actor, Guid quoteId,
        Guid bookingId, ResolvedFareContext current, int requestedSeats, TimeSpan maximumRouteAge, CancellationToken ct) =>
        (await ConsumeCoreAsync(actor, quoteId, bookingId, current, requestedSeats, maximumRouteAge, false, ct)).Quote;

    internal Task AcquireBookingLockAsync(CancellationToken ct) => repository.AcquireTariffLockAsync(ct);

    // Only a coordinated internal participant can request coupon redemption.
    internal async Task<(DomainQuote Quote, CouponConsumptionReceipt Redemption)> ConsumeVerifiedWithCouponAsync(
        AuthenticatedActor actor, Guid quoteId, Guid bookingId, ResolvedFareContext current,
        int requestedSeats, TimeSpan maximumRouteAge, CancellationToken ct)
    {
        var result = await ConsumeCoreAsync(actor, quoteId, bookingId, current, requestedSeats, maximumRouteAge, true, ct);
        return (result.Quote, result.Coupon!);
    }

    // Qualification boundary for a booking/dispatch transaction that must also
    // stage assignment. The trusted caller owns authorization and the trip.
    // No public endpoint or synthetic assignment is provided here.
    internal Task<(DomainQuote Quote, CouponConsumptionReceipt? Coupon)> StageVerifiedAssignmentAsync(
        AuthenticatedActor actor, Guid quoteId, Guid bookingId, ResolvedFareContext current,
        int requestedSeats, TimeSpan maximumRouteAge, bool requireCoupon,
        Func<DomainQuote, CancellationToken, Task> stageAssignment, CancellationToken ct) =>
        ConsumeCoreAsync(actor, quoteId, bookingId, current, requestedSeats, maximumRouteAge,
            requireCoupon, ct, stageAssignment);

    private async Task<(DomainQuote Quote, CouponConsumptionReceipt? Coupon)> ConsumeCoreAsync(AuthenticatedActor actor, Guid quoteId,
        Guid bookingId, ResolvedFareContext current, int requestedSeats, TimeSpan? maximumRouteAge, bool requireCoupon, CancellationToken ct, Func<DomainQuote, CancellationToken, Task>? stageAssignment = null)
    {
        if (actor.Role != "rider" || actor.Id == Guid.Empty) throw AppFault.Forbidden();
        if (bookingId == Guid.Empty) throw AppFault.Invalid("معرف الحجز غير صحيح");
        var quote = await repository.LockOwnedQuoteForBookingAsync(actor.Id, quoteId, ct) ?? throw AppFault.Missing();
        var now = clock.GetUtcNow();
        if (maximumRouteAge is { } age)
        {
            ValidateEvidence(current, now, age);
            if (quote.RouteEvidence is null || !quote.RouteEvidence.Matches(current.Evidence!))
                throw new AppFault(409, "state_conflict", "تغيرت بيانات المسار أو الفئة؛ اطلب عرضًا جديدًا");
        }
        else if (quote.RouteEvidence is not null || current.Evidence is not null)
            throw new AppFault(409, "state_conflict", "يلزم التحقق من بيانات المسار المعتمدة");
        var tariff = await repository.EffectiveAsync(current.ZoneId, current.CategoryId, now, ct);
        if (tariff is null || !quote.CanBook(actor.Id, current.PickupId, current.DestinationId,
                current.ZoneId, current.CategoryId, requestedSeats, current.Seats, tariff, now))
            throw new AppFault(409, "state_conflict", "عرض السعر لم يعد صالحًا؛ اطلب عرضًا جديدًا");
        // Even the plain path must consult the authoritative binding store. No configured
        // authority means booking is not ready, not that a quote has no coupon.
        if (couponGuard is null)
            throw new AppFault(503, "storage_unavailable", "تعذر التحقق من ارتباط القسيمة");
        var receipt = await couponGuard.StageAsync(actor, quote, bookingId, requireCoupon, ct);
        if (requireCoupon != (receipt is not null) ||
            (receipt is not null && (receipt.QuoteId != quote.Id || receipt.RiderId != actor.Id ||
                receipt.BookingId != bookingId || receipt.GrossFareMinor != quote.AmountMinorUnits ||
                receipt.DiscountMinor < 0 || receipt.DiscountMinor > quote.AmountMinorUnits)))
            throw new AppFault(409, "state_conflict", "ارتباط القسيمة غير صالح");
        if (maximumRouteAge is not null)
        {
            await RequireCurrentFleetAsync(current, ct);
            if (stageAssignment is not null)
                await stageAssignment(quote, ct);
            await RequireCurrentZonesAsync(current.Evidence!, ct);
        }
        // The promotions/zone lock may have delayed the operation across expiry,
        // route freshness or a scheduled tariff revision. Re-read at the new instant
        // under the still-held pricing lock before marking the quote consumed.
        now = clock.GetUtcNow();
        if (maximumRouteAge is { } finalAge)
            ValidateEvidence(current, now, finalAge);
        tariff = await repository.EffectiveAsync(current.ZoneId, current.CategoryId, now, ct);
        if (tariff is null || !quote.CanBook(actor.Id, current.PickupId, current.DestinationId,
                current.ZoneId, current.CategoryId, requestedSeats, current.Seats, tariff, now))
            throw new AppFault(409, "state_conflict", "انتهت صلاحية العرض أثناء التحقق؛ اطلب عرضًا جديدًا");
        // Caller must roll back the entire transaction on any participant failure,
        // including any staged redemption if this final validation fails.
        quote.MarkConsumed(bookingId, now);
        return (quote, receipt);
    }

    private static void ValidateEvidence(ResolvedFareContext context, DateTimeOffset now, TimeSpan maximumRouteAge)
    {
        if (context.Evidence is not { } evidence || evidence.PickupZoneId != context.ZoneId ||
            !evidence.IsFresh(now, maximumRouteAge) || !evidence.HasSupportedZonePolicy ||
            evidence.HasSameEndpoints || context.DistanceMeters <= 0 || context.DurationSeconds <= 0)
            throw new AppFault(409, "state_conflict", "بيانات المسار غير صالحة أو سياسة المنطقة غير معتمدة");
    }

    private static void RequireControl(AuthenticatedActor actor, string permission)
    {
        if (actor.Id == Guid.Empty || actor.Role != "control" || !actor.Permissions.Contains(permission, StringComparer.Ordinal))
            throw AppFault.Forbidden();
    }

    private static long Minor(Money value)
    {
        if (value.Currency != FareTariff.Currency || value.MinorUnits < 0)
            throw AppFault.Invalid("يجب أن تكون مبالغ التعرفة بوحدات الريال اليمني الصغرى");
        return value.MinorUnits;
    }

    private static Money MoneyFor(long value) => new(value, FareTariff.Currency);
    private static PricingRule Map(FareTariff t) => new(t.Id, t.ZoneId, t.CategoryId,
        MoneyFor(t.BaseFare), MoneyFor(t.PerKilometer), MoneyFor(t.PerMinute), MoneyFor(t.MinimumFare),
        t.CommissionBasisPoints, t.Enabled, t.Version, MoneyFor(t.WaitingPerMinute),
        t.PeakMultiplierBasisPoints, t.EffectiveFrom);
}
