using System.Net;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Payments;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Payments;
using static Nuqla.IntegrationTests.AdversarialFinance.FinancialHost;

namespace Nuqla.IntegrationTests.AdversarialFinance;

public sealed class ProviderFailureTests
{
    // The external provider is a boundary stub. The host, transactions and ledger are real.
    private sealed class ControlledGateway : IPaymentGateway
    {
        public string Mode=>"sandbox";
        public IReadOnlyList<GatewayProvider> Providers { get; }=new SandboxPaymentGateway(TimeProvider.System,TimeSpan.Zero).Providers;
        public bool Unavailable { get; set; }
        public bool Pending { get; set; }=true;
        public long Difference { get; set; }
        public Task<GatewayResult> ProcessAsync(GatewayOrder order,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(Unavailable)throw new PaymentGatewayUnavailableException("test outage");
            return Task.FromResult(new GatewayResult(Pending?PaymentStatus.Pending:PaymentStatus.Succeeded,"TEST-"+order.OperationId,checked(order.AmountMinor+Difference)));
        }
    }
    [PostgresFact]
    public async Task Provider_outage_keeps_payment_pending_then_recovery_credits_once()
    {
        var gateway=new ControlledGateway{Unavailable=true};await using var h=await CreateAsync(gateway);
        var p=await h.TopUp(500000);Assert.Equal("pending",p.Status);Assert.Equal((0L,0L),await h.Balance(h.Rider));
        await h.Work();await h.AssertPosting(WalletPostingKind.Funding,0,0);
        gateway.Unavailable=false;gateway.Pending=false;
        await h.Work();await h.Work();
        Assert.Equal("succeeded",(await h.Get<PaymentIntent>(h.Rider,$"payments/{p.Id}")).Status);
        Assert.Equal((500000L,0L),await h.Balance(h.Rider));await h.AssertPosting(WalletPostingKind.Funding,1,500000);
    }
    [PostgresFact]
    public async Task Provider_amount_mismatch_is_quarantined_without_credit_or_approval()
    {
        var gateway=new ControlledGateway();await using var h=await CreateAsync(gateway);var p=await h.TopUp(500000);
        gateway.Pending=false;gateway.Difference=100;
        Assert.Equal("pending",(await h.Get<PaymentIntent>(h.Rider,$"payments/{p.Id}")).Status);await h.Work();
        Assert.Equal((0L,0L),await h.Balance(h.Rider));await h.AssertPosting(WalletPostingKind.Funding,0,0);
        await using var db=h.Db();var record=await db.Set<ProviderRecord>().SingleAsync();
        Assert.Equal((500000L,500100L),(record.InternalMinor,record.ProviderMinor));
        await Status(HttpStatusCode.Conflict,h.Send(h.First,HttpMethod.Post,$"reconciliations/{p.Id}/decision",new Decision("approve"),version:1));
    }
    [PostgresFact]
    public async Task Successful_payout_consumes_hold_exactly_once_after_worker_retries()
    {
        var gateway=new ControlledGateway();await using var h=await CreateAsync(gateway);await h.CreditCaptain();var account=await h.PayoutAccount();
        var w=await h.Post<Withdrawal>(h.Captain,"withdrawals",new WithdrawalRequest(Money(150000),account.Id));
        await h.Post<Withdrawal>(h.First,$"withdrawals/{w.Id}/decision",new Decision("approve"),version:1);
        Assert.Equal((50000L,150000L),await h.Balance(h.Captain));
        gateway.Unavailable=true;await h.Work();Assert.Equal((50000L,150000L),await h.Balance(h.Captain));
        gateway.Unavailable=false;gateway.Pending=false;await h.Work();await h.Work();
        Assert.Equal("succeeded",(await h.Get<Withdrawal>(h.Captain,$"withdrawals/{w.Id}")).Status);
        Assert.Equal((50000L,0L),await h.Balance(h.Captain));await h.AssertPosting(WalletPostingKind.Payout,1,150000);await h.AssertPosting(WalletPostingKind.Release,0,0);
    }
    [PostgresFact]
    public async Task Switched_off_provider_blocks_new_money_but_completes_existing_order()
    {
        await using var h=await CreateAsync();var p=await h.TopUp(500000);
        await Ok<PaymentProviderStatus>(h.Send(h.First,HttpMethod.Put,$"payment-providers/{h.Provider}",new PaymentProviderUpdate(false,"sandbox"),version:1));
        await Status(HttpStatusCode.Conflict,h.Send(h.Rider,HttpMethod.Post,"wallet/top-up-quotes",new TopUpQuoteRequest(Money(100000),h.Provider)));
        h.Clock.Now=h.Clock.Now.AddSeconds(4);await h.Work();
        Assert.Equal("succeeded",(await h.Get<PaymentIntent>(h.Rider,$"payments/{p.Id}")).Status);
        Assert.Equal((500000L,0L),await h.Balance(h.Rider));await h.AssertPosting(WalletPostingKind.Funding,1,500000);
    }
}
