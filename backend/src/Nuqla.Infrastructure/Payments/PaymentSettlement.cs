using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Common;
using Nuqla.Application.Payments;
using Nuqla.Application.Support;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Support;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Support;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.Infrastructure.Payments;

/// <summary>Turns a provider's final answer into wallet postings, exactly once. The provider is asked
/// outside any transaction; the answer is applied under the payment lock only if the operation still waits.</summary>
public sealed class PaymentSettlement(NuqlaDbContext db, IUnitOfWork work, IPaymentGateway gateway, WalletBook wallet, TimeProvider clock)
{
    /// <summary>Marks a payment made from the NUQLA wallet: no outside provider took part.</summary>
    public static readonly Guid WalletProvider = Guid.Parse("5b1f3c52-0d6e-4c1b-9a53-1d8f5a0c00ff");

    public async Task AdvanceAsync(Guid id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        if (await OrderAsync(id, ct) is not { } order) return;
        GatewayResult result;
        try { result = await gateway.ProcessAsync(order, ct); }
        catch (PaymentGatewayUnavailableException) { return; } // Still pending; the worker asks again.
        if (result.Status == PaymentStatus.Pending) return;
        await using var tx = await work.BeginAsync(PaymentService.LockKey, ct);
        db.ChangeTracker.Clear();
        if (await OrderAsync(id, ct) != order) return;
        var now = clock.GetUtcNow();
        var failure = result.Status == PaymentStatus.Succeeded ? null : ProviderFailure.Of(result.FailureCode);
        if (failure is null)
        {
            if (await db.Set<ProviderRecord>().AnyAsync(r => r.OperationId == id, ct)) return;
            db.Add(new ProviderRecord(id, order.ProviderId, result.Reference, order.AmountMinor, result.AmountMinor, now));
            // A different amount is never credited. It stays pending and shows as a mismatch for staff.
            if (result.AmountMinor != order.AmountMinor) { await tx.CommitAsync(ct); return; }
        }
        if (await db.Set<TopUp>().SingleOrDefaultAsync(t => t.Id == id, ct) is { } topUp)
        {
            topUp.Finish(failure, now < topUp.UpdatedAt ? topUp.UpdatedAt : now);
            if (failure is null) await wallet.PostAsync(WalletPostingKind.Funding, id, topUp.RiderId, topUp.AmountMinor, ct);
            await (failure is null
                ? NotifyAsync(topUp.RiderId, "شُحنت محفظتك", "أُضيف المبلغ إلى رصيدك. افتح المحفظة للتفاصيل.", "Wallet charged", "The amount was added to your balance. Open the wallet for details.", ct)
                : NotifyAsync(topUp.RiderId, "لم يكتمل الشحن", "لم يُضف شيء إلى رصيدك. افتح المحفظة وأعد المحاولة.", "Top-up not completed", "Nothing was added to your balance. Open the wallet to try again.", ct));
        }
        else if (await db.Set<PayoutRequest>().SingleOrDefaultAsync(p => p.Id == id, ct) is { } payout)
        {
            payout.Finish(failure, now < payout.UpdatedAt ? payout.UpdatedAt : now);
            await wallet.PostAsync(failure is null ? WalletPostingKind.Payout : WalletPostingKind.Release, id, payout.CaptainId, payout.AmountMinor, ct);
            await (failure is null
                ? NotifyAsync(payout.CaptainId, "حُولت أرباحك", "اكتمل طلب السحب. افتح طلبات السحب للتفاصيل.", "Withdrawal paid", "Your withdrawal was completed. Open withdrawals for details.", ct)
                : NotifyAsync(payout.CaptainId, "لم يكتمل طلب السحب", "أُعيد المبلغ إلى محفظتك. راجع بيانات السحب.", "Withdrawal not completed", "The amount is back in your wallet. Check your payout details.", ct));
        }
        else
        {
            var operation = await db.Set<PaymentOperation>().SingleAsync(p => p.Id == id, ct);
            await FinishAsync(operation, failure is null, now, ct);
        }
        await tx.CommitAsync(ct);
    }

