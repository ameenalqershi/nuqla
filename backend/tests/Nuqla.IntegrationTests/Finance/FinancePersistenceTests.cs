using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Finance;

public sealed class FinancePersistenceTests
{
    private sealed class Clock(DateTimeOffset now):TimeProvider
    { public override DateTimeOffset GetUtcNow()=>now; }
    private sealed class Authority(ApprovedEarning? earning=null,ApprovedWithdrawal? withdrawal=null,
        ApprovedPayoutTransition? transition=null):IFinanceAuthority
    {
        public Task<ApprovedEarning?> ReadEarningAsync(AuthenticatedActor actor,Guid paymentId,CancellationToken ct)=>Task.FromResult(earning);
        public Task<ApprovedWithdrawal?> ReadWithdrawalAsync(AuthenticatedActor actor,Guid reference,CancellationToken ct)=>Task.FromResult(withdrawal);
        public Task<ApprovedPayoutTransition?> ReadTransitionAsync(AuthenticatedActor actor,Guid withdrawalId,long version,WithdrawalStatus next,CancellationToken ct)=>Task.FromResult(transition);
    }
    private sealed class RefundAuthority(ApprovedPayment p):IPaymentAuthority
    {public Task<ApprovedPayment?> ReadApprovedAsync(AuthenticatedActor a,PaymentKind k,Guid r,CancellationToken ct)=>Task.FromResult<ApprovedPayment?>(p);}
    private sealed class NoVerifier:IPaymentEventVerifier
    {public VerifiedPaymentEvent Verify(Guid p,ReadOnlyMemory<byte> b,ReadOnlyMemory<byte> s,DateTimeOffset n)=>throw new InvalidOperationException();}

