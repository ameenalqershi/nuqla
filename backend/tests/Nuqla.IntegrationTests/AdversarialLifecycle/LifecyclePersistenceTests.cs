using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Application.Reporting;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Reporting;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Reporting;
using Nuqla.Infrastructure.Wallets;
using static Nuqla.IntegrationTests.Security.SessionSecuritySupport;

namespace Nuqla.IntegrationTests.AdversarialLifecycle;

public sealed class LifecyclePersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026,12,22,0,0,0,TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();
    private sealed class Database(string connection) : IAsyncDisposable
    {
        public NuqlaDbContext Open(IInterceptor? interceptor=null)
        {
            var b=new DbContextOptionsBuilder<NuqlaDbContext>();
            NuqlaDbContext.Configure(b,connection);
            if(interceptor is not null) b.AddInterceptors(interceptor);
            return new(b.Options);
        }
        public static async Task<Database> Create()
        {
            var cs = new NpgsqlConnectionStringBuilder(TestDatabaseConnection());
            cs.Database = "nuqla_lifecycle_" + G().ToString("N") + "_test";
            var f = new Database(cs.ConnectionString);
            await using var db = f.Open();
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            try { await DatabaseMigrator.MigrateAsync(db); }
            catch { await db.Database.EnsureDeletedAsync(); throw; }
            return f;
        }
        public async ValueTask DisposeAsync()
        {
            await using var db=Open(); await db.Database.EnsureDeletedAsync();
        }
    }
    // Both SELECTs observe the same pre-insert count. Bounded wait also permits
    // a correctly serialized implementation to complete without deadlock.
    private sealed class CountBarrier(string table) : DbCommandInterceptor
    {
        private readonly TaskCompletionSource<bool> gate=new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrivals;
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken=default)
        {
            if(command.CommandText.Contains("count(",StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains(table,StringComparison.OrdinalIgnoreCase))
            {
                if(Interlocked.Increment(ref arrivals)>=2) gate.TrySetResult(true);
                try { await gate.Task.WaitAsync(TimeSpan.FromSeconds(3),cancellationToken); }
                catch(TimeoutException) { gate.TrySetResult(true); }
            }
            return result;
        }
    }
    private static RiderPaymentService Payments(NuqlaDbContext db,TestClock clock)
    {
        var work=new EfUnitOfWork(db); var gateway=new SandboxPaymentGateway(clock,TimeSpan.Zero);
        var book=new WalletBook(db,clock);
        return new RiderPaymentService(db,new IdempotentCommand(db,work,clock),gateway,
            new PaymentSettlement(db,work,gateway,book,clock),book,new ElectronicPaymentPolicy(100,1000000,TimeSpan.FromMinutes(5)),clock);
    }
    private static async Task Fund(NuqlaDbContext db,TestClock clock,Guid owner,long amount)
    {
        await using var tx=await new EfUnitOfWork(db).BeginAsync(WalletLedgerService.LockKey,default);
        await new WalletBook(db,clock).PostAsync(WalletPostingKind.Funding,G(),owner,amount,default);
        await tx.CommitAsync(default);
    }

    [PostgresFact]
    public async Task Concurrent_topup_quotes_cannot_exceed_twenty()
    {
        await using var f=await Database.Create(); var clock=new TestClock { Now=Now };
        var owner=G(); var actor=new AuthenticatedActor(owner,G(),"rider",[]);
        var provider=new SandboxPaymentGateway(clock,TimeSpan.Zero).Providers[0].Id;
        await using(var db=f.Open())
        {
            db.Add(new UserAccount(owner,IdentityTestHost.Phone(),"rider",Now.AddHours(-1)));
            await db.SaveChangesAsync();
            for(int i=0;i<19;i++) db.Add(new TopUp(owner,provider,100,Now,TimeSpan.FromMinutes(5)));
            await db.SaveChangesAsync();
        }
        var barrier=new CountBarrier("top_ups");
        async Task<int> Quote()
        {
            await using var db=f.Open(barrier);
            try { await Payments(db,clock).QuoteTopUpAsync(actor,new TopUpQuoteRequest(new Money(100,"YER"),provider),default); return 200; }
            catch(AppFault e) { return e.Status; }
        }
        var statuses=await Task.WhenAll(Quote(),Quote());
        await using var verify=f.Open();
        var count=await verify.Set<TopUp>().CountAsync(x=>x.RiderId==owner && x.Status==TopUpStatus.Quoted);
        Assert.True(count==20 && statuses.Count(x=>x==200)==1 && statuses.Count(x=>x==429)==1,
            $"19 initial quotes; two parallel requests returned {string.Join(",",statuses)}; persisted quotes={count}");
    }
    [PostgresFact]
    public async Task Concurrent_transfer_quotes_cannot_exceed_twenty()
    {
        await using var f=await Database.Create(); var clock=new TestClock { Now=Now };
        var owner=G(); var recipient=G(); var phone=IdentityTestHost.Phone();
        var actor=new AuthenticatedActor(owner,G(),"rider",[]);
        await using(var db=f.Open())
        {
            db.Add(new UserAccount(owner,IdentityTestHost.Phone(),"rider",Now.AddHours(-1)));
            db.Add(new UserAccount(recipient,phone,"rider",Now.AddHours(-1)));
            await db.SaveChangesAsync(); await Fund(db,clock,owner,10000);
            for(int i=0;i<19;i++) db.Add(new WalletTransfer(owner,recipient,100,null,Now,TimeSpan.FromMinutes(5)));
            await db.SaveChangesAsync();
        }
        var barrier=new CountBarrier("transfers");
        async Task<int> Quote()
        {
            await using var db=f.Open(barrier);
            try { await Payments(db,clock).QuoteTransferAsync(actor,new TransferQuoteRequest(phone,new Money(100,"YER")),default); return 200; }
            catch(AppFault e) { return e.Status; }
        }
        var statuses=await Task.WhenAll(Quote(),Quote());
        await using var verify=f.Open();
        var count=await verify.Set<WalletTransfer>().CountAsync(x=>x.SenderId==owner && x.CompletedAt==null);
        Assert.True(count==20 && statuses.Count(x=>x==200)==1 && statuses.Count(x=>x==429)==1,
            $"19 initial quotes; two parallel requests returned {string.Join(",",statuses)}; persisted quotes={count}");
    }
    [PostgresFact]
    public async Task Full_recipient_wallet_rejects_transfer_as_business_conflict_and_rolls_back()
    {
        await using var f=await Database.Create(); var clock=new TestClock { Now=Now };
        var owner=G(); var recipient=G(); var actor=new AuthenticatedActor(owner,G(),"rider",[]);
        var transfer=new WalletTransfer(owner,recipient,100,null,Now,TimeSpan.FromMinutes(5));
        await using(var db=f.Open())
        {
            db.Add(new UserAccount(owner,IdentityTestHost.Phone(),"rider",Now.AddHours(-1)));
            db.Add(new UserAccount(recipient,IdentityTestHost.Phone(),"rider",Now.AddHours(-1)));
            await db.SaveChangesAsync();
            await Fund(db,clock,owner,100); await Fund(db,clock,recipient,long.MaxValue);
            db.Add(transfer); await db.SaveChangesAsync();
        }
        var key=G().ToString("N"); Exception? error;
        await using(var db=f.Open())
            error=await Record.ExceptionAsync(async()=>{await Payments(db,clock).TransferAsync(actor,new TransferRequest(transfer.Id),key,default);});
        await using var verify=f.Open(); var book=new WalletBook(verify,clock);
        var senderBalance=await book.BalanceAsync(owner,default); var recipientBalance=await book.BalanceAsync(recipient,default);
        var row=await verify.Set<WalletTransfer>().SingleAsync(x=>x.Id==transfer.Id);
        var receipts=await verify.IdempotencyRecords.CountAsync(x=>x.ActorId==owner && x.Key==key);
        Assert.Equal((100L,0L),senderBalance); Assert.Equal((long.MaxValue,0L),recipientBalance);
        Assert.Null(row.CompletedAt); Assert.Equal(0,receipts);
        Assert.True(error is AppFault { Status:409 },
            $"Rollback preserved both balances; expected business conflict, actual exception={error?.GetType().Name ?? "none"}, SQL state={(error?.InnerException as PostgresException)?.SqlState}");
    }

    private static ReportExport Export(Guid owner) => new(owner,new ReportSelection("trips",Now.AddDays(-1),Now),"csv");
    [PostgresFact]
    public Task Ready_report_database_rejects_missing_ready_timestamp()=>CheckReadyTimestamp(false);
    [PostgresFact]
    public Task Ready_report_database_rejects_ready_after_expiry()=>CheckReadyTimestamp(true);
    private static async Task CheckReadyTimestamp(bool afterExpiry)
    {
        await using var f=await Database.Create(); var export=Export(G());
        export.Start(); export.Complete(Now,Now.AddHours(1));
        await using(var db=f.Open()) { db.Add(export); await db.SaveChangesAsync(); }
        Exception? error;
        await using(var db=f.Open())
        {
            error=await Record.ExceptionAsync(async()=>{
                if(afterExpiry)
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE reporting.exports SET ready_at = {Now.AddHours(2)} WHERE id = {export.Id}");
                else
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE reporting.exports SET ready_at = NULL WHERE id = {export.Id}");
            });
        }
        await using var verify=f.Open(); var row=await verify.Set<ReportExport>().SingleAsync(x=>x.Id==export.Id);
        Assert.True(error is PostgresException { SqlState:"23514" } && row.ReadyAt==Now,
            $"Expected check constraint violation and original ReadyAt; actual exception={error?.GetType().Name ?? "none"}, state={row.Status}, ready={row.ReadyAt:O}, expires={row.ExpiresAt:O}");
    }
    private sealed class Authority(Guid owner) : IReportExportAuthority
    {
        private readonly Guid session=G();
        public Task<AuthenticatedActor?> ResolveAsync(Guid ownerId,CancellationToken ct) =>
            Task.FromResult<AuthenticatedActor?>(new AuthenticatedActor(owner,session,"control",["adm-01.createExport"]));
    }
    private sealed class Scope : IReportScope
    {
        public Task<bool> AllowsAsync(AuthenticatedActor actor,string operation,ReportSelection selection,CancellationToken ct)=>Task.FromResult(true);
    }
    private sealed class Rows(bool duplicate) : IReportRows
    {
        public Task<IReadOnlyList<ReportRow>> ReadAsync(AuthenticatedActor actor,string operation,ReportSelection selection,Guid? after,int take,CancellationToken ct)=>
            Task.FromResult<IReadOnlyList<ReportRow>>([new(G(),"test",
                duplicate?[new("gross",12,"YER"),new("gross",13,"YER")]:[new("gross",12,"YER")])]);
    }
    private sealed class Store : IPrivateReportArtifacts
    {
        public int Writes {get;private set;}
        public Task WriteAsync(string key,ReadOnlyMemory<byte> content,CancellationToken ct){Writes++;return Task.CompletedTask;}
    }
    [PostgresFact]
    public Task Duplicate_report_metric_reaches_terminal_failure_instead_of_poisoning_queue()=>RunReport(true);
    [PostgresFact]
    public Task Valid_report_metric_reaches_ready_and_writes_once()=>RunReport(false);
    private static async Task RunReport(bool duplicate)
    {
        await using var f=await Database.Create(); var owner=G(); var export=Export(owner);
        await using(var db=f.Open()) {db.Add(export);await db.SaveChangesAsync();}
        var store=new Store(); Exception? error; bool completed=false;
        await using(var db=f.Open())
        {
            var worker=new ReportExportWorker(new ReportExportQueue(db),new Authority(owner),new Scope(),new Rows(duplicate),store,new TestClock { Now=Now });
            error=await Record.ExceptionAsync(async()=>{completed=await worker.RunNextCsvAsync(default);});
        }
        await using var verify=f.Open(); var row=await verify.Set<ReportExport>().SingleAsync(x=>x.Id==export.Id);
        var status=duplicate?ReportExportStatus.Failed:ReportExportStatus.Ready;
        Assert.True(error is null && completed && row.Status==status && store.Writes==(duplicate?0:1),
            $"Expected {status}; actual status={row.Status}, exception={error?.GetType().Name ?? "none"} ({error?.Message}), writes={store.Writes}");
    }
}
