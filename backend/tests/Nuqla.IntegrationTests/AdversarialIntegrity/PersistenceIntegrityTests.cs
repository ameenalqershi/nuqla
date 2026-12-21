using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Administration;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Administration;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Profiles;
using Nuqla.Infrastructure.Wallets;
using static Nuqla.IntegrationTests.Security.SessionSecuritySupport;

namespace Nuqla.IntegrationTests.AdversarialIntegrity;

public sealed class PersistenceIntegrityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);
    private static Guid G() => Guid.NewGuid();

    // The independent fixture never touches a non-test database.
    private sealed class Database : IAsyncDisposable
    {
        private readonly DbContextOptions<NuqlaDbContext> options;
        private Database(DbContextOptions<NuqlaDbContext> options) { this.options = options; }
        public NuqlaDbContext Open() => new(options);
        public static async Task<Database> Create()
        {
            var cs = new NpgsqlConnectionStringBuilder(TestDatabaseConnection());
            cs.Database = "nuqla_integrity_" + G().ToString("N") + "_test";
            var b = new DbContextOptionsBuilder<NuqlaDbContext>();
            NuqlaDbContext.Configure(b, cs.ConnectionString);
            var f = new Database(b.Options);
            await using var db = f.Open();
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            try { await DatabaseMigrator.MigrateAsync(db); }
            catch { await db.Database.EnsureDeletedAsync(); throw; }
            return f;
        }
        public async ValueTask DisposeAsync()
        {
            await using var db = Open();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [PostgresFact]
    public async Task Risk_detector_must_not_report_failed_topups_from_the_future()
    {
        await using var fixture = await Database.Create();
        var actor = G(); var provider = G();
        await using (var db = fixture.Open())
        {
            db.Add(new UserAccount(actor, IdentityTestHost.Phone(), "rider", Now.AddHours(-1)));
            await db.SaveChangesAsync();
            for (var n = 0; n < 2; n++)
            {
                var t = new TopUp(actor, provider, 100, Now.AddMinutes(5 + n), TimeSpan.FromMinutes(5));
                t.Submit(t.CreatedAt.AddSeconds(1));
                t.Finish("test_declined", t.CreatedAt.AddSeconds(2));
                db.Add(t);
            }
            await db.SaveChangesAsync();
        }
        var clock = new TestClock { Now = Now };
        var policy = new RiskPolicy(2, 5, 5, 50, 100, 2, 3);
        int added;
        await using (var db = fixture.Open()) added = await new RiskDetector(db, policy, clock).ScanAsync(default);
        await using var verify = fixture.Open();
        var alerts = await verify.Set<RiskReview>().AsNoTracking().Where(x => x.AccountId == actor).ToListAsync();
        Assert.True(added == 0 && alerts.Count == 0,
            $"Clock precedes both failed operations; actual added={added}, stored alerts={alerts.Count}, rule={alerts.FirstOrDefault()?.Rule}");
    }

    [PostgresFact]
    public async Task Concurrent_risk_scans_of_real_failures_create_one_pending_review()
    {
        await using var fixture = await Database.Create();
        var actor = G(); var provider = G();
        await using (var db = fixture.Open())
        {
            db.Add(new UserAccount(actor, IdentityTestHost.Phone(), "rider", Now.AddHours(-1)));
            await db.SaveChangesAsync();
            for (var n = 0; n < 2; n++)
            {
                var t = new TopUp(actor, provider, 100, Now.AddMinutes(-10 + n), TimeSpan.FromMinutes(5));
                t.Submit(t.CreatedAt.AddSeconds(1));
                t.Finish("test_declined", t.CreatedAt.AddSeconds(2));
                db.Add(t);
            }
            await db.SaveChangesAsync();
        }
        var clock = new TestClock { Now = Now };
        var policy = new RiskPolicy(2, 5, 5, 50, 100, 2, 3);
        async Task<int> Scan()
        {
            await using var db = fixture.Open();
            return await new RiskDetector(db, policy, clock).ScanAsync(default);
        }
        var counts = await Task.WhenAll(Enumerable.Range(0,6).Select(_ => Scan()));
        await using var verify = fixture.Open();
        var alerts = await verify.Set<RiskReview>().AsNoTracking().Where(x => x.AccountId == actor).ToListAsync();
        Assert.Equal(1, counts.Sum());
        var review = Assert.Single(alerts);
        Assert.Equal(("failed_top_ups", RiskReviewStatus.Pending, 200L), (review.Rule, review.Status, review.AmountMinor));
    }

    [PostgresFact]
    public async Task Deletion_challenge_must_refuse_nonzero_available_plus_held_even_above_long_max()
    {
        // Each bucket separately fits Int64; their aggregate exceeds Int64.
        // Amounts are synthetic ledger rows only, not reachable from the configured sandbox limits by this test.
        await using var host = CreateHost();
        await host.InitializeAsync();
        using var client = host.CreateClient();
        var session = await SignIn(host, client);
        var row = Assert.Single(await Sessions(host, session.ActorId));
        var actor = new AuthenticatedActor(session.ActorId, row.Id, "rider", []);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            await using var tx = await new EfUnitOfWork(db).BeginAsync(WalletLedgerService.LockKey, default);
            var book = new WalletBook(db, host.Clock);
            await book.PostAsync(WalletPostingKind.Funding, G(), actor.Id, long.MaxValue, default);
            await book.PostAsync(WalletPostingKind.Hold, G(), actor.Id, long.MaxValue, default);
            await book.PostAsync(WalletPostingKind.Funding, G(), actor.Id, 1, default);
            await tx.CommitAsync(default);
        }
        var key = G().ToString("N");
        int status;
        int smsBefore = host.Sms.Codes.Count;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var work = new EfUnitOfWork(db);
            var book = new WalletBook(db, host.Clock);
            Assert.Equal((1L, long.MaxValue), await book.BalanceAsync(actor.Id, default));
            var svc = new AccountPrivacyService(db, new IdempotentCommand(db, work, host.Clock), work,
                scope.ServiceProvider.GetRequiredService<ISecretService>(), host.Sms, host.Clock);
            try { await svc.ChallengeDeletionAsync(actor, key, default); status = 200; }
            catch (AppFault e) { status = e.Status; }
        }
        await using var verifyScope = host.Services.CreateAsyncScope();
        var verify = verifyScope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var challenges = await verify.Set<AccountChallenge>().AsNoTracking().CountAsync(c => c.ActorId == actor.Id);
        var receipts = await verify.IdempotencyRecords.CountAsync(c => c.ActorId == actor.Id && c.Key == key);
        Assert.True(status == 409 && challenges == 0 && receipts == 0 && host.Sms.Codes.Count == smsBefore,
            $"Expected 409 with available=1 and held=long.MaxValue; actual status={status}, persisted challenges={challenges}, request receipts={receipts}, trial SMS={host.Sms.Codes.Count - smsBefore}");
    }

    [PostgresFact]
    public async Task Failed_idempotent_command_rolls_back_staged_ledger_row_and_can_retry_same_key()
    {
        await using var fixture = await Database.Create();
        var actor = G();var key = G().ToString("N");var reference = G();
        var clock = new TestClock { Now = Now };
        await using (var seed = fixture.Open())
        {
            seed.Add(new UserAccount(actor, IdentityTestHost.Phone(), "rider", Now));
            await seed.SaveChangesAsync();
        }
        await using (var db = fixture.Open())
        {
            var cmd = new IdempotentCommand(db, new EfUnitOfWork(db), clock);
            await Assert.ThrowsAsync<InvalidOperationException>(() => cmd.ExecuteAsync<Guid>(actor, "test-funding", key, new { reference },
                "trial-wallet:" + actor, async () =>
                {
                    await new WalletBook(db, clock).PostAsync(WalletPostingKind.Funding, reference, actor, 100, default);
                    throw new InvalidOperationException("injected failure after database SaveChanges, before transaction commit");
                }, default));
        }
        await using (var verify = fixture.Open())
        {
            Assert.Empty(await verify.Set<WalletPosting>().ToListAsync());
            Assert.Empty(await verify.IdempotencyRecords.ToListAsync());
        }
        async Task<Guid> Retry()
        {
            await using var db = fixture.Open();
            var cmd = new IdempotentCommand(db, new EfUnitOfWork(db), clock);
            return await cmd.ExecuteAsync(actor, "test-funding", key, new { reference }, "trial-wallet:" + actor, async () =>
            {
                await new WalletBook(db, clock).PostAsync(WalletPostingKind.Funding, reference, actor, 100, default);
                return reference;
            }, default);
        }
        var results = await Task.WhenAll(Enumerable.Range(0,8).Select(_ => Retry()));
        Assert.All(results, result => Assert.Equal(reference,result));
        await using var after = fixture.Open();
        Assert.Single(await after.Set<WalletPosting>().ToListAsync());
        Assert.Single(await after.IdempotencyRecords.ToListAsync());
        Assert.Equal((100L,0L), await new WalletBook(after, clock).BalanceAsync(actor, default));
    }

    [PostgresFact]
    public async Task Competing_transfers_cannot_spend_the_same_wallet_twice()
    {
        await using var fixture = await Database.Create();
        var from = G(); var to = G(); var clock = new TestClock { Now = Now };
        await using (var seed = fixture.Open())
        {
            seed.AddRange(new UserAccount(from, IdentityTestHost.Phone(), "rider", Now),
                new UserAccount(to, IdentityTestHost.Phone(), "rider", Now));
            await seed.SaveChangesAsync();
            await using var tx = await new EfUnitOfWork(seed).BeginAsync(WalletLedgerService.LockKey, default);
            await new WalletBook(seed, clock).PostAsync(WalletPostingKind.Funding, G(), from, 100, default);
            await tx.CommitAsync(default);
        }
        async Task<int> Transfer()
        {
            await using var db = fixture.Open();
            await using var tx = await new EfUnitOfWork(db).BeginAsync("trial-wallet:" + from,default);
            try
            {
                await new WalletBook(db,clock).PostAsync(WalletPostingKind.Transfer,G(),from,100,default,to);
                await tx.CommitAsync(default); return 200;
            }
            catch (AppFault e) { return e.Status; }
        }
        var outcomes = await Task.WhenAll(Enumerable.Range(0,8).Select(_=>Transfer()));
        Assert.Single(outcomes,x=>x==200);
        Assert.All(outcomes.Where(x=>x!=200),x=>Assert.Equal(409,x));
        await using var verify = fixture.Open();
        var b = new WalletBook(verify,clock);
        Assert.Equal((0L,0L),await b.BalanceAsync(from,default));
        Assert.Equal((100L,0L),await b.BalanceAsync(to,default));
        Assert.Equal(2,await verify.Set<WalletPosting>().CountAsync());
    }
}
