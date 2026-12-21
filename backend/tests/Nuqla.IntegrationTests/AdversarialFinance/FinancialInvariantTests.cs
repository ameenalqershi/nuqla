using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Wallets;
using static Nuqla.IntegrationTests.AdversarialFinance.FinancialHost;
using RefundRequest = Nuqla.Contracts.V1.RefundRequest;

namespace Nuqla.IntegrationTests.AdversarialFinance;

public sealed class FinancialInvariantTests
{
    // A common start gate dispatches independent HTTP requests together; each has its own DbContext.
    private static async Task<T[]> Race<T>(int n, Func<int,Task<T>> send)
    {
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks=Enumerable.Range(0,n).Select(async i=>{ await gate.Task; return await send(i); }).ToArray();
        gate.SetResult(); return await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(60));
    }
    private static async Task Balanced(FinancialHost h)
    { await using var db=h.Db(); var r=await new WalletReconciliationService(db).ReconcileAsync(default); Assert.True(r.Balanced,$"Journal inconsistent: available {r.AvailableMinor}, held {r.HeldMinor}, external net {r.FundingMinor}"); }

    [PostgresFact]
    public async Task Transfer_replayed_concurrently_has_one_receipt_and_one_posting()
    {
        await using var h=await CreateAsync(); await h.Fund(); var q=await h.Quote(70000); var key=Guid.NewGuid().ToString("N");
        var receipts=await Race(8,_=>h.Post<TransferReceipt>(h.Rider,"wallet/transfers",new TransferRequest(q.Id),key));
        Assert.Single(receipts.Select(r=>r.Id).Distinct());
        Assert.Equal((430000L,0L),await h.Balance(h.Rider)); Assert.Equal((70000L,0L),await h.Balance(h.Friend));
        await h.AssertPosting(WalletPostingKind.Transfer,1,70000); await Balanced(h);
    }
    [PostgresFact]
    public async Task Concurrent_distinct_transfers_cannot_overspend_and_loser_rolls_back()
    {
        await using var h=await CreateAsync(); await h.Fund(100000);
        var quotes=new[]{await h.Quote(70000),await h.Quote(70000)};
        var results=await Race(2,i=>h.Send(h.Rider,HttpMethod.Post,"wallet/transfers",new TransferRequest(quotes[i].Id)));
        try { Assert.Single(results,r=>r.IsSuccessStatusCode); Assert.Single(results,r=>r.StatusCode==HttpStatusCode.Conflict); }
        finally { foreach(var r in results)r.Dispose(); }
        Assert.Equal((30000L,0L),await h.Balance(h.Rider)); Assert.Equal((70000L,0L),await h.Balance(h.Friend));
        await using var db=h.Db(); Assert.Equal(1,await db.Set<WalletTransfer>().CountAsync(t=>t.CompletedAt!=null));
        await h.AssertPosting(WalletPostingKind.Transfer,1,70000); await Balanced(h);
    }
    [PostgresFact]
    public async Task Same_key_with_different_transfer_payload_is_rejected_without_second_debit()
    {
        await using var h=await CreateAsync(); await h.Fund(); var a=await h.Quote(10000); var b=await h.Quote(20000); var key=Guid.NewGuid().ToString("N");
        await h.Post<TransferReceipt>(h.Rider,"wallet/transfers",new TransferRequest(a.Id),key);
        await Status(HttpStatusCode.Conflict,h.Send(h.Rider,HttpMethod.Post,"wallet/transfers",new TransferRequest(b.Id),key));
        Assert.Equal((490000L,0L),await h.Balance(h.Rider)); await h.AssertPosting(WalletPostingKind.Transfer,1,10000);
    }
    [PostgresFact]
    public async Task Expired_quote_cannot_move_money()
    {
        await using var h=await CreateAsync(); await h.Fund(); var q=await h.Quote(10000); h.Clock.Now=q.ExpiresAt.AddSeconds(1);
        await Status(HttpStatusCode.Conflict,h.Send(h.Rider,HttpMethod.Post,"wallet/transfers",new TransferRequest(q.Id)));
        Assert.Equal((500000L,0L),await h.Balance(h.Rider)); await h.AssertPosting(WalletPostingKind.Transfer,0,0);
    }
    [PostgresFact]
    public async Task Recipient_suspended_after_quote_cannot_receive_money()
    {
        await using var h=await CreateAsync(); await h.Fund(); var q=await h.Quote(10000);
        await using(var db=h.Db()){(await db.Set<UserAccount>().SingleAsync(a=>a.Id==h.Friend.Id)).Suspend();await db.SaveChangesAsync();}
        await Status(HttpStatusCode.Conflict,h.Send(h.Rider,HttpMethod.Post,"wallet/transfers",new TransferRequest(q.Id)));
        Assert.Equal((500000L,0L),await h.Balance(h.Rider)); await h.AssertPosting(WalletPostingKind.Transfer,0,0);
    }
    [PostgresFact]
    public async Task Another_rider_cannot_redeem_a_quote_or_read_a_payment()
    {
        await using var h=await CreateAsync(); var p=await h.TopUp(500000);
        await Status(HttpStatusCode.NotFound,h.Send(h.Friend,HttpMethod.Get,$"payments/{p.Id}"));
        h.Clock.Now=h.Clock.Now.AddSeconds(4); await h.Get<PaymentIntent>(h.Rider,$"payments/{p.Id}");
        var q=await h.Quote(10000);
        await Status(HttpStatusCode.NotFound,h.Send(h.Friend,HttpMethod.Post,"wallet/transfers",new TransferRequest(q.Id)));
        Assert.Equal((500000L,0L),await h.Balance(h.Rider)); Assert.Equal((0L,0L),await h.Balance(h.Friend));
    }
    [PostgresFact]
    public async Task Concurrent_provider_completion_credits_topup_exactly_once()
    {
        await using var h=await CreateAsync(); var p=await h.TopUp(500000); Assert.Equal((0L,0L),await h.Balance(h.Rider));
        h.Clock.Now=h.Clock.Now.AddSeconds(4);
        var replies=await Race(8,_=>h.Get<PaymentIntent>(h.Rider,$"payments/{p.Id}")); Assert.All(replies,r=>Assert.Equal("succeeded",r.Status));
        Assert.Equal((500000L,0L),await h.Balance(h.Rider)); await h.AssertPosting(WalletPostingKind.Funding,1,500000); await Balanced(h);
    }
    [PostgresFact]
    public async Task Failed_and_expired_topups_never_credit_wallet()
    {
        await using var h=await CreateAsync(); var refused=await h.TopUp(101300); var expired=await h.TopUp(101400);
        h.Clock.Now=h.Clock.Now.AddSeconds(4); Assert.Equal("failed",(await h.Get<PaymentIntent>(h.Rider,$"payments/{refused.Id}")).Status);
        h.Clock.Now=h.Clock.Now.AddMinutes(11); await h.Work();
        Assert.Equal("expired",(await h.Get<PaymentIntent>(h.Rider,$"payments/{expired.Id}")).FailureCode);
        Assert.Equal((0L,0L),await h.Balance(h.Rider)); await h.AssertPosting(WalletPostingKind.Funding,0,0);
    }
    [PostgresFact]
    public async Task Invalid_topup_amounts_are_rejected_without_creating_quotes()
    {
        await using var h=await CreateAsync();
        foreach(var amount in new[]{new Money(0,"YER"),new Money(-10000,"YER"),new Money(10001,"YER"),new Money(long.MaxValue,"YER"),new Money(10000,"USD")})
            await Status(HttpStatusCode.BadRequest,h.Send(h.Rider,HttpMethod.Post,"wallet/top-up-quotes",new TopUpQuoteRequest(amount,h.Provider)));
        await using var db=h.Db(); Assert.Empty(await db.Set<TopUp>().ToListAsync()); Assert.Equal((0L,0L),await h.Balance(h.Rider));
    }
    [PostgresFact]
    public async Task Concurrent_withdrawal_replay_holds_money_once()
    {
        await using var h=await CreateAsync(); await h.CreditCaptain(); var account=await h.PayoutAccount();var key=Guid.NewGuid().ToString("N");
        var replies=await Race(6,_=>h.Post<Withdrawal>(h.Captain,"withdrawals",new WithdrawalRequest(Money(150000),account.Id),key));
        Assert.Single(replies.Select(r=>r.Id).Distinct()); Assert.Equal((50000L,150000L),await h.Balance(h.Captain));
        await h.AssertPosting(WalletPostingKind.Hold,1,150000);await Balanced(h);
    }
    [PostgresFact]
    public async Task Competing_withdrawals_create_one_hold_and_rejection_replay_releases_once()
    {
        await using var h=await CreateAsync(); await h.CreditCaptain(); var account=await h.PayoutAccount();
        var results=await Race(2,_=>h.Send(h.Captain,HttpMethod.Post,"withdrawals",new WithdrawalRequest(Money(150000),account.Id)));
        Guid id;
        try { Assert.Single(results,r=>r.IsSuccessStatusCode);Assert.Single(results,r=>r.StatusCode==HttpStatusCode.Conflict); id=(await Ok<Withdrawal>(Task.FromResult(results.Single(r=>r.IsSuccessStatusCode)))).Id; }
        finally{foreach(var r in results)r.Dispose();}
        var key=Guid.NewGuid().ToString("N");
        await Race(4,_=>h.Post<Withdrawal>(h.First,$"withdrawals/{id}/decision",new Decision("reject","wrong_account"),key,1));
        Assert.Equal((200000L,0L),await h.Balance(h.Captain)); await h.AssertPosting(WalletPostingKind.Release,1,150000); await Balanced(h);
    }
    [PostgresFact]
    public async Task Provider_payout_failure_releases_exact_hold_once_under_concurrent_reads()
    {
        await using var h=await CreateAsync();await h.CreditCaptain();var account=await h.PayoutAccount();
        var w=await h.Post<Withdrawal>(h.Captain,"withdrawals",new WithdrawalRequest(Money(101300),account.Id));
        await h.Post<Withdrawal>(h.First,$"withdrawals/{w.Id}/decision",new Decision("approve"),version:1);
        h.Clock.Now=h.Clock.Now.AddSeconds(4);
        var replies=await Race(6,_=>h.Get<Withdrawal>(h.Captain,$"withdrawals/{w.Id}"));Assert.All(replies,r=>Assert.Equal("failed",r.Status));
        Assert.Equal((200000L,0L),await h.Balance(h.Captain));await h.AssertPosting(WalletPostingKind.Release,1,101300);await h.AssertPosting(WalletPostingKind.Payout,0,0);await Balanced(h);
    }
    [PostgresFact]
    public async Task Withdrawal_owner_and_staff_city_scope_are_enforced()
    {
        await using var h=await CreateAsync();await h.CreditCaptain();var account=await h.PayoutAccount();
        await Status(HttpStatusCode.NotFound,h.Send(h.OtherCaptain,HttpMethod.Post,"withdrawals",new WithdrawalRequest(Money(10000),account.Id)));
        var w=await h.Post<Withdrawal>(h.Captain,"withdrawals",new WithdrawalRequest(Money(10000),account.Id));
        await Status(HttpStatusCode.NotFound,h.Send(h.OtherCaptain,HttpMethod.Get,$"withdrawals/{w.Id}"));
        await Status(HttpStatusCode.NotFound,h.Send(h.Far,HttpMethod.Post,$"withdrawals/{w.Id}/decision",new Decision("approve"),version:1));
        await Status(HttpStatusCode.Forbidden,h.Send(h.Reader,HttpMethod.Post,$"withdrawals/{w.Id}/decision",new Decision("approve"),version:1));
        Assert.Equal((190000L,10000L),await h.Balance(h.Captain)); await h.AssertPosting(WalletPostingKind.Payout,0,0);
    }
    [PostgresFact]
    public async Task Cash_and_wallet_race_can_settle_the_trip_only_once()
    {
        await using var h=await CreateAsync();await h.Fund();
        var results=await Race(2,i=>i==0?h.Send(h.Captain,HttpMethod.Post,$"trips/{h.TripId}/cash-confirmation",version:5):h.Send(h.Rider,HttpMethod.Post,"payments",new PaymentRequest(h.TripId,PaymentSettlement.WalletProvider,Money(100000))));
        bool walletWon;
        try { Assert.Single(results,r=>r.IsSuccessStatusCode);Assert.All(results.Where(r=>!r.IsSuccessStatusCode),r=>Assert.Equal(HttpStatusCode.Conflict,r.StatusCode));walletWon=results[1].IsSuccessStatusCode; }
        finally{foreach(var r in results)r.Dispose();}
        Assert.Equal((walletWon?400000L:500000L,0L),await h.Balance(h.Rider));Assert.Equal((walletWon?90000L:0L,0L),await h.Balance(h.Captain));
        await h.AssertPosting(WalletPostingKind.Payment,walletWon?1:0,walletWon?100000:0);await Balanced(h);
    }
    [PostgresFact]
    public async Task Wrong_fare_and_foreign_trip_cannot_debit_wallet()
    {
        await using var h=await CreateAsync();await h.Fund();
        await Status(HttpStatusCode.Conflict,h.Send(h.Rider,HttpMethod.Post,"payments",new PaymentRequest(h.TripId,PaymentSettlement.WalletProvider,Money(99999))));
        await Status(HttpStatusCode.NotFound,h.Send(h.Friend,HttpMethod.Post,"payments",new PaymentRequest(h.TripId,PaymentSettlement.WalletProvider,Money(100000))));
        Assert.Equal((500000L,0L),await h.Balance(h.Rider));await h.AssertPosting(WalletPostingKind.Payment,0,0);
    }
    [PostgresFact]
    public async Task Concurrent_partial_refunds_cannot_reserve_more_than_paid()
    {
        await using var h=await CreateAsync();await h.Fund();var payment=await h.Pay();
        var results=await Race(2,i=>h.Send(i==0?h.First:h.Second,HttpMethod.Post,"refunds",new RefundRequest(payment.Id,Money(70000),"wrong_amount","wallet")));
        try { Assert.Single(results,r=>r.IsSuccessStatusCode);Assert.Single(results,r=>r.StatusCode==HttpStatusCode.Conflict); }
        finally{foreach(var r in results)r.Dispose();}
        await using var db=h.Db();Assert.Equal(70000,await db.Set<Nuqla.Domain.Payments.RefundRequest>().SumAsync(r=>r.AmountMinor));
        Assert.Equal((400000L,0L),await h.Balance(h.Rider));await h.AssertPosting(WalletPostingKind.Refund,0,0);
    }
    [PostgresFact]
    public async Task Concurrent_refund_decision_replay_credits_once()
    {
        await using var h=await CreateAsync();await h.Fund();var payment=await h.Pay();
        var refund=await h.Post<Refund>(h.First,"refunds",new RefundRequest(payment.Id,Money(70000),"wrong_amount","wallet"));var key=Guid.NewGuid().ToString("N");
        await Race(6,_=>h.Post<Refund>(h.Second,$"refunds/{refund.Id}/decision",new Decision("approve"),key,1));
        Assert.Equal((470000L,0L),await h.Balance(h.Rider));Assert.Equal((90000L,0L),await h.Balance(h.Captain));
        await h.AssertPosting(WalletPostingKind.Refund,1,70000);await Balanced(h);
    }
    [PostgresFact]
    public async Task Database_failure_between_debit_and_earning_rolls_back_and_same_key_can_retry()
    {
        await using var h=await CreateAsync();await h.Fund();var key=Guid.NewGuid().ToString("N");
        await using(var db=h.Db()) await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION public.reject_test_earning() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW."Kind"='Earning' THEN RAISE EXCEPTION 'injected test storage failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER reject_test_earning BEFORE INSERT ON wallet.postings FOR EACH ROW EXECUTE FUNCTION public.reject_test_earning();
            """);
        await Status(HttpStatusCode.InternalServerError,h.Send(h.Rider,HttpMethod.Post,"payments",new PaymentRequest(h.TripId,PaymentSettlement.WalletProvider,Money(100000)),key));
        Assert.Equal((500000L,0L),await h.Balance(h.Rider));Assert.Equal((0L,0L),await h.Balance(h.Captain));
        await h.AssertPosting(WalletPostingKind.Payment,0,0);await h.AssertPosting(WalletPostingKind.Earning,0,0);
        await using(var db=h.Db()) { Assert.Empty(await db.Set<PaymentOperation>().ToListAsync());await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_test_earning ON wallet.postings; DROP FUNCTION public.reject_test_earning();"); }
        await h.Pay(key);Assert.Equal((400000L,0L),await h.Balance(h.Rider));Assert.Equal((90000L,0L),await h.Balance(h.Captain));await Balanced(h);
    }
    [PostgresFact]
    public async Task City_scoped_staff_cannot_read_another_city_reconciliation()
    {
        await using var h=await CreateAsync();await h.Fund();var p=await h.Pay();
        // An external fare produces a provider statement; top-up is associated with a rider in this city.
        await using var db=h.Db();var record=await db.Set<ProviderRecord>().SingleAsync();
        await Status(HttpStatusCode.NotFound,h.Send(h.Far,HttpMethod.Get,$"reconciliations/{record.OperationId}"));
    }
    [PostgresFact]
    public async Task City_scoped_staff_cannot_approve_another_city_reconciliation()
    {
        await using var h=await CreateAsync();await h.Fund();await h.Pay();
        await using var db=h.Db();var record=await db.Set<ProviderRecord>().SingleAsync();
        await Status(HttpStatusCode.NotFound,h.Send(h.Far,HttpMethod.Post,$"reconciliations/{record.OperationId}/decision",new Decision("approve"),version:1));
    }
    [PostgresFact]
    public async Task Same_city_staff_can_read_and_approve_without_a_second_employee()
    {
        await using var h=await CreateAsync();await h.Fund();await h.Pay();
        Guid id;await using(var db=h.Db())id=(await db.Set<ProviderRecord>().SingleAsync()).OperationId;
        Assert.Equal("matched",(await h.Get<Reconciliation>(h.First,$"reconciliations/{id}")).Status);
        var key=Guid.NewGuid().ToString("N");
        var approved=await h.Post<Reconciliation>(h.First,$"reconciliations/{id}/decision",new Decision("approve"),key,1);
        Assert.Equal("approved",approved.Status);Assert.Equal(2,approved.Version);
        Assert.Equal(approved,await h.Post<Reconciliation>(h.First,$"reconciliations/{id}/decision",new Decision("approve"),key,1));
        await using var check=h.Db();var persisted=await check.Set<ProviderRecord>().SingleAsync();
        Assert.Equal(h.First.Id,persisted.ApprovedBy);Assert.Equal(2,persisted.Version);
    }
    [PostgresFact]
    public async Task Reconciliation_list_contains_own_city_but_excludes_other_city()
    {
        await using var h=await CreateAsync();await h.Fund();await h.Pay();
        var own=await h.Get<ReconciliationPage>(h.First,"reconciliations");Assert.Single(own.Items);
        var outside=await h.Get<ReconciliationPage>(h.Far,"reconciliations");Assert.Empty(outside.Items);
    }

}
