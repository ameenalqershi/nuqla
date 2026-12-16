using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Wallets;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.IntegrationTests.Wallets;

public sealed class WalletLedgerPersistenceTests
{
    private sealed class Clock(DateTimeOffset at) : TimeProvider
    { public override DateTimeOffset GetUtcNow()=>at; }
    private sealed class Authority(ApprovedWalletPosting? proof) : IWalletPostingAuthority
    {
        public Task<ApprovedWalletPosting?> ReadApprovedAsync(AuthenticatedActor actor,
            WalletPostingKind kind,Guid referenceId,CancellationToken ct)=>Task.FromResult(proof);
    }

    [PostgresFact]
    public async Task Ledger_is_atomic_balanced_append_only_and_cannot_double_spend()
    {
        var raw=Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        var cs=new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test",cs.Database??"",StringComparison.Ordinal);
        cs.Database="nuqla_wallet_"+Guid.NewGuid().ToString("N")+"_test";
        var options=new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options,cs.ConnectionString);
        NuqlaDbContext Open()=>new(options.Options);
        var now=new DateTimeOffset(2026,12,15,10,0,0,TimeSpan.Zero);
        var clock=new Clock(now.AddSeconds(1));
        var sender=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"rider",[]);
        var recipient=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"captain",[]);
        var foreign=new AuthenticatedActor(Guid.NewGuid(),Guid.NewGuid(),"rider",[]);
        await using var setup=Open();
        var created=false;
        try
        {
            await setup.Database.GetService<IRelationalDatabaseCreator>().CreateAsync(); created=true;
            var previous="20261215230947_TripCompletionStorage";
            await setup.GetService<IMigrator>().MigrateAsync(previous);
            foreach(var actor in new[]{sender,recipient,foreign})
            {
                setup.Add(new UserAccount(actor.Id,IdentityTestHost.Phone(),actor.Role,now));
                setup.Add(new LoginSession(actor.SessionId,actor.Id,Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),Guid.NewGuid().ToString("N"),now));
            }
            await setup.SaveChangesAsync();
            await DatabaseMigrator.MigrateAsync(setup);
            Assert.Empty(await setup.Database.GetPendingMigrationsAsync());
            Assert.False(setup.Database.HasPendingModelChanges());
            Assert.Equal(3,await setup.Set<UserAccount>().CountAsync());
            Assert.Empty(await setup.Set<WalletPosting>().ToListAsync());
            ApprovedWalletPosting Proof(WalletPostingKind kind,AuthenticatedActor actor,long amount,Guid? target=null,
                Guid? reference=null)=>new(kind,reference??Guid.NewGuid(),Guid.NewGuid(),actor.Id,target,amount,0,"YER");
            async Task<WalletLedgerService.Receipt> Post(AuthenticatedActor actor,ApprovedWalletPosting p,
                bool approved=true)
            {
                await using var db=Open();
                return await new WalletLedgerService(db,clock,new Authority(approved?p:null))
                    .PostAsync(actor,p.Kind,p.ReferenceId,default);
            }
            async Task<WalletLedgerService.Balance> Balance(AuthenticatedActor actor)
            {
                await using var db=Open();
                return await new WalletLedgerService(db,clock,new Authority(null)).ReadAsync(actor,default);
            }
            var funding=Proof(WalletPostingKind.Funding,sender,1000);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Post(sender,funding,false))).Status);
            Assert.Equal(new WalletLedgerService.Balance(0,0),await Balance(sender));
            var funds=await Task.WhenAll(Post(sender,funding),Post(sender,funding));
            Assert.Equal(funds[0],funds[1]);
            Assert.Equal(404,(await Assert.ThrowsAsync<AppFault>(()=>Post(foreign,funding))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Post(sender,
                funding with {ReferenceId=Guid.NewGuid()}))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Post(sender,
                Proof(WalletPostingKind.Funding,sender,1) with {FeeMinor=1}))).Status);
            Assert.Equal(new WalletLedgerService.Balance(1000,0),await Balance(sender));
            var hold=Proof(WalletPostingKind.Hold,sender,300);
            await Post(sender,hold);
            Assert.Equal(new WalletLedgerService.Balance(700,300),await Balance(sender));
            var release=Proof(WalletPostingKind.Release,sender,300,reference:hold.ReferenceId);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Post(sender,release with {AmountMinor=299}))).Status);
            Assert.Equal(409,(await Assert.ThrowsAsync<AppFault>(()=>Post(sender,
                Proof(WalletPostingKind.Release,sender,100)))).Status);
            var a=Proof(WalletPostingKind.Transfer,sender,600,recipient.Id);
            var b=Proof(WalletPostingKind.Transfer,sender,600,recipient.Id);
            async Task<int> Transfer(ApprovedWalletPosting p)
            {
                try { await Post(sender,p); return 200; }
                catch(AppFault e) { return e.Status; }
            }
            var results=await Task.WhenAll(Transfer(a),Transfer(b));
            Assert.Single(results,x=>x==200); Assert.Single(results,x=>x==409);
            Assert.Equal(new WalletLedgerService.Balance(100,300),await Balance(sender));
            Assert.Equal(new WalletLedgerService.Balance(600,0),await Balance(recipient));
            await using(var audit=Open())
            {
                var report=await new WalletReconciliationService(audit).ReconcileAsync(default);
                Assert.True(report.Balanced);
                Assert.Equal(3,report.PostingCount);
                Assert.Equal(1000,report.FundingMinor);
                Assert.Equal(700,report.AvailableMinor);
                Assert.Equal(300,report.HeldMinor);
                Assert.Equal(300,report.UnreleasedHoldMinor);
            }
            var releases=await Task.WhenAll(Post(sender,release),Post(sender,release));
            Assert.Equal(releases[0],releases[1]);
            Assert.Equal(new WalletLedgerService.Balance(400,0),await Balance(sender));
            await using(var db=Open())
            {
                // Bypass application validation: database fences must reject overdraft,
                // unmatched release and destructive modification even with raw SQL/EF.
                db.Add(WalletPosting.Create(WalletPostingKind.Transfer,Guid.NewGuid(),Guid.NewGuid(),
                    sender.Id,recipient.Id,401,now));
                var bad=await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());
                Assert.Equal(PostgresErrorCodes.CheckViolation,Assert.IsType<PostgresException>(bad.InnerException).SqlState);
                db.ChangeTracker.Clear();
                db.Add(WalletPosting.Create(WalletPostingKind.Release,Guid.NewGuid(),Guid.NewGuid(),
                    sender.Id,null,1,now));
                await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());
                db.ChangeTracker.Clear();
                // Successful staging followed by rollback must leave both balances unchanged.
                await using (var tx=await db.Database.BeginTransactionAsync())
                {
                    db.Add(WalletPosting.Create(WalletPostingKind.Transfer,Guid.NewGuid(),Guid.NewGuid(),
                        sender.Id,recipient.Id,50,now));
                    await db.SaveChangesAsync();
                    await tx.RollbackAsync();
                }
                db.ChangeTracker.Clear();
                var rows=await db.Set<WalletPosting>().AsNoTracking().ToListAsync();
                Assert.Equal(4,rows.Count);
                Assert.Equal(1000,rows.Where(x=>x.Kind==WalletPostingKind.Funding).Sum(x=>x.AmountMinor));
                Assert.Equal(1000,(await Balance(sender)).Available+(await Balance(recipient)).Available);
                var report=await new WalletReconciliationService(db).ReconcileAsync(default);
                Assert.True(report.Balanced);
                Assert.Equal(4,report.PostingCount);
                Assert.Equal(1000,report.AvailableMinor);
                Assert.Equal(0,report.HeldMinor);
                Assert.Equal(0,report.UnreleasedHoldMinor);
                var invalid=await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE wallet.postings SET \"AmountMinor\" = 1 WHERE \"Id\" = {funds[0].Id}"));
                Assert.Equal(PostgresErrorCodes.CheckViolation,invalid.SqlState);
                await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM wallet.postings WHERE \"Id\" = {funds[0].Id}"));
                await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlRawAsync("TRUNCATE wallet.postings"));
                var login=await db.Set<LoginSession>().SingleAsync(x=>x.Id==sender.SessionId);
                login.Revoke(clock.GetUtcNow());
                await db.SaveChangesAsync();
            }
            Assert.Equal(401,(await Assert.ThrowsAsync<AppFault>(()=>Balance(sender))).Status);
            Assert.Equal(401,(await Assert.ThrowsAsync<AppFault>(()=>Post(sender,funding))).Status);
        }
        finally { if(created) await setup.Database.EnsureDeletedAsync(); }
    }
}