    [PostgresFact]
    public async Task Final_collection_creates_one_payable_and_concurrent_withdrawals_cannot_exceed_it()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_fin_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        NuqlaDbContext Open()=>new(options.Options);
        var now=new DateTimeOffset(2026,12,15,10,0,0,TimeSpan.Zero);
        var clock=new Clock(now.AddMinutes(3));
        var rider=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"rider",[]);
        var captain=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"captain",[]);
        var stranger=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"captain",[]);
        var reviewer=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"control",[]);
        var provider=Guid.NewGuid();
        await using var setup=Open();
        var created=false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();created=true;
            await DatabaseMigrator.MigrateAsync(setup);
            foreach(var actor in new[]{rider,captain,stranger,reviewer})
            {
                setup.Add(new UserAccount(actor.Id,actor.Role=="control"?"admin:fin-test":IdentityTestHost.Phone(),actor.Role,now));
                setup.Add(new LoginSession(actor.SessionId,actor.Id,Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),now));
            }
            var zone=Guid.NewGuid();var category=Guid.NewGuid();var tripId=Guid.NewGuid();
            var tariff=new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,now,true);
            var quote=FareCalculator.Issue(rider.Id,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,false,tariff,now,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,now));
            quote.MarkConsumed(tripId,now.AddSeconds(1));
            var trip=TripLifecycle.CreateSearching(tripId,rider.Id,Guid.NewGuid(),quote);
            trip.Assign(1,captain.Id,Guid.NewGuid(),now.AddSeconds(2));trip.MarkArrived(2,captain.Id,now.AddSeconds(3));
            trip.MarkStarted(3,captain.Id,now.AddSeconds(4));
            trip.MarkCompleted(4,captain.Id,new(tripId,4,Guid.NewGuid(),Guid.NewGuid(),2500,60,false,now.AddSeconds(94)),tariff,now.AddSeconds(94));
            var p=PaymentOperation.Reserve(Guid.NewGuid(),Guid.NewGuid(),provider,tripId,rider.Id,PaymentKind.Fare,null,660,now.AddSeconds(95));
            setup.AddRange(tariff,quote,trip,p);await setup.SaveChangesAsync();

            var proof=new ApprovedEarning(p.Id,Guid.NewGuid(),Guid.NewGuid(),provider,660,true,"YER");
            async Task<FinanceService.EarningReceipt> Earn(ApprovedEarning? e,AuthenticatedActor? actor=null)
            {await using var db=Open();return await new FinanceService(db,clock,new Authority(earning:e)).RecordEarningAsync(actor??reviewer,p.Id,default);}
            async Task<FinanceService.Balance> Balance(AuthenticatedActor a)
            {await using var db=Open();return await new FinanceService(db,clock,new Authority()).ReadAsync(a,default);}
            Assert.Equal(0,(await Balance(captain)).Available);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Earn(proof))).Status);
            // Seed a verified terminal event fixture; actual HMAC and receipt
            // creation are separately tested through PaymentService.
            p.Confirm(PaymentStatus.Succeeded,now.AddSeconds(96));await setup.SaveChangesAsync();
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Earn(proof))).Status);
            setup.Add(new PaymentEventReceipt(provider,Guid.NewGuid(),p.Id,new string('a',64),PaymentStatus.Succeeded,now.AddSeconds(96)));
            await setup.SaveChangesAsync();
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Earn(proof with{FinalAndNonReversible=false}))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Earn(null))).Status);
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>Earn(proof,captain))).Status);
            var refund=PaymentOperation.Reserve(Guid.NewGuid(),Guid.NewGuid(),provider,tripId,rider.Id,PaymentKind.Refund,p.Id,10,now.AddSeconds(97));
            setup.Add(refund);await setup.SaveChangesAsync();
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Earn(proof))).Status);
            refund.Confirm(PaymentStatus.Failed,now.AddSeconds(98));await setup.SaveChangesAsync();
            var earned=await Task.WhenAll(Earn(proof),Earn(proof));
            Assert.Equal(earned[0],earned[1]);Assert.Equal(577,earned[0].Net);
            Assert.Equal(577,(await Balance(captain)).Available);
            Assert.Equal(0,(await Balance(stranger)).Available);
            var attemptedRefund=new ApprovedPayment(Guid.NewGuid(),Guid.NewGuid(),provider,tripId,rider.Id,
                PaymentKind.Refund,p.Id,10,0,"YER");
            await using(var db=Open())
                Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>new PaymentService(db,clock,
                    new RefundAuthority(attemptedRefund),new NoVerifier()).ReserveAsync(reviewer,PaymentKind.Refund,attemptedRefund.ReferenceId,default))).Status);
            ApprovedWithdrawal Request(long amount)=>new(Guid.NewGuid(),Guid.NewGuid(),captain.Id,Guid.NewGuid(),amount,10,"YER");
            async Task<FinanceService.WithdrawalReceipt> Hold(ApprovedWithdrawal w,AuthenticatedActor? a=null)
            {await using var db=Open();return await new FinanceService(db,clock,new Authority(withdrawal:w)).RequestAsync(a??captain,w.ReferenceId,default);}
            var a=Request(400);var b=Request(400);
            async Task<FinanceService.WithdrawalReceipt?> Try(ApprovedWithdrawal w)
            {try{return await Hold(w);}catch(AppFault f)when(f.Status==409){return null;}}
            var results=await Task.WhenAll(Try(a),Try(b));
            var first=Assert.Single(results.OfType<FinanceService.WithdrawalReceipt>());
            Assert.Equal(177,(await Balance(captain)).Available);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Hold(a,stranger))).Status);
            await using var lookup=Open();
            var row=await lookup.Set<CaptainWithdrawal>().AsNoTracking().SingleAsync();
            ApprovedPayoutTransition Decision(CaptainWithdrawal w,long v,WithdrawalStatus s)=>
                new(w.Id,v,Guid.NewGuid(),s,w.PayoutMethodId,w.AmountMinor,w.FeeMinor,"YER");
            async Task<FinanceService.WithdrawalReceipt> Decide(ApprovedPayoutTransition d,AuthenticatedActor? actor=null,bool approved=true)
            {await using var db=Open();return await new FinanceService(db,clock,new Authority(transition:approved?d:null))
                .TransitionAsync(actor??reviewer,d.WithdrawalId,d.Version,d.Status,default);}
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Decide(Decision(row,1,WithdrawalStatus.Succeeded)))).Status);
            var approve=Decision(row,1,WithdrawalStatus.Approved);
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>Decide(approve,captain))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Decide(approve,approved:false))).Status);
            var approvals=await Task.WhenAll(Decide(approve),Decide(approve));Assert.Equal(approvals[0],approvals[1]);
            await Decide(Decision(row,2,WithdrawalStatus.Processing));
            Assert.Equal(177,(await Balance(captain)).Available);
            await Decide(Decision(row,3,WithdrawalStatus.Failed));
            Assert.Equal(577,(await Balance(captain)).Available);
            var second=await Hold(Request(500));
            var secondRow=await lookup.Set<CaptainWithdrawal>().AsNoTracking().SingleAsync(w=>w.Id==second.Id);
            await Decide(Decision(secondRow,1,WithdrawalStatus.Approved));
            await Decide(Decision(secondRow,2,WithdrawalStatus.Processing));
            var outcome=Decision(secondRow,3,WithdrawalStatus.Succeeded);
            var paid=await Task.WhenAll(Decide(outcome),Decide(outcome));Assert.Equal(paid[0],paid[1]);
            Assert.Equal(new FinanceService.Balance(577,0,490,10,77),await Balance(captain));
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Hold(Request(78)))).Status);
            var report=await new FinanceReconciliationService(lookup).ReconcileAsync(default);
            Assert.True(report.Balanced);
            Assert.Equal(660,report.GrossMinor);Assert.Equal(83,report.CommissionMinor);
            Assert.Equal(577,report.EarnedMinor);Assert.Equal(490,report.PaidMinor);
            Assert.Equal(10,report.FeesMinor);Assert.Equal(77,report.AvailableMinor);
            var tamper=await Assert.ThrowsAsync<PostgresException>(()=>lookup.Database.ExecuteSqlRawAsync(
                "UPDATE finance.earnings SET \"NetMinor\" = 0"));
            Assert.Equal(PostgresErrorCodes.CheckViolation,tamper.SqlState);
            await Assert.ThrowsAsync<PostgresException>(()=>lookup.Database.ExecuteSqlRawAsync(
                "DELETE FROM finance.withdrawal_audit"));
            Assert.Equal(8,await lookup.Set<WithdrawalAudit>().CountAsync());
            Assert.Single(await lookup.Set<CaptainEarning>().ToListAsync());
            Assert.Empty(await lookup.Set<WalletPosting>().ToListAsync());
            Assert.Empty(await lookup.OutboxMessages.ToListAsync());
            var login=await lookup.Set<LoginSession>().SingleAsync(x=>x.Id==captain.SessionId);
            login.Revoke(clock.GetUtcNow());await lookup.SaveChangesAsync();
            Assert.Equal(401,(await Assert.ThrowsAsync<AppFault>(()=>Balance(captain))).Status);
        }
        finally{if(created)await setup.Database.EnsureDeletedAsync();}
    }
}
