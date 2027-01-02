using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.Infrastructure.Payments;

/// <summary>The finance staff's side: refunds by two people, the providers, the day's payments and matching them with the provider.</summary>
public sealed class PaymentOperationsService(NuqlaDbContext db, IIdempotentCommand commands, IPaymentGateway gateway, PaymentSettlement settlement, WalletBook wallet, TimeProvider clock)
{
    private static readonly TimeSpan Yemen = TimeSpan.FromHours(3);
    public static readonly string[] Rejections = ["not_justified", "wrong_amount", "needs_review"];

    public async Task<Refund> RequestRefundAsync(AuthenticatedActor actor, RefundRequest request, string key, CancellationToken ct)
    {
        const string permission = "pay-02.createRefund";
        RiderPaymentService.Require(actor, "control", permission);
        PaymentOperation payment = null!;
        var id = await commands.ExecuteAsync(actor.Id, "createRefund", key, request, PaymentService.LockKey, async () =>
        {
            var trips = StaffScope.Resources(db, actor.Id, permission, "trip", clock.GetUtcNow());
            payment = await db.Set<PaymentOperation>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == request.PaymentId && p.Kind != PaymentKind.Refund && trips.Contains(p.TripId), ct) ?? throw AppFault.Missing();
        }, async () =>
        {
            if (payment.Status != PaymentStatus.Succeeded) throw RiderPaymentService.Conflict("لا تُسترد إلا دفعة ناجحة");
            if (request.Amount.Currency != "YER" || request.Amount.MinorUnits < 1) throw AppFault.Invalid("أدخل مبلغ الاسترداد");
            var taken = await db.Set<Domain.Payments.RefundRequest>().Where(r => r.PaymentId == payment.Id && r.Status != RefundStatus.Rejected && r.Status != RefundStatus.Failed).SumAsync(r => r.AmountMinor, ct);
            if (request.Amount.MinorUnits > payment.AmountMinor - taken) throw RiderPaymentService.Conflict("المبلغ أكبر من المتبقي من هذه الدفعة");
            var toWallet = request.RefundMethod == "wallet" || payment.ProviderId == PaymentSettlement.WalletProvider;
            // Asked for either way: it also makes a final erasure of this rider wait for the request, or the request for it.
            if (!await wallet.HasOwnerAsync(payment.RiderId, ct) && toWallet)
                throw RiderPaymentService.Conflict(payment.ProviderId == PaymentSettlement.WalletProvider ? "حُذف حساب العميل نهائيًا، فلا محفظة له تستقبل المبلغ"
                    : "حُذف حساب العميل نهائيًا، فلا محفظة له تستقبل المبلغ. أعده إلى وسيلة الدفع الأصلية");
            Domain.Payments.RefundRequest refund;
            try { refund = new(payment, request.Amount.MinorUnits, request.ReasonCode, toWallet, actor.Id, clock.GetUtcNow()); }
            catch (ArgumentException) { throw AppFault.Invalid("اختر سبب الاسترداد من القائمة"); }
            db.Add(refund);
            db.Add(new AuditEntry(actor.Id, "refund.request", "refund", refund.Id, null, Describe(refund), refund.CreatedAt));
            return refund.Id;
        }, ct);
        return Map(await db.Set<Domain.Payments.RefundRequest>().AsNoTracking().SingleAsync(r => r.Id == id, ct));
    }

    /// <summary>What waits for a decision first, then newest first.</summary>
    public async Task<RefundPage> RefundsAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        const string permission = "pay-02.listRefunds";
        RiderPaymentService.Require(actor, "control", permission);
        var after = PaymentCursor.ReadGrouped(cursor, limit);
        var trips = StaffScope.Resources(db, actor.Id, permission, "trip", clock.GetUtcNow());
        var rows = db.Set<Domain.Payments.RefundRequest>().AsNoTracking().Where(r => trips.Contains(r.TripId));
        if (after is { } last)
        {
            PaymentCursor.RequireGroup(last.Group, await rows.Where(r => r.Id == last.Id && r.CreatedAt == last.At).Select(r => (bool?)(r.Status == RefundStatus.Pending)).SingleOrDefaultAsync(ct));
            var waiting = last.Group == PaymentCursor.Waiting;
            rows = rows.Where(r => r.Id != last.Id && (waiting && r.Status != RefundStatus.Pending || (r.Status == RefundStatus.Pending) == waiting && (r.CreatedAt < last.At || r.CreatedAt == last.At && r.Id.CompareTo(last.Id) < 0)));
        }
        var page = await rows.OrderByDescending(r => r.Status == RefundStatus.Pending).ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(limit + 1).ToListAsync(ct);
        return new(page.Take(limit).Select(Map).ToArray(), page.Count > limit ? PaymentCursor.Of(page[limit - 1].Status == RefundStatus.Pending ? PaymentCursor.Waiting : PaymentCursor.Decided, page[limit - 1].CreatedAt, page[limit - 1].Id) : null);
    }

    public async Task<Refund> DecideRefundAsync(AuthenticatedActor actor, Guid id, Decision decision, long version, string key, CancellationToken ct)
    {
        const string permission = "pay-02.decideRefund";
        RiderPaymentService.Require(actor, "control", permission);
        var approve = decision.Approves(Rejections);
        var operation = await commands.ExecuteAsync(actor.Id, "decideRefund", key, new { id, version, decision }, PaymentService.LockKey, async () =>
        {
            var trips = StaffScope.Resources(db, actor.Id, permission, "trip", clock.GetUtcNow());
            if (!await db.Set<Domain.Payments.RefundRequest>().AnyAsync(r => r.Id == id && trips.Contains(r.TripId), ct)) throw AppFault.Missing();
        }, async () =>
        {
            // The staff scope is a no-tracking query, and that would apply to a query it is part of.
            var refund = await db.Set<Domain.Payments.RefundRequest>().SingleAsync(r => r.Id == id, ct);
            if (refund.Version != version) throw AppFault.Version();
            if (refund.RequestedBy == actor.Id) throw RiderPaymentService.Conflict("أنت من طلب هذا الاسترداد. يلزم قرار موظف آخر");
            var now = clock.GetUtcNow();
            try { refund.Decide(actor.Id, approve, now); }
            catch (InvalidOperationException) { throw RiderPaymentService.Conflict("اتُخذ قرار في هذا الطلب من قبل"); }
            db.Add(new AuditEntry(actor.Id, approve ? "refund.approve" : "refund.reject", "refund", refund.Id, null, Describe(refund), now));
            if (!approve) return Guid.Empty;
            var payment = await db.Set<PaymentOperation>().AsNoTracking().SingleAsync(p => p.Id == refund.PaymentId, ct);
            var back = PaymentOperation.Reserve(refund.Id, Guid.NewGuid(), refund.ToWallet ? PaymentSettlement.WalletProvider : payment.ProviderId, refund.TripId, refund.RiderId, PaymentKind.Refund, payment.Id, refund.AmountMinor, now);
            db.Add(back);
            await db.SaveChangesAsync(ct);
            if (refund.ToWallet) await settlement.FinishAsync(back, true, now, ct);
            return back.Id;
        }, ct);
        if (operation != Guid.Empty) await settlement.AdvanceAsync(operation, ct);
        return Map(await db.Set<Domain.Payments.RefundRequest>().AsNoTracking().SingleAsync(r => r.Id == id, ct));
    }

    /// <summary>Today in Yemen up to this moment, inside the staff member's city. Every figure comes from one snapshot, so
    /// money that moves meanwhile is in all of them or in none.</summary>
    public async Task<PaymentOperationsSummary> SummaryAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        const string permission = "pay-02.getPaymentOperationsSummary";
        RiderPaymentService.Require(actor, "control", permission);
        var now = clock.GetUtcNow(); var local = now.ToOffset(Yemen);
        var start = new DateTimeOffset(local.Date, Yemen).ToUniversalTime();
        await using var snapshot = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var trips = StaffScope.Resources(db, actor.Id, permission, "trip", now); var riders = StaffScope.Resources(db, actor.Id, permission, "rider", now);
        var payments = db.Set<PaymentOperation>().AsNoTracking().Where(p => trips.Contains(p.TripId) && p.UpdatedAt >= start && p.UpdatedAt <= now);
        var topUps = db.Set<TopUp>().AsNoTracking().Where(t => riders.Contains(t.RiderId) && t.UpdatedAt >= start && t.UpdatedAt <= now);
        var totals = await payments.Where(p => p.Kind != PaymentKind.Refund && p.Status == PaymentStatus.Succeeded).Select(p => new { p.ProviderId, p.AmountMinor })
            .Concat(topUps.Where(t => t.Status == TopUpStatus.Succeeded).Select(t => new { t.ProviderId, t.AmountMinor }))
            .GroupBy(x => x.ProviderId).Select(g => new { g.Key, Total = g.Sum(x => x.AmountMinor) }).ToListAsync(ct);
        var cash = await db.Set<TripLifecycle>().AsNoTracking().Where(t => trips.Contains(t.Id) && t.CashConfirmedAt >= start && t.CashConfirmedAt <= now).Select(t => new { t.FinalFareMinor, t.DiscountMinor }).ToListAsync(ct);
        var failed = await payments.CountAsync(p => p.Status == PaymentStatus.Failed, ct) + await topUps.CountAsync(t => t.Status == TopUpStatus.Failed, ct);
        var waiting = await db.Set<Domain.Payments.RefundRequest>().CountAsync(r => trips.Contains(r.TripId) && r.Status == RefundStatus.Pending, ct);
        await snapshot.CommitAsync(ct);
        return new([.. totals.OrderByDescending(t => t.Total).ThenBy(t => t.Key).Select(t => new ProviderPaymentSummary(settlement.ProviderName(t.Key), RiderPaymentService.Yer(t.Total), "succeeded")),
            new("نقداً", RiderPaymentService.Yer(cash.Sum(t => t.FinalFareMinor!.Value - Math.Min(t.DiscountMinor, t.FinalFareMinor.Value))), "succeeded")], failed, waiting);
    }

    public async Task<PaymentProviderStatusPage> ProvidersAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", "pay-02.listPaymentProviders");
        var (page, next) = PaymentCursor.Page(gateway.Providers, cursor, limit);
        var rows = new List<PaymentProviderStatus>();
        foreach (var p in page) rows.Add(await StatusAsync(p, ct));
        return new(rows, next);
    }

    public async Task<PaymentProviderStatus> ProviderAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", "pay-02.getPaymentProvider");
        return await StatusAsync(Known(id), ct);
    }

    /// <summary>A switched-off provider takes no new payment. What it already received still completes.</summary>
    public async Task<PaymentProviderStatus> SwitchAsync(AuthenticatedActor actor, Guid id, PaymentProviderUpdate update, long version, string key, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", "pay-02.updatePaymentProvider");
        var provider = Known(id);
        if (update.Mode != gateway.Mode) throw RiderPaymentService.Conflict("يتغير وضع التشغيل من إعدادات الخادم بعد التعاقد مع المزود");
        await commands.ExecuteAsync(actor.Id, "updatePaymentProvider", key, new { id, version, update }, "payment-provider:" + id, async () =>
        {
            var row = await db.Set<ProviderSwitch>().SingleOrDefaultAsync(s => s.ProviderId == id, ct);
            if ((row?.Version ?? 1) != version) throw AppFault.Version();
            if (row is null) db.Add(row = new(id));
            var before = row.Enabled;
            row.Set(update.Enabled);
            db.Add(new AuditEntry(actor.Id, "provider.update", "paymentProvider", id, $"{provider.Name} • {(before ? "مفعلة" : "متوقفة")}", $"{provider.Name} • {(update.Enabled ? "مفعلة" : "متوقفة")}", clock.GetUtcNow()));
            return true;
        }, ct);
        return await StatusAsync(provider, ct);
    }

    /// <summary>Differences first, then what nobody approved yet, then newest. Amounts never change, so a
    /// record only ever moves from the second group to the third.</summary>
    public async Task<ReconciliationPage> RecordsAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", "fin-01.listReconciliations");
        var after = PaymentCursor.ReadGrouped(cursor, limit);
        var rows = Records(actor, "fin-01.listReconciliations").AsNoTracking();
        var grouped = rows.Select(r => new { Row = r, Rank = r.InternalMinor != r.ProviderMinor ? 0 : r.ApprovedAt == null ? 1 : 2 });
        if (after is { } last)
        {
            var now = await grouped.Where(x => x.Row.OperationId == last.Id && x.Row.RecordedAt == last.At).Select(x => (int?)x.Rank).SingleOrDefaultAsync(ct);
            if (now is null || now != last.Group && (now, last.Group) != (2, 1)) throw PaymentCursor.Invalid();
            grouped = grouped.Where(x => x.Row.OperationId != last.Id && (x.Rank > last.Group || x.Rank == last.Group &&
                (x.Row.RecordedAt < last.At || x.Row.RecordedAt == last.At && x.Row.OperationId.CompareTo(last.Id) < 0)));
        }
        var ordered = await grouped.OrderBy(x => x.Rank).ThenByDescending(x => x.Row.RecordedAt).ThenByDescending(x => x.Row.OperationId).Take(limit + 1).ToListAsync(ct);
        return new(ordered.Take(limit).Select(x => Map(x.Row)).ToArray(),
            ordered.Count > limit ? PaymentCursor.Of(ordered[limit - 1].Rank, ordered[limit - 1].Row.RecordedAt, ordered[limit - 1].Row.OperationId) : null);
    }

    public async Task<Reconciliation> RecordAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", "fin-01.getReconciliation");
        return Map(await Records(actor, "fin-01.getReconciliation").AsNoTracking().SingleOrDefaultAsync(r => r.OperationId == id, ct) ?? throw AppFault.Missing());
    }

    public async Task<Reconciliation> ApproveRecordAsync(AuthenticatedActor actor, Guid id, Decision decision, long version, string key, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", "fin-01.decideReconciliation");
        if (!decision.Approves([])) throw AppFault.Invalid("القرار غير صالح");
        await commands.ExecuteAsync(actor.Id, "decideReconciliation", key, new { id, version, decision }, PaymentService.LockKey, async () =>
        {
            if (!await Records(actor, "fin-01.decideReconciliation").AnyAsync(r => r.OperationId == id, ct)) throw AppFault.Missing();
        }, async () =>
        {
            var record = await db.Set<ProviderRecord>().SingleAsync(r => r.OperationId == id, ct);
            if (record.Version != version) throw AppFault.Version();
            var now = clock.GetUtcNow();
            try { record.Approve(actor.Id, now); }
            catch (InvalidOperationException) { throw RiderPaymentService.Conflict(record.Matched ? "اعتُمدت هذه المطابقة من قبل" : "المبلغان مختلفان. راجع المزود قبل الاعتماد"); }
            db.Add(new AuditEntry(actor.Id, "reconciliation.approve", "payment", id, null, $"{settlement.ProviderName(record.ProviderId)} • {record.Reference} • {record.InternalMinor / 100:N0} ريال", now));
            return true;
        }, ct);
        return Map(await db.Set<ProviderRecord>().AsNoTracking().SingleAsync(r => r.OperationId == id, ct));
    }

    /// <summary>The provider's records of money this member of staff may see: a top-up follows its rider, a fare,
    /// tip or refund its trip, and a withdrawal its captain, as in the lists of payments and withdrawals.
    /// For reading only: the scope makes the whole query untracked.</summary>
    private IQueryable<ProviderRecord> Records(AuthenticatedActor actor, string permission)
    {
        var now = clock.GetUtcNow();
        var riders = StaffScope.Resources(db, actor.Id, permission, "rider", now);
        var trips = StaffScope.Resources(db, actor.Id, permission, "trip", now);
        var captains = StaffScope.Resources(db, actor.Id, permission, "captain", now);
        return db.Set<ProviderRecord>().Where(r =>
            db.Set<TopUp>().Any(t => t.Id == r.OperationId && riders.Contains(t.RiderId)) ||
            db.Set<PaymentOperation>().Any(p => p.Id == r.OperationId && trips.Contains(p.TripId)) ||
            db.Set<PayoutRequest>().Any(p => p.Id == r.OperationId && captains.Contains(p.CaptainId)));
    }

    private GatewayProvider Known(Guid id) => gateway.Providers.FirstOrDefault(p => p.Id == id) ?? throw AppFault.Missing();

    private async Task<PaymentProviderStatus> StatusAsync(GatewayProvider provider, CancellationToken ct)
    {
        var id = provider.Id; var since = clock.GetUtcNow().AddDays(-30);
        var row = await db.Set<ProviderSwitch>().AsNoTracking().SingleOrDefaultAsync(s => s.ProviderId == id, ct);
        var outcomes = await db.Set<TopUp>().AsNoTracking().Where(t => t.ProviderId == id && t.UpdatedAt >= since && (t.Status == TopUpStatus.Succeeded || t.Status == TopUpStatus.Failed)).Select(t => new { Good = t.Status == TopUpStatus.Succeeded })
            .Concat(db.Set<PaymentOperation>().AsNoTracking().Where(p => p.ProviderId == id && p.UpdatedAt >= since && p.Status != PaymentStatus.Pending).Select(p => new { Good = p.Status == PaymentStatus.Succeeded }))
            .Concat(db.Set<PayoutRequest>().AsNoTracking().Where(p => p.ProviderId == id && p.UpdatedAt >= since && (p.Status == PayoutStatus.Succeeded || p.Status == PayoutStatus.Failed)).Select(p => new { Good = p.Status == PayoutStatus.Succeeded }))
            .GroupBy(x => x.Good).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        int good = outcomes.Where(o => o.Key).Sum(o => o.Count), all = outcomes.Sum(o => o.Count);
        var enabled = row?.Enabled ?? true; var rate = all == 0 ? 10_000 : (int)(good * 10_000L / all);
        var matched = await db.Set<ProviderRecord>().Where(r => r.ProviderId == id).MaxAsync(r => r.ApprovedAt, ct);
        return new(id, provider.Name, !enabled ? "unavailable" : all >= 10 && rate < 8_000 ? "degraded" : "available", gateway.Mode, rate, row?.Version ?? 1, enabled, matched);
    }

    private string Describe(Domain.Payments.RefundRequest r) => $"{WalletReadService.Reference(r.PaymentId)} • {r.AmountMinor / 100:N0} ريال • {r.ReasonCode} • {(r.ToWallet ? "إلى المحفظة" : "إلى وسيلة الدفع الأصلية")}";
    private static Refund Map(Domain.Payments.RefundRequest r) => new(r.Id, r.PaymentId, RiderPaymentService.Yer(r.AmountMinor), r.Status.ToString().ToLowerInvariant(), r.Version, "RF-" + r.Id.ToString("N")[..8].ToUpperInvariant(), r.ReasonCode,
        TripId: r.TripId, RefundMethod: r.ToWallet ? "wallet" : "original", RequesterId: r.RequestedBy, CreatedAt: r.CreatedAt);
    private Reconciliation Map(ProviderRecord r) => new(r.OperationId, settlement.ProviderName(r.ProviderId), WalletReadService.Reference(r.OperationId), r.Reference,
        RiderPaymentService.Yer(r.InternalMinor), RiderPaymentService.Yer(r.ProviderMinor), !r.Matched ? "mismatch" : r.ApprovedAt is null ? "matched" : "approved", r.Version);
}
