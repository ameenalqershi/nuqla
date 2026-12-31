using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Authorization;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.Infrastructure.Payments;

/// <summary>What a rider does with money: top up, send, pay a finished trip and tip. Staff read the same payments in their scope.</summary>
public sealed class RiderPaymentService(NuqlaDbContext db, IIdempotentCommand commands, IPaymentGateway gateway, PaymentSettlement settlement,
    WalletBook wallet, ElectronicPaymentPolicy policy, TimeProvider clock) : IAutoTipStore
{
    private sealed class Row
    {
        public Guid Id { get; init; }
        public string Kind { get; init; } = "";
        public Guid RiderId { get; init; }
        public Guid? TripId { get; init; }
        public Guid ProviderId { get; init; }
        public long AmountMinor { get; init; }
        /// <summary>0 pending, 1 succeeded, 2 failed.</summary>
        public int State { get; init; }
        public string? Failure { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public long Version { get; init; }
    }

    public async Task<RiderPaymentProviderPage> ProvidersAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        Require(actor, actor.Role == "captain" ? "captain" : "rider");
        var (page, next) = PaymentCursor.Page(gateway.Providers, cursor, limit);
        var off = await db.Set<ProviderSwitch>().Where(s => !s.Enabled).Select(s => s.ProviderId).ToListAsync(ct);
        return new(page.Select(p => new RiderPaymentProvider(p.Id, p.Name, !off.Contains(p.Id))).ToArray(), next);
    }

    public async Task<TopUpQuote> QuoteTopUpAsync(AuthenticatedActor actor, TopUpQuoteRequest request, CancellationToken ct)
    {
        Require(actor, "rider");
        CheckAmount(request.Amount);
        await RequireProviderAsync(request.PaymentMethodId, ct);
        var now = clock.GetUtcNow();
        await using var tx = await QuotingAsync(actor, ct);
        await db.Set<TopUp>().Where(t => t.RiderId == actor.Id && t.Status == TopUpStatus.Quoted && t.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        if (await db.Set<TopUp>().CountAsync(t => t.RiderId == actor.Id && t.Status == TopUpStatus.Quoted, ct) >= 20) throw TooMany();
        var quote = new TopUp(actor.Id, request.PaymentMethodId, request.Amount.MinorUnits, now, policy.QuoteLifetime);
        db.Add(quote);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(quote.Id, Yer(quote.AmountMinor), Yer(0), Yer(quote.AmountMinor), quote.ExpiresAt);
    }

    public async Task<PaymentIntent> TopUpAsync(AuthenticatedActor actor, TopUpRequest request, string key, CancellationToken ct)
    {
        Require(actor, "rider");
        var id = await commands.ExecuteAsync(actor.Id, "createTopUp", key, request, PaymentService.LockKey, async () =>
        {
            var quote = await db.Set<TopUp>().SingleOrDefaultAsync(t => t.Id == request.QuoteId && t.RiderId == actor.Id, ct) ?? throw AppFault.Missing();
            await RequireProviderAsync(quote.ProviderId, ct);
            // Deleting the account takes the same lock, so no money starts towards one that was just deleted.
            if (!await db.Set<UserAccount>().AnyAsync(a => a.Id == actor.Id && a.Status == "active", ct)) throw AppFault.Forbidden();
            if (await db.Set<TopUp>().CountAsync(t => t.RiderId == actor.Id && t.Status == TopUpStatus.Pending, ct) >= 3)
                throw Conflict("لديك عمليات شحن لم تنتهِ. انتظر نتيجتها أولًا");
            try { quote.Submit(clock.GetUtcNow()); }
            catch (InvalidOperationException) { throw Conflict("انتهت صلاحية المراجعة. راجع الشحن مرة أخرى"); }
            return quote.Id;
        }, ct);
        return await ReadAsync(actor, id, ct);
    }

    public async Task<TransferQuote> QuoteTransferAsync(AuthenticatedActor actor, TransferQuoteRequest request, CancellationToken ct)
    {
        Require(actor, "rider");
        CheckAmount(request.Amount);
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (notes is { Length: > 200 }) throw AppFault.Invalid("الملاحظات طويلة");
        if (!Regex.IsMatch(request.RecipientPhone, @"\A\+9677[0-9]{8}\z")) throw AppFault.Invalid("أدخل رقم هاتف يمني صحيحًا");
        var now = clock.GetUtcNow();
        // Every lookup leaves a row for an hour, a quote or a miss, so phone numbers cannot be tried one after another.
        await using var tx = await QuotingAsync(actor, ct);
        await db.Set<WalletTransfer>().Where(t => t.SenderId == actor.Id && t.CompletedAt == null && t.CreatedAt <= now.AddHours(-1)).ExecuteDeleteAsync(ct);
        await db.Set<MissedRecipient>().Where(m => m.SenderId == actor.Id && m.At <= now.AddHours(-1)).ExecuteDeleteAsync(ct);
        if (await db.Set<WalletTransfer>().CountAsync(t => t.SenderId == actor.Id && t.CompletedAt == null, ct) +
            await db.Set<MissedRecipient>().CountAsync(m => m.SenderId == actor.Id, ct) >= 20) throw TooMany();
        var recipient = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(a => a.Phone == request.RecipientPhone && a.Role == "rider" && a.Status == "active", ct);
        if (recipient is null) throw await MissedAsync(new AppFault(404, "recipient_not_found", "لا يوجد حساب راكب نشط بهذا الرقم"));
        if (recipient.Id == actor.Id) throw AppFault.Invalid("لا يمكنك التحويل إلى محفظتك");
        if ((await wallet.BalanceAsync(actor.Id, ct)).Available < request.Amount.MinorUnits)
            throw await MissedAsync(new AppFault(409, "insufficient_balance", "رصيد محفظتك لا يكفي لهذه العملية"));
        var transfer = new WalletTransfer(actor.Id, recipient.Id, request.Amount.MinorUnits, notes, now, policy.QuoteLifetime);
        db.Add(transfer);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(transfer.Id, Hidden(recipient.FullName), "•••• " + recipient.Phone[^3..], Yer(transfer.AmountMinor), Yer(0), Yer(transfer.AmountMinor), transfer.ExpiresAt);

        // Either refusal tells whether the number has an account, so it counts like a quote.
        async Task<AppFault> MissedAsync(AppFault refusal)
        {
            db.Add(new MissedRecipient(actor.Id, now));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return refusal;
        }
    }

    /// <summary>One quote of a rider at a time, so requests that arrive together cannot pass the limit side by side.</summary>
    private async Task<IDbContextTransaction> QuotingAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"wallet-quotes:" + actor.Id}, 0))", ct);
        return tx;
    }

    public Task<TransferReceipt> TransferAsync(AuthenticatedActor actor, TransferRequest request, string key, CancellationToken ct)
    {
        Require(actor, "rider");
        return commands.ExecuteAsync(actor.Id, "transferFunds", key, request, PaymentService.LockKey, async () =>
        {
            var transfer = await db.Set<WalletTransfer>().SingleOrDefaultAsync(t => t.Id == request.QuoteId && t.SenderId == actor.Id, ct) ?? throw AppFault.Missing();
            var now = clock.GetUtcNow();
            try { transfer.Complete(now); }
            catch (InvalidOperationException) { throw Conflict("انتهت صلاحية المراجعة. راجع التحويل مرة أخرى"); }
            if ((await db.Database.SqlQuery<string>($"""SELECT "Status" AS "Value" FROM identity.accounts WHERE "Id" = {transfer.RecipientId} FOR SHARE""").ToListAsync(ct)).SingleOrDefault() != "active")
                throw Conflict("لم يعد حساب المستفيد نشطًا");
            await wallet.PostAsync(WalletPostingKind.Transfer, transfer.Id, actor.Id, transfer.AmountMinor, ct, transfer.RecipientId);
            await settlement.NotifyAsync(transfer.RecipientId, "وصلك تحويل", "أُضيف مبلغ إلى محفظتك من راكب آخر.", "You received a transfer", "Another rider added an amount to your wallet.", ct);
            return new TransferReceipt(transfer.Id, Yer(transfer.AmountMinor), "completed", transfer.CompletedAt!.Value);
        }, ct);
    }

    /// <summary>Pays a finished trip instead of cash. Once this is recorded the captain can no longer confirm cash for it.</summary>
    public async Task<PaymentIntent> PayAsync(AuthenticatedActor actor, PaymentRequest request, string key, CancellationToken ct)
    {
        Require(actor, "rider");
        var fromWallet = request.PaymentMethodId == PaymentSettlement.WalletProvider;
        var id = await commands.ExecuteAsync(actor.Id, "createPayment", key, request, PaymentService.LockKey, async () =>
        {
            var trip = await CompletedAsync(actor, request.TripId, ct);
            if (trip.CashConfirmedAt is not null || await db.Set<PaymentOperation>().AnyAsync(p => p.TripId == trip.Id && p.Kind == PaymentKind.Fare && p.Status != PaymentStatus.Failed, ct))
                throw Conflict("سُجّل دفع هذه الرحلة من قبل");
            if (trip.AmountDueMinor is not > 0) throw Conflict("لا يوجد مبلغ مطلوب لهذه الرحلة");
            if (request.Amount.Currency != "YER" || request.Amount.MinorUnits != trip.AmountDueMinor) throw Conflict("تغير مبلغ الرحلة. حدّث الصفحة وأعد المحاولة");
            if (!fromWallet) await RequireProviderAsync(request.PaymentMethodId, ct);
            var now = clock.GetUtcNow();
            var payment = PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(), request.PaymentMethodId, trip.Id, actor.Id, PaymentKind.Fare, null, trip.AmountDueMinor.Value, now);
            if (fromWallet) await settlement.PayFromWalletAsync(payment, now, ct); else db.Add(payment);
            return payment.Id;
        }, ct);
        return await ReadAsync(actor, id, ct);
    }

    public async Task<PaymentIntent> TipAsync(AuthenticatedActor actor, TipRequest request, string key, CancellationToken ct)
    {
        Require(actor, "rider");
        var id = await commands.ExecuteAsync(actor.Id, "createTip", key, request, PaymentService.LockKey, async () =>
        {
            var trip = await CompletedAsync(actor, request.TripId, ct);
            if (request.Amount.Currency != "YER" || request.Amount.MinorUnits < 1 || request.Amount.MinorUnits > trip.FinalFareMinor) throw AppFault.Invalid("الإكرامية لا تتجاوز أجرة الرحلة");
            if (await db.Set<PaymentOperation>().AnyAsync(p => p.TripId == trip.Id && p.Kind == PaymentKind.Tip && p.Status != PaymentStatus.Failed, ct))
                throw Conflict("أضفت إكرامية لهذه الرحلة من قبل");
            var now = clock.GetUtcNow();
            var tip = PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(), PaymentSettlement.WalletProvider, trip.Id, actor.Id, PaymentKind.Tip, null, request.Amount.MinorUnits, now);
            await settlement.PayFromWalletAsync(tip, now, ct);
            return tip.Id;
        }, ct);
        return await ReadAsync(actor, id, ct);
    }

    public async Task<PaymentIntent> GetAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        Require(actor, "rider", "pay-02.getPayment");
        return await ReadAsync(actor, id, ct);
    }

    public async Task<PaymentIntentPage> ListAsync(AuthenticatedActor actor, string? cursor, int limit, CancellationToken ct)
    {
        Require(actor, "rider", "pay-02.listPayments");
        var after = PaymentCursor.Read(cursor, limit);
        var rows = Visible(actor, "pay-02.listPayments");
        if (after is { } last)
        {
            if (!await rows.AnyAsync(r => r.Id == last.Id && r.CreatedAt == last.At, ct)) throw PaymentCursor.Invalid();
            rows = rows.Where(r => r.CreatedAt < last.At || r.CreatedAt == last.At && r.Id.CompareTo(last.Id) < 0);
        }
        var page = await rows.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(limit + 1).ToListAsync(ct);
        var shown = page.Take(limit).ToArray();
        return new(await MapAsync(shown, ct), page.Count > limit ? PaymentCursor.Of(shown[^1].CreatedAt, shown[^1].Id) : null);
    }

    public async Task<PaymentReceipt> ReceiptAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        Require(actor, "rider", "pay-02.getPaymentReceipt");
        var payment = await Visible(actor, "pay-02.getPaymentReceipt").SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw AppFault.Missing();
        if (payment.State != 1) throw Conflict("يصدر الإيصال بعد نجاح العملية");
        return new(payment.Id, WalletReadService.Reference(payment.Id), Yer(payment.AmountMinor), Yer(0), Yer(payment.AmountMinor), "succeeded", payment.UpdatedAt, settlement.ProviderName(payment.ProviderId));
    }

    public Task<int> ReadAsync(Guid rider, CancellationToken ct) => db.Set<AutoTip>().Where(t => t.RiderId == rider).Select(t => t.BasisPoints).SingleOrDefaultAsync(ct);
    public async Task StageAsync(Guid rider, int basisPoints, CancellationToken ct)
    {
        if (!AutoTip.Choices.Contains(basisPoints)) throw AppFault.Invalid("اختر نسبة من القائمة");
        var row = await db.Set<AutoTip>().SingleOrDefaultAsync(t => t.RiderId == rider, ct);
        if (row is null) { if (basisPoints == 0) return; db.Add(row = new(rider)); }
        row.Set(basisPoints);
    }

    private async Task<PaymentIntent> ReadAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        const string permission = "pay-02.getPayment";
        if (!await Visible(actor, permission).AnyAsync(r => r.Id == id, ct)) throw AppFault.Missing();
        await settlement.AdvanceAsync(id, ct);
        return (await MapAsync([await Visible(actor, permission).SingleAsync(r => r.Id == id, ct)], ct)).Single();
    }

    /// <summary>Both kinds of payment in one shape.</summary>
    private IQueryable<Row> Visible(AuthenticatedActor actor, string permission)
    {
        var topUps = db.Set<TopUp>().AsNoTracking().Where(t => t.Status != TopUpStatus.Quoted);
        var operations = db.Set<PaymentOperation>().AsNoTracking();
        if (actor.Role == "rider") { topUps = topUps.Where(t => t.RiderId == actor.Id); operations = operations.Where(p => p.RiderId == actor.Id); }
        else
        {
            var now = clock.GetUtcNow();
            var riders = StaffScope.Resources(db, actor.Id, permission, "rider", now); var trips = StaffScope.Resources(db, actor.Id, permission, "trip", now);
            topUps = topUps.Where(t => riders.Contains(t.RiderId)); operations = operations.Where(p => trips.Contains(p.TripId));
        }
        return topUps.Select(t => new Row { Id = t.Id, Kind = "topUp", RiderId = t.RiderId, TripId = null, ProviderId = t.ProviderId, AmountMinor = t.AmountMinor,
                State = t.Status == TopUpStatus.Pending ? 0 : t.Status == TopUpStatus.Succeeded ? 1 : 2, Failure = t.FailureCode, CreatedAt = t.CreatedAt, UpdatedAt = t.UpdatedAt, Version = t.Version })
            .Concat(operations.Select(p => new Row { Id = p.Id, Kind = p.Kind == PaymentKind.Fare ? "fare" : p.Kind == PaymentKind.Tip ? "tip" : "refund", RiderId = p.RiderId, TripId = p.TripId, ProviderId = p.ProviderId, AmountMinor = p.AmountMinor,
                State = p.Status == PaymentStatus.Pending ? 0 : p.Status == PaymentStatus.Succeeded ? 1 : 2, Failure = null, CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt, Version = p.Version }));
    }

    private async Task<PaymentIntent[]> MapAsync(IReadOnlyList<Row> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray();
        var returned = await db.Set<PaymentOperation>().AsNoTracking().Where(p => p.ParentId != null && ids.Contains(p.ParentId.Value) && p.Status == PaymentStatus.Succeeded)
            .GroupBy(p => p.ParentId!.Value).Select(g => new { g.Key, Total = g.Sum(p => p.AmountMinor) }).ToDictionaryAsync(g => g.Key, g => g.Total, ct);
        return rows.Select(r =>
        {
            var back = returned.GetValueOrDefault(r.Id);
            return new PaymentIntent(r.Id, WalletReadService.Reference(r.Id), Yer(r.AmountMinor),
                r.State == 0 ? "pending" : r.State == 2 ? "failed" : back >= r.AmountMinor ? "refunded" : "succeeded", r.UpdatedAt, r.Version,
                FailureCode: r.State == 2 ? r.Failure ?? "declined" : null, Fee: Yer(0), Total: Yer(r.AmountMinor), ProviderName: settlement.ProviderName(r.ProviderId),
                Kind: r.Kind, TripId: r.TripId, Refunded: back > 0 ? Yer(back) : null);
        }).ToArray();
    }

    private async Task<TripLifecycle> CompletedAsync(AuthenticatedActor actor, Guid id, CancellationToken ct)
    {
        var trip = await db.Set<TripLifecycle>().AsNoTracking().SingleOrDefaultAsync(t => t.Id == id && t.RiderId == actor.Id, ct) ?? throw AppFault.Missing();
        if (trip.Status != TripLifecycleStatus.Completed || trip.CaptainId is null || trip.FinalFareMinor is null || trip.FinalCommissionMinor is null) throw Conflict("يتاح الدفع بعد انتهاء الرحلة");
        return trip;
    }

    private async Task RequireProviderAsync(Guid id, CancellationToken ct)
    {
        if (gateway.Providers.All(p => p.Id != id)) throw AppFault.Invalid("اختر بوابة دفع من القائمة");
        if (await db.Set<ProviderSwitch>().AnyAsync(s => s.ProviderId == id && !s.Enabled, ct)) throw Conflict("هذه البوابة متوقفة الآن. اختر بوابة أخرى");
    }

    private void CheckAmount(Money amount)
    {
        if (amount.Currency != "YER" || amount.MinorUnits % 100 != 0 || amount.MinorUnits < policy.MinimumMinor || amount.MinorUnits > policy.MaximumMinor)
            throw AppFault.Invalid($"أدخل مبلغًا بين {policy.MinimumMinor / 100:N0} و{policy.MaximumMinor / 100:N0} ريال");
    }

    internal static void Require(AuthenticatedActor actor, string role, string? staffPermission = null)
    {
        if (actor.Id == Guid.Empty || actor.SessionId == Guid.Empty || actor.Role != role &&
            (staffPermission is null || actor.Role != "control" || !actor.Permissions.Contains(staffPermission, StringComparer.Ordinal))) throw AppFault.Forbidden();
    }
    internal static Money Yer(long minor) => new(minor, "YER");
    internal static AppFault Conflict(string text) => new(409, "state_conflict", text);
    private static AppFault TooMany() => new(429, "rate_limited", "محاولات كثيرة. حاول بعد قليل");
    /// <summary>The first name and one letter: enough to notice a wrong number, no more.</summary>
    private static string Hidden(string? name)
    {
        var parts = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "راكب فائد" : parts.Length == 1 ? parts[0] : $"{parts[0]} {parts[^1][0]}.";
    }
}
