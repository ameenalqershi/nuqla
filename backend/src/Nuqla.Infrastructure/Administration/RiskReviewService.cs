using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Administration;

/// <summary>What counts as unusual. Proposed values; the owner adjusts them in the deployment.</summary>
public sealed record RiskPolicy(int FailedTopUps, int DuplicateMinutes, int QuickTransferMinutes, int QuickTransferPercent,
    long MinimumMinor, int WithdrawalMultiple, int PairTripsPerDay)
{
    public void Validate()
    {
        if (FailedTopUps is < 2 or > 100 || DuplicateMinutes is < 1 or > 60 || QuickTransferMinutes is < 1 or > 1440 || QuickTransferPercent is < 10 or > 100 ||
            MinimumMinor < 0 || WithdrawalMultiple is < 2 or > 100 || PairTripsPerDay is < 2 or > 50) throw new InvalidOperationException("Risk policy is out of range.");
    }
}

/// <summary>Looks at the last day for unusual operations. An operation is reported once, and an
/// account has at most one waiting review for the same kind of warning.</summary>
public sealed class RiskDetector(NuqlaDbContext db, RiskPolicy policy, TimeProvider clock)
{
    private sealed record Found(string Rule, Guid Operation, Guid Account, string Role, long Amount, string Evidence);

    public async Task<int> ScanAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        now = now.AddTicks(-(now.UtcTicks % 10));
        var found = new List<Found>();
        await TopUpsAsync(found, now, ct);
        await TransfersAsync(found, now, ct);
        await WithdrawalsAsync(found, now, ct);
        await PairsAsync(found, now, ct);
        if (found.Count == 0) return 0;

