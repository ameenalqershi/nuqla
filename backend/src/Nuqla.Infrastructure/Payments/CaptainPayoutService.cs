using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.Infrastructure.Payments;

/// <summary>A captain asks to withdraw electronic earnings, staff of the captain's city decide, and the provider pays.</summary>
public sealed class CaptainPayoutService(NuqlaDbContext db, IIdempotentCommand commands, IPaymentGateway gateway, PaymentSettlement settlement,
    WalletBook wallet, ElectronicPaymentPolicy policy, TimeProvider clock)
{
    public static readonly string[] Rejections = ["wrong_account", "needs_review", "suspicious"];

    public async Task<PayoutMethodPage> AccountsAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "captain");
        var after = PaymentCursor.Read(cursor, limit);
        var rows = db.Set<PayoutAccount>().AsNoTracking().Where(a => a.CaptainId == actor.Id && a.Phone != "");
        if (after is { } last)
        {
            if (!await rows.AnyAsync(a => a.Id == last.Id && a.CreatedAt == last.At, ct)) throw PaymentCursor.Invalid();
            rows = rows.Where(a => a.CreatedAt < last.At || a.CreatedAt == last.At && a.Id.CompareTo(last.Id) < 0);
        }
        var off = await SwitchedOffAsync(ct);
        var page = await rows.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Take(limit + 1).ToListAsync(ct);
        return new(page.Take(limit).Select(a => Map(a, off)).ToArray(), page.Count > limit ? PaymentCursor.Of(page[limit - 1].CreatedAt, page[limit - 1].Id) : null);
    }

    public Task<PayoutMethod> AddAccountAsync(AuthenticatedActor actor, PayoutMethodInput input, string key, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "captain");
        return commands.ExecuteAsync(actor.Id, "createPayoutMethod", key, input, "payout-accounts:" + actor.Id, async () =>
        {
            await CheckAsync(input, ct);
            var off = await SwitchedOffAsync(ct);
            if (await db.Set<PayoutAccount>().SingleOrDefaultAsync(a => a.CaptainId == actor.Id && a.ProviderId == input.ProviderId && a.Phone == input.AccountPhone, ct) is { } same) return Map(same, off);
            if (await db.Set<PayoutAccount>().CountAsync(a => a.CaptainId == actor.Id, ct) >= 10) throw RiderPaymentService.Conflict("بلغت الحد الأقصى للحسابات. عدّل حسابًا موجودًا");
            var account = new PayoutAccount(actor.Id, input.ProviderId, input.AccountPhone, clock.GetUtcNow());
            db.Add(account);
            return Map(account, off);
        }, ct);
    }

    /// <summary>Corrects a wallet number. Earlier withdrawals keep the account they were paid to, and one
    /// that is still open keeps the number from changing under the staff member who reviews it.</summary>
    public async Task<PayoutMethod> UpdateAccountAsync(AuthenticatedActor actor, Guid id, PayoutMethodInput input, long version, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "captain");
        await using var tx = await new EfUnitOfWork(db).BeginAsync("payout-accounts:" + actor.Id, ct);
        await CheckAsync(input, ct);
        var account = await db.Set<PayoutAccount>().SingleOrDefaultAsync(a => a.Id == id && a.CaptainId == actor.Id && a.Phone != "", ct) ?? throw AppFault.Missing();
        if (account.Version != version) throw AppFault.Version();
        if (account.ProviderId == input.ProviderId && account.Phone == input.AccountPhone) return Map(account, await SwitchedOffAsync(ct));
        if (await db.Set<PayoutRequest>().AnyAsync(p => p.AccountId == id && (p.Status == PayoutStatus.Pending || p.Status == PayoutStatus.Processing), ct))
            throw RiderPaymentService.Conflict("يوجد طلب سحب مفتوح إلى هذه المحفظة. عدّلها بعد انتهائه");
        if (await db.Set<PayoutAccount>().AnyAsync(a => a.CaptainId == actor.Id && a.Id != id && a.ProviderId == input.ProviderId && a.Phone == input.AccountPhone, ct))
            throw RiderPaymentService.Conflict("هذه المحفظة مسجلة لديك من قبل");
        account.Change(input.ProviderId, input.AccountPhone);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Map(account, await SwitchedOffAsync(ct));
    }

    public async Task<Withdrawal> RequestAsync(AuthenticatedActor actor, WithdrawalRequest request, string key, CancellationToken ct)
    {
        RiderPaymentService.Require(actor, "captain");
        if (request.Amount.Currency != "YER" || request.Amount.MinorUnits < policy.MinimumMinor || request.Amount.MinorUnits > policy.MaximumMinor)
            throw AppFault.Invalid($"أدخل مبلغًا بين {policy.MinimumMinor / 100:N0} و{policy.MaximumMinor / 100:N0} ريال");
        var id = await commands.ExecuteAsync(actor.Id, "requestWithdrawal", key, request, PaymentService.LockKey, async () =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"payout-accounts:" + actor.Id}, 0))", ct);
            var account = await db.Set<PayoutAccount>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.PayoutMethodId && a.CaptainId == actor.Id && a.Phone != "", ct) ?? throw AppFault.Missing();
            if ((await SwitchedOffAsync(ct)).Contains(account.ProviderId)) throw RiderPaymentService.Conflict("هذه المحفظة متوقفة الآن. اختر محفظة أخرى");
            if (await db.Set<PayoutRequest>().AnyAsync(p => p.CaptainId == actor.Id && (p.Status == PayoutStatus.Pending || p.Status == PayoutStatus.Processing), ct))
                throw RiderPaymentService.Conflict("لديك طلب سحب قيد المراجعة");
            // The account may have been added a moment ago by a server whose clock is ahead of this one.
            var now = clock.GetUtcNow();
            var payout = new PayoutRequest(account, request.Amount.MinorUnits, now < account.CreatedAt ? account.CreatedAt : now);
            db.Add(payout);
            await wallet.PostAsync(WalletPostingKind.Hold, payout.Id, actor.Id, payout.AmountMinor, ct);
            return payout.Id;
        }, ct);
        return await GetAsync(actor, id, ct);
    }

    public async Task<Withdrawal> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        const string permission = "fin-01.getWithdrawal";
        RiderPaymentService.Require(actor, "captain", permission);
        if (!await Visible(actor, permission).AnyAsync(p => p.Id == id, ct)) throw AppFault.Missing();
        await settlement.AdvanceAsync(id, ct);
        return (await MapAsync([await Visible(actor, permission).SingleAsync(p => p.Id == id, ct)], ct)).Single();
    }

    /// <summary>A captain reads newest first; staff see what waits for them first.</summary>
    public async Task<WithdrawalPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        const string permission = "fin-01.listWithdrawals";
        RiderPaymentService.Require(actor, "captain", permission);
        var rows = Visible(actor, permission);
        if (actor.Role == "captain")
        {
            if (PaymentCursor.Read(cursor, limit) is { } seen)
            {
                if (!await rows.AnyAsync(p => p.Id == seen.Id && p.CreatedAt == seen.At, ct)) throw PaymentCursor.Invalid();
                rows = rows.Where(p => p.CreatedAt < seen.At || p.CreatedAt == seen.At && p.Id.CompareTo(seen.Id) < 0);
            }
            rows = rows.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id);
        }
        else
        {
            if (PaymentCursor.ReadGrouped(cursor, limit) is { } last)
            {
                PaymentCursor.RequireGroup(last.Group, await rows.Where(p => p.Id == last.Id && p.CreatedAt == last.At).Select(p => (bool?)(p.Status == PayoutStatus.Pending)).SingleOrDefaultAsync(ct));
                var waiting = last.Group == PaymentCursor.Waiting;
                rows = rows.Where(p => p.Id != last.Id && (waiting && p.Status != PayoutStatus.Pending || (p.Status == PayoutStatus.Pending) == waiting && (p.CreatedAt < last.At || p.CreatedAt == last.At && p.Id.CompareTo(last.Id) < 0)));
            }
            rows = rows.OrderByDescending(p => p.Status == PayoutStatus.Pending).ThenByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id);
        }
        var page = await rows.Take(limit + 1).ToListAsync(ct);
        var shown = page.Take(limit).ToArray();
        string Next(PayoutRequest p) => actor.Role == "captain" ? PaymentCursor.Of(p.CreatedAt, p.Id)
            : PaymentCursor.Of(p.Status == PayoutStatus.Pending ? PaymentCursor.Waiting : PaymentCursor.Decided, p.CreatedAt, p.Id);
        return new(await MapAsync(shown, ct), page.Count > limit ? Next(shown[^1]) : null);
    }

    public async Task<Withdrawal> DecideAsync(AuthenticatedActor actor, Guid id, Decision decision, long version, string key, CancellationToken ct)
    {
        const string permission = "fin-01.decideWithdrawal";
        RiderPaymentService.Require(actor, "control", permission);
        var approve = decision.Approves(Rejections);
        await commands.ExecuteAsync(actor.Id, "decideWithdrawal", key, new { id, version, decision }, PaymentService.LockKey, async () =>
        {
            if (!await Visible(actor, permission).AnyAsync(p => p.Id == id, ct)) throw AppFault.Missing();
        }, async () =>
        {
            var payout = await db.Set<PayoutRequest>().SingleAsync(p => p.Id == id, ct);
            if (payout.Version != version) throw AppFault.Version();
            var now = clock.GetUtcNow();
            try { payout.Decide(actor.Id, approve, decision.ReasonCode, now); }
            catch (InvalidOperationException) { throw RiderPaymentService.Conflict("اتُخذ قرار في هذا الطلب من قبل"); }
            if (!approve)
            {
                await wallet.PostAsync(WalletPostingKind.Release, payout.Id, payout.CaptainId, payout.AmountMinor, ct);
                await settlement.NotifyAsync(payout.CaptainId, "رُفض طلب السحب", "أُعيد المبلغ إلى محفظتك. افتح طلبات السحب للتفاصيل.", "Withdrawal declined", "The amount is back in your wallet. Open withdrawals for details.", ct);
            }
            db.Add(new AuditEntry(actor.Id, approve ? "withdrawal.approve" : "withdrawal.reject", "withdrawal", payout.Id, null, $"{payout.AmountMinor / 100:N0} ريال • {settlement.ProviderName(payout.ProviderId)} {payout.MaskedAccount}", now));
            return true;
        }, ct);
        await settlement.AdvanceAsync(id, ct);
        return (await MapAsync([await db.Set<PayoutRequest>().AsNoTracking().SingleAsync(p => p.Id == id, ct)], ct)).Single();
    }

    private IQueryable<PayoutRequest> Visible(AuthenticatedActor actor, string permission)
    {
        var rows = db.Set<PayoutRequest>().AsNoTracking();
        if (actor.Role == "captain") return rows.Where(p => p.CaptainId == actor.Id);
        var captains = StaffScope.Resources(db, actor.Id, permission, "captain", clock.GetUtcNow());
        return rows.Where(p => captains.Contains(p.CaptainId));
    }

    private async Task<Withdrawal[]> MapAsync(IReadOnlyList<PayoutRequest> rows, CancellationToken ct)
    {
        var ids = rows.Select(p => p.CaptainId).Distinct().ToArray();
        var names = await db.Set<UserAccount>().AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName, ct);
        return rows.Select(p => new Withdrawal(p.Id, RiderPaymentService.Yer(p.AmountMinor), p.Status.ToString().ToLowerInvariant(), p.Version, "W-" + p.Id.ToString("N")[..8].ToUpperInvariant(),
            ReasonCode: p.ReasonCode, CaptainName: string.IsNullOrWhiteSpace(names.GetValueOrDefault(p.CaptainId)) ? null : names[p.CaptainId],
            ProviderName: settlement.ProviderName(p.ProviderId), MaskedAccount: p.MaskedAccount, CreatedAt: p.CreatedAt)).ToArray();
    }

    private async Task CheckAsync(PayoutMethodInput input, CancellationToken ct)
    {
        if (gateway.Providers.All(p => p.Id != input.ProviderId)) throw AppFault.Invalid("اختر محفظة من القائمة");
        if (!Regex.IsMatch(input.AccountPhone, @"\A\+9677[0-9]{8}\z")) throw AppFault.Invalid("أدخل رقم المحفظة: تسعة أرقام تبدأ بـ7");
        if ((await SwitchedOffAsync(ct)).Contains(input.ProviderId)) throw RiderPaymentService.Conflict("هذه المحفظة متوقفة الآن. اختر محفظة أخرى");
    }

    private Task<List<Guid>> SwitchedOffAsync(CancellationToken ct) => db.Set<ProviderSwitch>().Where(s => !s.Enabled).Select(s => s.ProviderId).ToListAsync(ct);
    private PayoutMethod Map(PayoutAccount a, List<Guid> off) => new(a.Id, a.ProviderId, settlement.ProviderName(a.ProviderId), a.Masked, !off.Contains(a.ProviderId), a.Version);
}

internal static class DecisionRules
{
    /// <summary>True to approve. A rejection must give one of the known reasons.</summary>
    public static bool Approves(this Decision decision, string[] rejections)
    {
        if (decision.Notes is { Length: > 500 }) throw AppFault.Invalid("الملاحظات طويلة");
        return decision.DecisionValue switch
        {
            "approve" => true,
            "reject" when rejections.Contains(decision.ReasonCode, StringComparer.Ordinal) => false,
            "reject" => throw AppFault.Invalid("اختر سبب الرفض"),
            _ => throw AppFault.Invalid("القرار غير صالح"),
        };
    }
}
