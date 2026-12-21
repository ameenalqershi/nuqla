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
using Nuqla.Domain.Support;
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
        static string Key()=>Guid.NewGuid().ToString("N");
        async Task<AppFault> Refused(int status,AuthenticatedActor actor,long version,SettlementDecision request,string? key="new")
        {
            var fault=await Assert.ThrowsAsync<AppFault>(()=>service.CollectAsync(actor,approved.Id,version,key=="new"?Key():key,request,default));
            Assert.Equal(status,fault.Status);
            check.ChangeTracker.Clear();
            return fault;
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
        Assert.InRange((await Assert.ThrowsAsync<AppFault>(()=>service.CollectAsync(actor,approved.Id,1,Key(),paid,default))).Status,409,412);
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
        // So does a running trip. The journey's other trips then step aside to leave only the settled one.
        Assert.Contains("رحلة جارية",(await Assert.ThrowsAsync<AppFault>(Leave)).Message);
        var others=await check.Set<TripLifecycle>().Where(t=>t.CaptainId==captain.Id&&t.Id!=trip).Select(t=>t.Id).ToArrayAsync();
        // The database rightly refuses to hand a trip over, so only this fixture steps around that rule.
        async Task Hand(Guid to)
        {
            await using var tx=await check.Database.BeginTransactionAsync();
            await check.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role=replica");
            await check.Database.ExecuteSqlInterpolatedAsync($"UPDATE trips.trips SET \"CaptainId\"={to} WHERE \"Id\"=ANY({others})");
            await tx.CommitAsync();
        }
        await Hand(issuer);
        Assert.Contains("عمولات",(await Assert.ThrowsAsync<AppFault>(Leave)).Message);

        // A request without a valid key changes nothing.
        foreach(var bad in new string?[]{null,"","   ","short-key","with a space inside it","\u0627\u0644\u0645\u0641\u062a\u0627\u062d-\u0627\u0644\u0639\u0631\u0628\u064a-\u0637\u0648\u064a\u0644",new string('k',129)})
            Assert.Equal("validation_failed",(await Refused(400,actor,2,paid,bad)).Code);
        Assert.Empty(await check.Set<CashRemittance>().AsNoTracking().ToListAsync());
        Assert.Empty(await check.IdempotencyRecords.AsNoTracking().Where(r=>r.OperationId=="decideSettlement").ToListAsync());

        // The same request sent twice at once, as a phone does when the network drops, records one payment.
        var once=Key();
        async Task<Settlement> Collect(string key)
        {
            await using var db=open();
            return await new CashSettlementDraftService(db,clock,policy).CollectAsync(actor,approved.Id,2,key,paid,default);
        }
        var both=await Task.WhenAll(Collect(once),Collect(once));
        Assert.Equal(both[0],both[1]);
        Assert.Equal("paid",both[0].Status);Assert.Equal(3,both[0].Version);
        Assert.Equal("transfer",both[0].CollectionMethod);Assert.Equal("TRX-90017",both[0].ExternalReference);
        Assert.NotNull(both[0].PaidAt);Assert.Equal(approved.Commission,both[0].Commission);
        var row=Assert.Single(await check.Set<CashRemittance>().AsNoTracking().ToListAsync());
        Assert.Equal(approved.Commission.MinorUnits,row.AmountMinor);Assert.Equal(staff.Id,row.RecordedBy);
        Assert.Equal(1,await check.Set<AuditEntry>().CountAsync(a=>a.Action=="settlement.collect"&&a.ResourceId==approved.Id));
        await Refused(409,actor,2,paid with{ExternalReference="TRX-OTHER"});
        // The key of a payment answers that payment again, never other data, and records nothing more.
        Assert.Equal("idempotency_conflict",(await Refused(409,actor,2,paid with{ExternalReference="TRX-OTHER"},once)).Code);
        Assert.Equal("idempotency_conflict",(await Refused(409,actor,2,paid with{CollectionMethod="office"},once)).Code);
        Assert.Equal(both[0],await Collect(once));
        // Another member of staff cannot use it to read the payment.
        await Refused(403,staff,2,paid,once);
        Assert.Single(await check.Set<CashRemittance>().AsNoTracking().ToListAsync());
        Assert.Equal(1,await check.Set<AuditEntry>().CountAsync(a=>a.Action=="settlement.collect"&&a.ResourceId==approved.Id));
        Assert.Single(await check.IdempotencyRecords.AsNoTracking().Where(r=>r.OperationId=="decideSettlement").ToListAsync());

        Assert.NotEqual(Guid.Empty,(await Leave()).ChallengeId);
        await Hand(captain.Id);

        // One notice says the settlement was approved and one that it was paid, however many people pressed.
        var notices=await check.Set<RecipientNotice>().AsNoTracking().Where(n=>n.ResourceKind=="settlement").ToListAsync();
        Assert.Equal(2,notices.Count);
        Assert.All(notices,n=>{Assert.Equal((captain.Id,(Guid?)approved.Id),(n.RecipientId,n.ResourceId));Assert.DoesNotContain("TRX",n.Body);});
        await ExpensesAsync(open,clock,captain,staff,approved);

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

        // A cash trip that a settled week left out is left for a person, and the cycle ends. Such a trip reaches
        // the database after its week was settled; only this fixture writes one directly.
        async Task Replica(string sql)
        {
            await using var tx=await check.Database.BeginTransactionAsync();
            await check.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role=replica");
            await check.Database.ExecuteSqlRawAsync(sql);
            await tx.CommitAsync();
        }
        var confirmed=await check.Set<TripLifecycle>().Where(t=>t.Id==trip).Select(t=>t.CashConfirmedAt!.Value).SingleAsync();
        var weekFrom=week.StartOf(confirmed);
        var weekTo=week.StartOf(weekFrom.AddDays(8));
        var late=Guid.NewGuid();
        // The settlement covers exactly the week of the trip, as the cycle itself would have made it.
        await Replica("CREATE TABLE public.kept_settlement_drafts AS SELECT * FROM finance.cash_settlement_drafts");
        await Replica($"UPDATE finance.cash_settlement_drafts SET \"PeriodFrom\"='{weekFrom.UtcDateTime:O}',\"PeriodTo\"='{weekTo.UtcDateTime:O}',\"CreatedAt\"='{weekTo.UtcDateTime:O}'");
        await Replica($$"""
            DO $copy$
            DECLARE kept text;
            BEGIN
              SELECT string_agg(quote_ident(column_name),',') INTO kept FROM information_schema.columns
               WHERE table_schema='trips' AND table_name='trips'
                 AND column_name NOT IN ('Id','CashConfirmationKeyHash','QuoteId','CompletionEvidenceId','CancellationQuoteId','OfferId');
              EXECUTE format('INSERT INTO trips.trips ("Id","CashConfirmationKeyHash","QuoteId","CompletionEvidenceId","OfferId",%s)
                SELECT %L::uuid,encode(sha256(%L::bytea),''hex''),gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),%s FROM trips.trips WHERE "Id"=%L::uuid',
                kept,'{{late}}','{{late}}',kept,'{{trip}}');
            END $copy$
            """);
        var cycle=new CashSettlementCycleService(check,later,week,new(check,later,policy)).PrepareDueAsync(default);
        Assert.Same(cycle,await Task.WhenAny(cycle,Task.Delay(TimeSpan.FromSeconds(30))));
        Assert.Equal((0,1),await cycle);
        Assert.Equal(trip,Assert.Single(await check.Set<CashSettlementLine>().AsNoTracking().ToListAsync()).TripId);
        await Replica($"DELETE FROM trips.trips WHERE \"Id\"='{late}'");
        await Replica("UPDATE finance.cash_settlement_drafts d SET \"PeriodFrom\"=k.\"PeriodFrom\",\"PeriodTo\"=k.\"PeriodTo\",\"CreatedAt\"=k.\"CreatedAt\" FROM public.kept_settlement_drafts k WHERE k.\"Id\"=d.\"Id\"; DROP TABLE public.kept_settlement_drafts");

        account.SetPermissions(before);await setup.SaveChangesAsync();
    }

    /// <summary>What the captain spends changes only the captain's own net, never what is owed.</summary>
    private static async Task ExpensesAsync(Func<NuqlaDbContext> open,TimeProvider clock,AuthenticatedActor captain,AuthenticatedActor staff,Settlement settled)
    {
        async Task<T> Run<T>(Func<CaptainExpenseService,Task<T>> act)
        {
            await using var db=open();
            return await act(new(db,new IdempotentCommand(db,new EfUnitOfWork(db),clock),clock));
        }
        async Task Refused(int status,AuthenticatedActor who,ExpenseInput input)=>Assert.Equal(status,
            (await Assert.ThrowsAsync<AppFault>(()=>Run(s=>s.AddAsync(who,input,Guid.NewGuid().ToString("N"),default)))).Status);
        var now=clock.GetUtcNow();
        var earned=settled.CashCollected.MinorUnits-settled.Commission.MinorUnits;
        var fuel=new ExpenseInput(new(earned+5000,"YER"),"fuel",now.AddSeconds(-2)," محطة ");
        await Refused(403,staff,fuel);
        await Refused(400,captain,fuel with{Amount=new(0,"YER")});
        await Refused(400,captain,fuel with{Amount=new(100,"USD")});
        await Refused(400,captain,fuel with{Category="gift"});
        await Refused(400,captain,fuel with{IncurredAt=now.AddDays(2)});
        await Refused(400,captain,fuel with{IncurredAt=now.AddDays(-400)});
        var key=Guid.NewGuid().ToString("N");
        var first=await Run(s=>s.AddAsync(captain,fuel,key,default));
        Assert.Equal(first.Id,(await Run(s=>s.AddAsync(captain,fuel,key,default))).Id);
        Assert.Equal("محطة",first.Notes);
        var second=await Run(s=>s.AddAsync(captain,new(new(700,"YER"),"cleaning",now.AddSeconds(-1)),Guid.NewGuid().ToString("N"),default));
        var page=await Run(s=>s.ListAsync(captain,null,1,default));
        Assert.Equal(second.Id,Assert.Single(page.Items).Id);
        page=await Run(s=>s.ListAsync(captain,page.NextCursor,1,default));
        Assert.Equal(first.Id,Assert.Single(page.Items).Id);Assert.Null(page.NextCursor);
        Task<ExpenseSummary> Sum()=>Run(s=>s.SummaryAsync(captain,now.AddDays(-30),clock.GetUtcNow(),default));
        var total=await Sum();
        Assert.Equal((earned+5700,-5700L),(total.TotalExpenses.MinorUnits,total.NetAfterExpenses.MinorUnits));
        Task<int> Remove(AuthenticatedActor who)=>Run(async s=>{await s.DeleteAsync(who,first.Id,default);return 0;});
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>Remove(captain with{Id=Guid.NewGuid()}))).Status);
        await Remove(captain);
        Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>Remove(captain))).Status);
        total=await Sum();
        Assert.Equal((700L,earned-700),(total.TotalExpenses.MinorUnits,total.NetAfterExpenses.MinorUnits));
    }

    private sealed class Later(DateTimeOffset at):TimeProvider{public override DateTimeOffset GetUtcNow()=>at;}
}
