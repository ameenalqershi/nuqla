using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Profiles;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Finance;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Domain.Trips;

namespace Nuqla.IntegrationTests.Trips;

/// <summary>The captain pays the commission of an approved settlement. Runs inside the
/// cash journey, which already holds one approved settlement of one real trip.</summary>
internal static class CashRemittanceChecks
{
    public static async Task RunAsync(NuqlaDbContext check,NuqlaDbContext setup,Func<NuqlaDbContext> open,CashSettlementPolicy policy,
        TimeProvider clock,AuthenticatedActor captain,AuthenticatedActor staff,Guid issuer,Guid trip,Settlement approved)
    {
        const string permission="fin-01.decideSettlement";
        var service=new CashSettlementDraftService(check,clock,policy);
        var paid=new SettlementDecision("approve",CollectionMethod:"transfer",ExternalReference:"TRX-90017");
        async Task Refused(int status,AuthenticatedActor actor,long version,SettlementDecision request)
        {
            Assert.Equal(status,(await Assert.ThrowsAsync<AppFault>(()=>service.CollectAsync(actor,approved.Id,version,request,default))).Status);
            check.ChangeTracker.Clear();
        }

        // Neither the captain nor staff without the permission and this settlement may record it.
        await Refused(403,captain,2,paid);
        await Refused(403,staff,2,paid);
        var account=await setup.Set<UserAccount>().SingleAsync(x=>x.Id==staff.Id);
        var before=account.Permissions.ToArray();
        account.SetPermissions([..before,permission]);await setup.SaveChangesAsync();
        var actor=staff with{Permissions=[..before,permission]};
        await Refused(403,actor,2,paid);
        setup.Add(new ResourceGrant(staff.Id,permission,"settlement",approved.Id,issuer,DateTimeOffset.UtcNow));await setup.SaveChangesAsync();

        await Refused(400,actor,2,paid with{Decision="reject"});
        await Refused(400,actor,2,paid with{CollectionMethod=null});
        await Refused(400,actor,2,paid with{ExternalReference="  1 "});
        Assert.InRange((await Assert.ThrowsAsync<AppFault>(()=>service.CollectAsync(actor,approved.Id,1,paid,default))).Status,409,412);
        Assert.Empty(await check.Set<CashRemittance>().AsNoTracking().ToListAsync());

        Assert.Equal(approved,Assert.Single((await service.ListAsync(captain,null,5,"unpaid",null,default)).Items));

        // Only an approved, unpaid settlement says where to pay.
        var channels=CashCollectionChannels.Read(k=>k=="Office:Address"?"صنعاء":null);
        async Task<IReadOnlyList<CollectionChannel>?> Where(CashCollectionChannels? set)=>
            (await new CashSettlementDraftService(check,clock,policy,set).GetAsync(captain,approved.Id,default)).CollectionChannels;
        Assert.Equal("office",Assert.Single((await Where(channels))!).Method);
        Assert.Null(await Where(CashCollectionChannels.None));

        // Money between the captain and the company keeps the account open.
        async Task<OtpChallenge> Leave()
        {
            await using var db=open();
            var secrets=new SecretService(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Identity:OtpHashKey"]=new string('k',40)}).Build(),new EphemeralDataProtectionProvider());
            return await new AccountPrivacyService(db,new IdempotentCommand(db,new EfUnitOfWork(db),clock),new EfUnitOfWork(db),secrets,new TestSmsSender(),clock)
                .ChallengeDeletionAsync(captain,Guid.NewGuid().ToString("N"),default);
        }
        Assert.Contains("عمولات",(await Assert.ThrowsAsync<AppFault>(Leave)).Message);

        // Two people pressing at once record one payment.
        async Task<Settlement> Collect()
        {
            await using var db=open();
            return await new CashSettlementDraftService(db,clock,policy).CollectAsync(actor,approved.Id,2,paid,default);
        }
        var both=await Task.WhenAll(Collect(),Collect());
        Assert.Equal(both[0],both[1]);
        Assert.Equal("paid",both[0].Status);Assert.Equal(3,both[0].Version);
        Assert.Equal("transfer",both[0].CollectionMethod);Assert.Equal("TRX-90017",both[0].ExternalReference);
        Assert.NotNull(both[0].PaidAt);Assert.Equal(approved.Commission,both[0].Commission);
        var row=Assert.Single(await check.Set<CashRemittance>().AsNoTracking().ToListAsync());
        Assert.Equal(approved.Commission.MinorUnits,row.AmountMinor);Assert.Equal(staff.Id,row.RecordedBy);
        Assert.Equal(1,await check.Set<AuditEntry>().CountAsync(a=>a.Action=="settlement.collect"&&a.ResourceId==approved.Id));
        await Refused(409,actor,2,paid with{ExternalReference="TRX-OTHER"});

        Assert.NotEqual(Guid.Empty,(await Leave()).ChallengeId);

        // The captain sees it, the filters find it, and nobody can change it.
        Assert.Null(await Where(channels));
        Assert.Equal(both[0],await service.GetAsync(captain,approved.Id,default));
        Assert.Equal(both[0],Assert.Single((await service.ListAsync(captain,null,5,"paid",null,default)).Items));
        Assert.Empty((await service.ListAsync(captain,null,5,"approved",null,default)).Items);
        Assert.Empty((await service.ListAsync(captain,null,5,"pending",null,default)).Items);
        Assert.Empty((await service.ListAsync(captain,null,5,"unpaid",null,default)).Items);
        Assert.Equal(400,(await Assert.ThrowsAsync<AppFault>(()=>service.ListAsync(captain,null,5,"failed",null,default))).Status);
        foreach(var change in new[]{"UPDATE finance.cash_remittances SET \"Reference\"='changed'","DELETE FROM finance.cash_remittances"})
            Assert.Equal(PostgresErrorCodes.CheckViolation,(await Assert.ThrowsAsync<PostgresException>(()=>check.Database.ExecuteSqlRawAsync(change))).SqlState);

        // A settled trip is never settled again, even when its week closes.
        var week=new CashSettlementWeek(TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden"),DayOfWeek.Saturday);
        var later=new Later(clock.GetUtcNow().AddDays(8));
        Assert.Equal((0,0),await new CashSettlementCycleService(check,later,week,new(check,later,policy)).PrepareDueAsync(default));
        Assert.Equal(trip,Assert.Single(await check.Set<CashSettlementLine>().AsNoTracking().ToListAsync()).TripId);
        Assert.Equal(TripLifecycleStatus.Completed,await check.Set<TripLifecycle>().Where(t=>t.Id==trip).Select(t=>t.Status).SingleAsync());

        account.SetPermissions(before);await setup.SaveChangesAsync();
    }

    private sealed class Later(DateTimeOffset at):TimeProvider{public override DateTimeOffset GetUtcNow()=>at;}
}