    /// <summary>Confirms a fare, tip or refund inside the caller's transaction and moves the money it stands for.</summary>
    public async Task FinishAsync(PaymentOperation operation, bool succeeded, DateTimeOffset now, CancellationToken ct)
    {
        var status = succeeded ? PaymentStatus.Succeeded : PaymentStatus.Failed;
        operation.Confirm(status, now < operation.UpdatedAt ? operation.UpdatedAt : now);
        db.Add(new PaymentEventReceipt(operation.ProviderId, Guid.NewGuid(), operation.Id,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{operation.Id:N}:{operation.AmountMinor}:{status}"))), status, now));
        await db.SaveChangesAsync(ct);
        if (operation.Kind == PaymentKind.Refund)
        {
            var request = await db.Set<RefundRequest>().SingleAsync(r => r.Id == operation.ReferenceId, ct);
            request.Finish(succeeded, now < request.UpdatedAt ? request.UpdatedAt : now);
            if (succeeded && operation.ProviderId == WalletProvider)
                await wallet.PostAsync(WalletPostingKind.Refund, operation.Id, operation.RiderId, operation.AmountMinor, ct);
            if (succeeded) await NotifyAsync(operation.RiderId, "اكتمل الاسترداد", "أُعيد إليك مبلغ من رحلة سابقة. افتح المحفظة للتفاصيل.", "Refund completed", "An amount from a past trip was returned to you. Open your wallet for details.", ct);
            return;
        }
        var trip = await db.Set<TripLifecycle>().AsNoTracking().SingleAsync(t => t.Id == operation.TripId, ct);
        if (operation.Kind == PaymentKind.Fare)
        {
            if (!succeeded)
                await NotifyAsync(operation.RiderId, "لم يكتمل دفع الرحلة", "افتح الرحلة لتعيد المحاولة، أو ادفع للكابتن نقدًا.", "Trip payment not completed", "Open the trip to try again, or pay the captain in cash.", ct);
            await (succeeded
                ? NotifyAsync(trip.CaptainId!.Value, "دفع الراكب إلكترونيًا", "وصلت أجرة الرحلة. لا تستلم من الراكب نقدًا.", "The rider paid electronically", "The fare has arrived. Do not take cash from the rider.", ct)
                : NotifyAsync(trip.CaptainId!.Value, "لم يكتمل الدفع الإلكتروني", "لم تصل أجرة الرحلة. اطلبها من الراكب نقدًا.", "The electronic payment failed", "The fare did not arrive. Ask the rider for cash.", ct));
        }
        if (!succeeded) return;
        // The company bears any discount, so the captain's net never depends on it.
        var credit = operation.Kind == PaymentKind.Tip ? operation.AmountMinor : trip.FinalFareMinor!.Value - trip.FinalCommissionMinor!.Value;
        if (credit > 0) await wallet.PostAsync(WalletPostingKind.Earning, operation.Id, trip.CaptainId!.Value, credit, ct);
        if (operation.Kind != PaymentKind.Fare) return;
        // A captured fare is revenue at once, as a confirmed cash trip is: no staff step in between.
        await FinanceService.RecordOnCaptureAsync(db, operation, now, ct);
        await TipAutomaticallyAsync(operation, now, ct);
    }

    /// <summary>The rider asked for this share in advance. An empty wallet only skips the tip, never the fare.</summary>
    private async Task TipAutomaticallyAsync(PaymentOperation fare, DateTimeOffset now, CancellationToken ct)
    {
        var share = await db.Set<AutoTip>().Where(t => t.RiderId == fare.RiderId).Select(t => t.BasisPoints).SingleOrDefaultAsync(ct);
        // Whole rials only.
        var amount = (long)(fare.AmountMinor * (decimal)share / 10_000) / 100 * 100;
        if (amount <= 0 || (await wallet.BalanceAsync(fare.RiderId, ct)).Available < amount ||
            await db.Set<PaymentOperation>().AnyAsync(p => p.TripId == fare.TripId && p.Kind == PaymentKind.Tip && p.Status != PaymentStatus.Failed, ct)) return;
        await PayFromWalletAsync(PaymentOperation.Reserve(Guid.NewGuid(), Guid.NewGuid(), WalletProvider, fare.TripId, fare.RiderId, PaymentKind.Tip, null, amount, now), now, ct);
    }

    public async Task PayFromWalletAsync(PaymentOperation operation, DateTimeOffset now, CancellationToken ct)
    {
        db.Add(operation);
        await wallet.PostAsync(WalletPostingKind.Payment, operation.Id, operation.RiderId, operation.AmountMinor, ct);
        await FinishAsync(operation, true, now, ct);
    }

    /// <returns>Operations still waiting that were asked about.</returns>
    public async Task<int> AdvanceAllAsync(CancellationToken ct)
    {
        var waiting = await db.Set<TopUp>().AsNoTracking().Where(t => t.Status == TopUpStatus.Pending).Select(t => new { t.Id, At = t.UpdatedAt })
            .Concat(db.Set<PayoutRequest>().AsNoTracking().Where(p => p.Status == PayoutStatus.Processing).Select(p => new { p.Id, At = p.UpdatedAt }))
            .Concat(db.Set<PaymentOperation>().AsNoTracking().Where(p => p.Status == PaymentStatus.Pending).Select(p => new { p.Id, At = p.UpdatedAt }))
            // A recorded mismatch needs a person, not another question.
            .Where(x => !db.Set<ProviderRecord>().Any(r => r.OperationId == x.Id)).OrderBy(x => x.At).Take(200).ToListAsync(ct);
        // One operation the provider cannot handle must not hold back the ones after it. It is still reported.
        Exception? failure = null;
        foreach (var row in waiting)
        {
            try { await AdvanceAsync(row.Id, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { failure ??= e; }
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        return waiting.Count;
    }

    public string ProviderName(Guid id) => id == WalletProvider ? "محفظة فائد" + (gateway.Mode == "sandbox" ? " (تجريبية)" : "")
        : gateway.Providers.FirstOrDefault(p => p.Id == id)?.Name ?? "مزود سابق";

    private async Task<GatewayOrder?> OrderAsync(Guid id, CancellationToken ct) =>
        await db.Set<TopUp>().AsNoTracking().Where(t => t.Id == id && t.Status == TopUpStatus.Pending)
            .Select(t => new GatewayOrder(t.Id, GatewayDirection.Collect, t.ProviderId, t.AmountMinor, t.UpdatedAt, null)).SingleOrDefaultAsync(ct)
        ?? await db.Set<PayoutRequest>().AsNoTracking().Where(p => p.Id == id && p.Status == PayoutStatus.Processing)
            .Select(p => new GatewayOrder(p.Id, GatewayDirection.Payout, p.ProviderId, p.AmountMinor, p.UpdatedAt,
                db.Set<PayoutAccount>().Where(a => a.Id == p.AccountId).Select(a => a.Phone).FirstOrDefault())).SingleOrDefaultAsync(ct)
        ?? await db.Set<PaymentOperation>().AsNoTracking().Where(p => p.Id == id && p.Status == PaymentStatus.Pending)
            .Select(p => new GatewayOrder(p.Id, p.Kind == PaymentKind.Refund ? GatewayDirection.Refund : GatewayDirection.Collect, p.ProviderId, p.AmountMinor, p.CreatedAt, null))
            .SingleOrDefaultAsync(ct);

    public async Task NotifyAsync(Guid person, string title, string body, string englishTitle, string englishBody, CancellationToken ct)
    {
        var store = new SupportNoticeStore(db);
        // Someone who asked for deletion reads on their return why there is money in the wallet. They have no device left to push to.
        var p = await store.GetActivePreferencesAsync(person, ct) ?? await db.Set<UserAccount>().AsNoTracking()
            .Where(a => a.Id == person && a.Status == "pendingDeletion" && !a.Phone.StartsWith(UserAccount.ErasedPhone)).Select(a => new SupportNoticePreferences(a.Language, false)).SingleOrDefaultAsync(ct);
        if (p is not null)
            store.Stage(new RecipientNotice(person, p.Language == "en" ? englishTitle : title, p.Language == "en" ? englishBody : body, "payment", clock.GetUtcNow()), p.PushEnabled);
    }
}