        await using var tx = await new EfUnitOfWork(db).BeginAsync("admin:risk", ct);
        var operations = found.Select(f => f.Operation).ToArray(); var accounts = found.Select(f => f.Account).ToArray();
        var known = await db.Set<RiskReview>().AsNoTracking().Where(r => operations.Contains(r.OperationId) || r.Status == RiskReviewStatus.Pending && accounts.Contains(r.AccountId))
            .Select(r => new { r.Rule, r.OperationId, r.AccountId, Pending = r.Status == RiskReviewStatus.Pending }).ToListAsync(ct);
        var added = new HashSet<(string, Guid)>();
        foreach (var f in found)
        {
            if (known.Any(k => k.Rule == f.Rule && (k.OperationId == f.Operation || k.Pending && k.AccountId == f.Account)) || !added.Add((f.Rule, f.Account))) continue;
            db.Add(new RiskReview(f.Rule, f.Operation, f.Account, f.Role, f.Amount, f.Evidence, now));
        }
        if (added.Count > 0) await tx.CommitAsync(ct);
        return added.Count;
    }

    // Every rule reads only what already happened: a row dated after now (a clock behind, or a bad import) is never evidence.
    private async Task TopUpsAsync(List<Found> found, DateTimeOffset now, CancellationToken ct)
    {
        var hour = now.AddHours(-1); var day = now.AddDays(-1);
        var failed = await db.Set<TopUp>().AsNoTracking().Where(t => t.Status == TopUpStatus.Failed && t.UpdatedAt >= hour && t.UpdatedAt <= now).GroupBy(t => t.RiderId)
            .Where(g => g.Count() >= policy.FailedTopUps).Select(g => new { Rider = g.Key, Count = g.Count(), Amount = g.Sum(t => t.AmountMinor) }).ToListAsync(ct);
        foreach (var row in failed)
        {
            var last = await db.Set<TopUp>().AsNoTracking().Where(t => t.RiderId == row.Rider && t.Status == TopUpStatus.Failed && t.UpdatedAt >= hour && t.UpdatedAt <= now).OrderByDescending(t => t.UpdatedAt).ThenBy(t => t.Id).Select(t => t.Id).FirstAsync(ct);
            found.Add(new("failed_top_ups", last, row.Rider, "rider", row.Amount, $"{row.Count} محاولات شحن فاشلة خلال ساعة"));
        }
        var window = TimeSpan.FromMinutes(policy.DuplicateMinutes);
        var paid = db.Set<TopUp>().AsNoTracking().Where(t => t.Status == TopUpStatus.Succeeded && t.CreatedAt >= day && t.CreatedAt <= now);
        var twice = await (from a in paid from b in paid where a.RiderId == b.RiderId && a.AmountMinor == b.AmountMinor && a.ProviderId == b.ProviderId && a.Id != b.Id &&
            a.CreatedAt <= b.CreatedAt && b.CreatedAt - a.CreatedAt <= window orderby b.CreatedAt select new { b.Id, b.RiderId, b.AmountMinor }).Take(200).ToListAsync(ct);
        found.AddRange(twice.Select(t => new Found("duplicate_payment", t.Id, t.RiderId, "rider", t.AmountMinor, $"عمليتا شحن بالمبلغ نفسه خلال {policy.DuplicateMinutes} دقائق")));
    }

    private async Task TransfersAsync(List<Found> found, DateTimeOffset now, CancellationToken ct)
    {
        var day = now.AddDays(-1); var window = TimeSpan.FromMinutes(policy.QuickTransferMinutes);
        var rows = await db.Set<WalletTransfer>().AsNoTracking().Where(t => t.CompletedAt >= day && t.CompletedAt <= now && t.AmountMinor >= policy.MinimumMinor).Select(t => new
        {
            t.Id, t.SenderId, t.AmountMinor,
            Added = db.Set<TopUp>().Where(u => u.RiderId == t.SenderId && u.Status == TopUpStatus.Succeeded && u.UpdatedAt <= t.CompletedAt && t.CompletedAt - u.UpdatedAt <= window).Sum(u => u.AmountMinor),
        }).Where(t => t.Added > 0 && t.AmountMinor * 100 >= t.Added * policy.QuickTransferPercent).Take(200).ToListAsync(ct);
        found.AddRange(rows.Select(t => new Found("quick_transfer", t.Id, t.SenderId, "rider", t.AmountMinor, $"تحويل معظم المبلغ خلال {policy.QuickTransferMinutes} دقيقة من شحنه")));
    }

    private async Task WithdrawalsAsync(List<Found> found, DateTimeOffset now, CancellationToken ct)
    {
        var day = now.AddDays(-1);
        var recent = db.Set<PayoutRequest>().AsNoTracking().Where(p => p.CreatedAt >= day && p.CreatedAt <= now);
        var large = await recent.Where(p => p.AmountMinor >= policy.MinimumMinor).Select(p => new
        {
            p.Id, p.CaptainId, p.AmountMinor,
            Before = db.Set<PayoutRequest>().Where(o => o.CaptainId == p.CaptainId && o.Status == PayoutStatus.Succeeded && o.CreatedAt < p.CreatedAt).Count(),
            Total = db.Set<PayoutRequest>().Where(o => o.CaptainId == p.CaptainId && o.Status == PayoutStatus.Succeeded && o.CreatedAt < p.CreatedAt).Sum(o => o.AmountMinor),
        }).Where(p => p.Before >= 3 && p.AmountMinor * p.Before >= p.Total * policy.WithdrawalMultiple).Take(200).ToListAsync(ct);
        found.AddRange(large.Select(p => new Found("unusual_withdrawal", p.Id, p.CaptainId, "captain", p.AmountMinor, $"السحب أكبر من {policy.WithdrawalMultiple} أضعاف متوسط سحوباته")));
        var shared = await (from p in recent join a in db.Set<PayoutAccount>().AsNoTracking() on p.AccountId equals a.Id
            where a.Phone != "" && db.Set<PayoutAccount>().Any(o => o.Phone == a.Phone && o.CaptainId != a.CaptainId) select new { p.Id, p.CaptainId, p.AmountMinor }).Take(200).ToListAsync(ct);
        found.AddRange(shared.Select(p => new Found("shared_payout_account", p.Id, p.CaptainId, "captain", p.AmountMinor, "رقم المحفظة نفسه مستخدم لدى كابتن آخر")));
    }

    /// <summary>The same rider and captain again and again: coupons and weekly goals pay for such trips, also in cash.</summary>
    private async Task PairsAsync(List<Found> found, DateTimeOffset now, CancellationToken ct)
    {
        var day = now.AddDays(-1);
        var pairs = await db.Set<TripLifecycle>().AsNoTracking().Where(t => t.Status == TripLifecycleStatus.Completed && t.CompletedAt >= day && t.CompletedAt <= now && t.CaptainId != null)
            .GroupBy(t => new { t.RiderId, t.CaptainId }).Where(g => g.Count() >= policy.PairTripsPerDay)
            .Select(g => new { g.Key.RiderId, g.Key.CaptainId, Count = g.Count(), Amount = g.Sum(t => t.FinalFareMinor ?? 0) }).Take(200).ToListAsync(ct);
        foreach (var pair in pairs)
        {
            var last = await db.Set<TripLifecycle>().AsNoTracking().Where(t => t.RiderId == pair.RiderId && t.CaptainId == pair.CaptainId && t.Status == TripLifecycleStatus.Completed &&
                t.CompletedAt >= day && t.CompletedAt <= now)
                .OrderByDescending(t => t.CompletedAt).ThenBy(t => t.Id).Select(t => t.Id).FirstAsync(ct);
            found.Add(new("repeated_pair", last, pair.CaptainId!.Value, "captain", pair.Amount, $"{pair.Count} رحلات مع الراكب نفسه خلال يوم"));
        }
    }
}

