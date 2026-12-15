using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nuqla.IntegrationTests.Payments;

public sealed class PaymentPersistenceTests
{
    private sealed class Clock(DateTimeOffset now):TimeProvider
    { public override DateTimeOffset GetUtcNow()=>now; }
    private sealed class Authority(ApprovedPayment? proof):IPaymentAuthority
    {
        public Task<ApprovedPayment?> ReadApprovedAsync(AuthenticatedActor actor,PaymentKind kind,
            Guid referenceId,CancellationToken ct)=>Task.FromResult(proof);
    }

    [PostgresFact]
    public async Task Verified_payment_and_partial_refunds_are_atomic_replay_safe_and_capped()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_pay_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        NuqlaDbContext Open()=>new(options.Options);
        var now=new DateTimeOffset(2026,12,15,10,0,0,TimeSpan.Zero);
        var clock=new Clock(now.AddMinutes(3));
        var rider=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"rider",[]);
        var captain=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"captain",[]);
        var stranger=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"rider",[]);
        var reviewer=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"control",[]);
        var provider=Guid.NewGuid(); var other=Guid.NewGuid();
        var key=RandomNumberGenerator.GetBytes(32); var otherKey=RandomNumberGenerator.GetBytes(32);
        var verifier=new HmacPaymentEventVerifier(new Dictionary<Guid,byte[]>{{provider,key},{other,otherKey}},
            TimeSpan.FromMinutes(2));
        await using var setup=Open();
        var created=false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();created=true;
            await DatabaseMigrator.MigrateAsync(setup);
            foreach(var actor in new[]{rider,captain,stranger,reviewer})
            {
                setup.Add(new UserAccount(actor.Id,actor.Role=="control"?"admin:pay-test":IdentityTestHost.Phone(),actor.Role,now));
                setup.Add(new LoginSession(actor.SessionId,actor.Id,Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),now));
            }
            var zone=Guid.NewGuid(); var category=Guid.NewGuid();var tripId=Guid.NewGuid();
            var tariff=new FareTariff(Guid.NewGuid(),zone,category,1,100,200,60,0,30,10000,1250,now,true);
            var quote=FareCalculator.Issue(rider.Id,Guid.NewGuid(),Guid.NewGuid(),zone,category,4,1500,90,
                false,tariff,now,TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,now));
            quote.MarkConsumed(tripId,now.AddSeconds(1));
            var trip=TripLifecycle.CreateSearching(tripId,rider.Id,Guid.NewGuid(),quote);
            trip.Assign(1,captain.Id,Guid.NewGuid(),now.AddSeconds(2));
            trip.MarkArrived(2,captain.Id,now.AddSeconds(3));
            trip.MarkStarted(3,captain.Id,now.AddSeconds(4));
            trip.MarkCompleted(4,captain.Id,new(tripId,4,Guid.NewGuid(),Guid.NewGuid(),2500,60,false,now.AddSeconds(94)),
                tariff,now.AddSeconds(94));
            setup.AddRange(tariff,quote,trip);await setup.SaveChangesAsync();
            var fare=trip.FinalFareMinor!.Value;Assert.Equal(660,fare);
            ApprovedPayment Proof(PaymentKind kind,long amount,Guid? parent=null)=>new(Guid.NewGuid(),Guid.NewGuid(),
                provider,tripId,rider.Id,kind,parent,amount,0,"YER");
            async Task<PaymentService.Receipt> Reserve(AuthenticatedActor actor,ApprovedPayment proof,bool approved=true)
            {
                await using var db=Open();
                return await new PaymentService(db,clock,new Authority(approved?proof:null),verifier)
                    .ReserveAsync(actor,proof.Kind,proof.ReferenceId,default);
            }
            byte[] Body(Guid op,long amount,Guid eventId,string status="succeeded",Guid? p=null)=>
                JsonSerializer.SerializeToUtf8Bytes(new{providerId=p??provider,eventId,operationId=op,
                    amountMinor=amount,currency="YER",status,issuedAt=clock.GetUtcNow().ToUnixTimeSeconds()});
            async Task<PaymentService.Receipt> Confirm(byte[] body,byte[] signature,Guid? p=null)
            {
                await using var db=Open();
                return await new PaymentService(db,clock,new Authority(null),verifier)
                    .ConfirmAsync(p??provider,body,signature,default);
            }
            byte[] Sign(byte[] body)=>HMACSHA256.HashData(key,body);
            var charge=Proof(PaymentKind.Fare,fare);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(rider,charge,false))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(stranger,charge))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(rider,charge with{AmountMinor=quote.AmountMinorUnits}))).Status);
            var reservations=await Task.WhenAll(Reserve(rider,charge),Reserve(rider,charge));
            Assert.Equal(reservations[0],reservations[1]);
            var payment=reservations[0];
            Assert.Equal(PaymentStatus.Pending,payment.Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(rider,Proof(PaymentKind.Fare,fare)))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(reviewer,Proof(PaymentKind.Refund,1,payment.Id)))).Status);
            var eventId=Guid.NewGuid();var body=Body(payment.Id,fare,eventId);
            var wrong=Body(payment.Id,fare+1,eventId);
            Assert.Equal(401,(await Assert.ThrowsAsync<AppFault>(()=>Confirm(body,new byte[32]))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Confirm(wrong,Sign(wrong)))).Status);
            var cross=Body(payment.Id,fare,eventId,p:other);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Confirm(cross,HMACSHA256.HashData(otherKey,cross),other))).Status);
            var confirmed=await Task.WhenAll(Confirm(body,Sign(body)),Confirm(body,Sign(body)));
            Assert.Equal(confirmed[0],confirmed[1]);Assert.Equal(PaymentStatus.Succeeded,confirmed[0].Status);
            var altered=Body(payment.Id,fare,eventId,"failed");
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Confirm(altered,Sign(altered)))).Status);
            var refundA=Proof(PaymentKind.Refund,400,payment.Id);
            var refundB=Proof(PaymentKind.Refund,400,payment.Id);
            Assert.Equal(403,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(rider,refundA))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(reviewer,refundA,false))).Status);
            async Task<PaymentService.Receipt?> TryRefund(ApprovedPayment proof)
            {try{return await Reserve(reviewer,proof);}catch(AppFault e)when(e.Status==409){return null;}}
            var both=await Task.WhenAll(TryRefund(refundA),TryRefund(refundB));
            var first=Assert.Single(both.OfType<PaymentService.Receipt>());
            var failure=Body(first.Id,400,Guid.NewGuid(),"failed");
            Assert.Equal(PaymentStatus.Failed,(await Confirm(failure,Sign(failure))).Status);
            var partial=await Reserve(reviewer,Proof(PaymentKind.Refund,400,payment.Id));
            var partialBody=Body(partial.Id,400,Guid.NewGuid());
            await Confirm(partialBody,Sign(partialBody));
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(reviewer,Proof(PaymentKind.Refund,261,payment.Id)))).Status);
            var remainder=await Reserve(reviewer,Proof(PaymentKind.Refund,260,payment.Id));
            var remainderBody=Body(remainder.Id,260,Guid.NewGuid());await Confirm(remainderBody,Sign(remainderBody));
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(reviewer,Proof(PaymentKind.Refund,1,payment.Id)))).Status);
            var tip=await Reserve(rider,Proof(PaymentKind.Tip,50));Assert.Equal(PaymentStatus.Pending,tip.Status);
            var reused=Body(tip.Id,50,eventId);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Confirm(reused,Sign(reused)))).Status);
            await using(var db=Open())
            {
                Assert.Equal(5,await db.Set<PaymentOperation>().CountAsync());
                Assert.Equal(4,await db.Set<PaymentEventReceipt>().CountAsync());
                Assert.Equal(fare,await db.Set<PaymentOperation>().Where(x=>x.ParentId==payment.Id && x.Status==PaymentStatus.Succeeded)
                    .SumAsync(x=>x.AmountMinor));
                Assert.Empty(await db.Set<WalletPosting>().ToListAsync());
                Assert.Empty(await db.OutboxMessages.ToListAsync());
                var login=await db.Set<LoginSession>().SingleAsync(x=>x.Id==rider.SessionId);
                login.Revoke(clock.GetUtcNow());await db.SaveChangesAsync();
            }
            Assert.Equal(401,(await Assert.ThrowsAsync<AppFault>(()=>Reserve(rider,charge))).Status);
        }
        finally{if(created)await setup.Database.EnsureDeletedAsync();}
    }
}