/// <summary>The reviews staff see, inside their city, and the decision they take.</summary>
public sealed class RiskReviewService(NuqlaDbContext db, IIdempotentCommand commands, TimeProvider clock)
{
    private const string Read = "pay-02.getFraudReview", List = "pay-02.listFraudReviews", Act = "pay-02.decideFraudReview";

    public async Task<FraudReviewPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", List);
        var after = PaymentCursor.ReadGrouped(cursor, limit);
        var rows = InScope(actor, List).AsNoTracking();
        if (after is { } last)
        {
            PaymentCursor.RequireGroup(last.Group, await rows.Where(r => r.Id == last.Id && r.CreatedAt == last.At).Select(r => (bool?)(r.Status == RiskReviewStatus.Pending)).SingleOrDefaultAsync(ct));
            var waiting = last.Group == PaymentCursor.Waiting;
            rows = rows.Where(r => r.Id != last.Id && (waiting && r.Status != RiskReviewStatus.Pending || (r.Status == RiskReviewStatus.Pending) == waiting && (r.CreatedAt < last.At || r.CreatedAt == last.At && r.Id.CompareTo(last.Id) < 0)));
        }
        var page = await rows.OrderByDescending(r => r.Status == RiskReviewStatus.Pending).ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(limit + 1).ToListAsync(ct);
        return new(page.Take(limit).Select(Map).ToArray(), page.Count > limit ? PaymentCursor.Of(page[limit - 1].Status == RiskReviewStatus.Pending ? PaymentCursor.Waiting : PaymentCursor.Decided, page[limit - 1].CreatedAt, page[limit - 1].Id) : null);
    }

    public async Task<FraudReview> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", Read);
        return Map(await InScope(actor, Read).AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw AppFault.Missing());
    }

    /// <summary>"approve" means the operation is sound, "reject" confirms the suspicion. Neither blocks the
    /// account: suspending one is a separate action with its own approval.</summary>
    public async Task<FraudReview> DecideAsync(AuthenticatedActor actor, Guid id, Decision decision, long version, string key, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "control", Act);
        var sound = decision.Approves(RiskReview.Reasons);
        await commands.ExecuteAsync(actor.Id, "decideFraudReview", key, new { id, version, decision }, "admin:risk", async () =>
        {
            if (!await InScope(actor, Act).AnyAsync(r => r.Id == id, ct)) throw AppFault.Missing();
        }, async () =>
        {
            // The staff scope is a no-tracking query, so the row is loaded apart from it.
            var row = await db.Set<RiskReview>().SingleAsync(r => r.Id == id, ct);
            if (row.Version != version) throw AppFault.Version();
            if (row.Status != RiskReviewStatus.Pending) throw RiderPaymentService.Conflict("اتُخذ القرار في هذه المراجعة من قبل");
            var now = clock.GetUtcNow();
            try { row.Decide(actor.Id, sound ? null : decision.ReasonCode, now.AddTicks(-(now.UtcTicks % 10))); }
            catch (InvalidOperationException) { throw RiderPaymentService.Conflict("لا يمكن اتخاذ القرار قبل وقت رصد المراجعة"); }
            db.Add(new AuditEntry(actor.Id, "risk.decide", "risk", id, "بانتظار المراجعة", (sound ? "سليمة" : "اشتباه مؤكد") + (string.IsNullOrWhiteSpace(decision.Notes) ? "" : " • " + decision.Notes.Trim()), row.DecidedAt!.Value));
            return id;
        }, ct);
        return Map(await db.Set<RiskReview>().AsNoTracking().SingleAsync(r => r.Id == id, ct));
    }

    private IQueryable<RiskReview> InScope(AuthenticatedActor actor, string permission)
    {
        var now = clock.GetUtcNow();
        var riders = StaffScope.Resources(db, actor.Id, permission, "rider", now); var captains = StaffScope.Resources(db, actor.Id, permission, "captain", now);
        return db.Set<RiskReview>().Where(r => r.AccountRole == "rider" ? riders.Contains(r.AccountId) : captains.Contains(r.AccountId));
    }

    private static FraudReview Map(RiskReview r) => new(Id: r.Id, Reference: "F-" + r.Id.ToString("N")[..5].ToUpperInvariant(), AlertType: r.Rule, PaymentId: r.OperationId,
        Amount: new(r.AmountMinor, "YER"), AccountReference: (r.AccountRole == "rider" ? "R-" : "C-") + r.AccountId.ToString("N")[..8].ToUpperInvariant(), EvidenceSummary: r.Evidence,
        Status: r.Status switch { RiskReviewStatus.Pending => "pending", RiskReviewStatus.Cleared => "approved", _ => "rejected" }, Version: r.Version,
        AccountId: r.AccountId, AccountRole: r.AccountRole, CreatedAt: r.CreatedAt, ReasonCode: r.ReasonCode, DecidedAt: r.DecidedAt);
}
