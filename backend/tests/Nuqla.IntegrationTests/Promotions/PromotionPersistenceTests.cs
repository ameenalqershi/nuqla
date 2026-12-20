using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Promotions;
using Nuqla.Domain.Promotions;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence.Configurations;
using Nuqla.Infrastructure.Promotions;

namespace Nuqla.IntegrationTests.Promotions;

public sealed class PromotionPersistenceTests
{
    private static readonly string Schema = "promotion_test_" + Guid.NewGuid().ToString("N");
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    // Every quote of these tests starts in one zone of the offers' city.
    private static readonly Guid City = Guid.NewGuid(), Zone = Guid.NewGuid();
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class TripFacts : IRiderCouponTripFactsSource
    {
        public Task<RiderCouponTripFacts> ReadAsync(Guid riderId, CancellationToken ct) =>
            Task.FromResult(new RiderCouponTripFacts(riderId, 0, false));
    }
    private sealed class Quotes(params TrustedCouponQuote[] quotes) : ICouponQuoteFactsSource
    {
        public Task<CouponQuoteFacts?> ReadOwnedAsync(Guid riderId, Guid quoteId, CancellationToken ct)
        {
            var q = quotes.SingleOrDefault(x => x.RiderId == riderId && x.QuoteId == quoteId);
            return Task.FromResult(q is null ? null : new CouponQuoteFacts(q.QuoteId, q.RiderId,
                q.ExpiresAt, q.GrossFareMinor, q.Currency, false, q.ZoneId));
        }
    }
    private sealed class TestContext(DbContextOptions<TestContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            PromotionConfiguration.Configure(model, Schema);
            model.ApplyConfiguration(new UserAccountConfiguration());
            model.Entity<UserAccount>().ToTable("accounts", Schema);
            var credits = model.Entity<TestLedgerCredit>();
            credits.ToTable("test_ledger_credits", Schema);
            credits.HasKey(x => x.Id);
            credits.HasIndex(x => new { x.CampaignId, x.CaptainId }).IsUnique();
        }
    }
    private sealed class Store : IAsyncDisposable
    {
        private readonly string connection;
        private readonly DbContextOptions<TestContext> options;
        private Store(string connection)
        {
            this.connection = connection;
            options = new DbContextOptionsBuilder<TestContext>().UseNpgsql(connection).Options;
        }
        public TestContext Context() => new(options);
        public static async Task<Store> CreateAsync(params object[] rows)
        {
            var configured = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
            Assert.False(string.IsNullOrWhiteSpace(configured));
            var connection = new NpgsqlConnectionStringBuilder(configured);
            Assert.EndsWith("_test", connection.Database ?? "", StringComparison.Ordinal);
            var store = new Store(connection.ConnectionString);
            try
            {
                await using var db = store.Context();
                await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
                db.AddRange(rows);
                await db.SaveChangesAsync();
                return store;
            }
            catch { await store.DisposeAsync(); throw; }
        }
        public async ValueTask DisposeAsync()
        {
            await using var db = new NpgsqlConnection(connection);
            await db.OpenAsync();
            using var identifiers = new NpgsqlCommandBuilder();
            await using var command = new NpgsqlCommand(
                "DROP SCHEMA IF EXISTS " + identifiers.QuoteIdentifier(Schema) + " CASCADE", db);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static VersionedPromotion Campaign(string code, PromotionEligibility eligibility = PromotionEligibility.All,
        int? quota = 1, bool enabled = true) =>
        new(new PromotionTerms(Guid.NewGuid(), code, "Offer", Now.AddHours(-1), Now.AddHours(1), enabled,
            DiscountKind.Percentage, eligibility, 5000, null, null, quota, null, City));
    private static TrustedCouponQuote Quote(Guid rider) => new(Guid.NewGuid(), rider, 1001, "YER", Now.AddMinutes(5), Zone);
    private static AuthenticatedActor Actor(Guid rider) => new(rider, Guid.NewGuid(), "rider", []);
    private static PromotionRepository Repo(TestContext db, params TrustedCouponQuote[] quotes) => new(db, new TripFacts(), new Quotes(quotes),
        Coverage.PromotionCityData.Zones((Zone, City)));
    private static CouponBookingService Service(PromotionRepository repo) => new(repo, new Clock(), DiscountRounding.Down);

    private static async Task<QuotedCoupon> Bind(Store store, TrustedCouponQuote quote, string code)
    {
        await using var db = store.Context();
        await using var tx = await db.Database.BeginTransactionAsync();
        var binding = await Service(Repo(db)).EvaluateForQuoteAsync(Actor(quote.RiderId), quote, code, default);
        await tx.CommitAsync();
        return binding;
    }

    private static async Task<bool> Redeem(Store store, TrustedCouponQuote quote, QuotedCoupon binding,
        Guid booking, bool commit = true)
    {
        await using var db = store.Context();
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            await Service(Repo(db)).RedeemForBookingAsync(Actor(quote.RiderId), quote, booking, binding, default);
            await db.SaveChangesAsync();
            if (commit) await tx.CommitAsync(); else await tx.RollbackAsync();
            return true;
        }
        catch (AppFault e) when (e.Status == 409) { return false; }
    }

    [Fact]
    public void ExplicitAndProductionModelsIncludePromotionStorage()
    {
        var options = new DbContextOptionsBuilder<TestContext>()
            .UseNpgsql("Host=localhost;Database=nuqla_test;Username=nuqla_test").Options;
        using var db = new TestContext(options);
        var script = db.Database.GenerateCreateScript();
        Assert.Contains("ck_promotion_discount", script);
        Assert.Contains("ck_redemption_amount", script);
        Assert.Contains("ck_coupon_binding_amount", script);
        Assert.Contains("ck_referral_distinct_accounts", script);
        Assert.Contains("ck_incentive_settlement_amount", script);
        Assert.Contains("CREATE UNIQUE INDEX", script);
        Assert.Contains("WHERE \"ClaimsFirstTrip\"", script);
        var production = new DbContextOptionsBuilder<Nuqla.Infrastructure.Persistence.NuqlaDbContext>()
            .UseNpgsql("Host=localhost;Database=nuqla_test;Username=nuqla_test").Options;
        using var main = new Nuqla.Infrastructure.Persistence.NuqlaDbContext(production);
        Assert.NotNull(main.Model.FindEntityType(typeof(VersionedPromotion)));
        Assert.NotNull(main.Model.FindEntityType(typeof(CouponRedemption)));
        Assert.NotNull(main.Model.FindEntityType(typeof(QuotedCoupon)));
        Assert.False(main.Database.HasPendingModelChanges());
    }

    [PostgresFact]
    public async Task LastQuotaIsAtomicAndRollbackDoesNotConsumeIt()
    {
        var promotion = Campaign("CODE");
        await using var store = await Store.CreateAsync(promotion);
        var q1 = Quote(Guid.NewGuid()); var q2 = Quote(Guid.NewGuid());
        var b1 = await Bind(store, q1, "CODE"); var b2 = await Bind(store, q2, "CODE");

        Assert.True(await Redeem(store, q1, b1, Guid.NewGuid(), commit: false));
        await using (var verify = store.Context()) Assert.Empty(await verify.Set<CouponRedemption>().ToListAsync());

        var results = await Task.WhenAll(Redeem(store, q1, b1, Guid.NewGuid()),
            Redeem(store, q2, b2, Guid.NewGuid()));
        Assert.Single(results, x => x);
        await using var fresh = store.Context();
        var redemption = Assert.Single(await fresh.Set<CouponRedemption>().ToListAsync());
        Assert.Equal(500, redemption.DiscountMinor);
        Assert.Equal(1001, redemption.GrossFareMinor);
        Assert.Equal(promotion.Id, redemption.PromotionId);
        Assert.False(await Redeem(store, q1, b1, Guid.NewGuid()));
        Assert.False(await Redeem(store, q2, b2, Guid.NewGuid()));
    }

    [PostgresFact]
    public async Task FirstTripAcrossCampaignsAndPendingInSameTransactionCannotDoubleRedeem()
    {
        var one = Campaign("ONE", PromotionEligibility.FirstTrip, null);
        var two = Campaign("TWO", PromotionEligibility.FirstTrip, null);
        await using var store = await Store.CreateAsync(one, two);
        var rider = Guid.NewGuid();
        var q1 = Quote(rider); var q2 = Quote(rider);
        var b1 = await Bind(store, q1, "ONE"); var b2 = await Bind(store, q2, "TWO");
        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var service = Service(Repo(db));
            await service.RedeemForBookingAsync(Actor(rider), q1, Guid.NewGuid(), b1, default);
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                service.RedeemForBookingAsync(Actor(rider), q2, Guid.NewGuid(), b2, default))).Status);
            await db.SaveChangesAsync(); await tx.RollbackAsync();
        }
        var results = await Task.WhenAll(Redeem(store, q1, b1, Guid.NewGuid()),
            Redeem(store, q2, b2, Guid.NewGuid()));
        Assert.Single(results, x => x);
        await using var fresh = store.Context();
        Assert.True(Assert.Single(await fresh.Set<CouponRedemption>().ToListAsync()).ClaimsFirstTrip);
    }

    [PostgresFact]
    public async Task CatalogPersistsVisibilityExactCodesAndRejectsStaleVersion()
    {
        var one = Campaign("CODE", quota: null);
        var hidden = Campaign("code", quota: null, enabled: false);
        await using var store = await Store.CreateAsync(one, hidden);
        await using var db = store.Context();
        var repo = Repo(db);
        Assert.Equal(one.Id, Assert.Single(await repo.ListAsync(Now, null, 10, default)).Id);
        Assert.Equal(2, (await repo.ListAsync(null, null, 10, default)).Count);
        var page = await repo.ListAsync(null, null, 1, default);
        Assert.NotEqual(page[0].Id, Assert.Single(await repo.ListAsync(null, page[0].Id, 1, default)).Id);
        var stale = await db.Set<VersionedPromotion>().SingleAsync(x => x.Id == one.Id);
        await using (var other = store.Context())
        {
            await using var tx = await other.Database.BeginTransactionAsync();
            var tracked = (await Repo(other).GetAsync(one.Id, default))!;
            var t = tracked.Terms;
            tracked.Update(new PromotionTerms(t.Id, t.Code, "Updated", t.ValidFrom, t.ValidTo, t.Enabled,
                t.Kind, t.Eligibility, t.BasisPoints, t.FixedMinor, t.MaximumMinor, t.TotalQuota, t.PerActorQuota, t.CityId), 1);
            await other.SaveChangesAsync(); await tx.CommitAsync();
        }
        stale.Update(stale.Terms, 1);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        await using var fresh = store.Context();
        var loaded = await fresh.Set<VersionedPromotion>().AsNoTracking().SingleAsync(x => x.Id == one.Id);
        Assert.Equal(2, loaded.Version);
        Assert.Equal("Updated", loaded.Terms.Title);
    }

    [PostgresFact]
    public async Task StorageRejectsDuplicateQuoteBookingAndFirstTripEvenIfApplicationBypassed()
    {
        var p = Campaign("CODE", PromotionEligibility.FirstTrip, null);
        await using var store = await Store.CreateAsync(p);
        var rider = Guid.NewGuid(); var quote = Quote(rider);
        var binding = await Bind(store, quote, "CODE"); var booking = Guid.NewGuid();
        Assert.True(await Redeem(store, quote, binding, booking));
        foreach (var duplicate in new[] {
            new CouponRedemption(p.Id, 1, quote.QuoteId, Guid.NewGuid(), Guid.NewGuid(), 1001, 500, false, Now),
            new CouponRedemption(p.Id, 1, Guid.NewGuid(), Guid.NewGuid(), booking, 1001, 500, false, Now),
            new CouponRedemption(p.Id, 1, Guid.NewGuid(), rider, Guid.NewGuid(), 1001, 500, true, Now) })
        {
            await using var db = store.Context();
            db.Add(duplicate);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }
        await using var verify = store.Context();
        Assert.Single(await verify.Set<CouponRedemption>().ToListAsync());
    }

    [PostgresFact]
    public async Task PreviewUsesOwnedQuoteAndRealRedemptionCountsAndWriteRequiresTransaction()
    {
        var p = Campaign("CODE");
        await using var store = await Store.CreateAsync(p);
        var rider = Guid.NewGuid(); var quote = Quote(rider);
        await using (var db = store.Context())
        {
            var repo = Repo(db, quote);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.LockAndReadAsync(rider, quote.QuoteId, "CODE", Zone, default));
            var preview = new CouponCheckService(repo, new Clock(), DiscountRounding.Down);
            var own = await preview.CheckAsync(Actor(rider), new("CODE", quote.QuoteId), default);
            Assert.Equal(500, own.Discount!.MinorUnits);
            var foreign = await preview.CheckAsync(Actor(Guid.NewGuid()), new("CODE", quote.QuoteId), default);
            Assert.False(foreign.Eligible); Assert.Equal("quote_not_found", foreign.ReasonCode);
        }
        var binding = await Bind(store, quote, "CODE");
        Assert.True(await Redeem(store, quote, binding, Guid.NewGuid()));
        await using var fresh = store.Context();
        var service = new CouponCheckService(Repo(fresh, quote), new Clock(), DiscountRounding.Down);
        Assert.False((await service.CheckAsync(Actor(rider), new("CODE", quote.QuoteId), default)).Eligible);
    }
    private sealed record TestLedgerCredit(Guid Id, Guid CampaignId, Guid CaptainId, long Amount);
    private sealed class TestLedger(TestContext db) : IIncentiveLedger
    {
        public Task<Guid> StageCreditAsync(Guid campaignId, Guid captainId, long amountMinor, string currency, CancellationToken ct)
        {
            Assert.NotNull(db.Database.CurrentTransaction);
            Assert.Equal("YER", currency);
            var id = Guid.NewGuid();
            db.Add(new TestLedgerCredit(id, campaignId, captainId, amountMinor));
            return Task.FromResult(id);
        }
    }
    private sealed class CompletedTrips(params CompletedTripFact[] facts) : IIncentiveTripSource
    {
        public Task<IReadOnlyList<CompletedTripFact>> ReadCompletedAsync(Guid captainId, DateTimeOffset startsAt,
            DateTimeOffset expiresAt, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CompletedTripFact>>(facts.Where(x => x.CaptainId == captainId).ToArray());
    }

    [PostgresFact]
    public async Task ReferralSignupRollbackAndRetryAreAtomicAndOneInviterWins()
    {
        var inviter = new UserAccount(Guid.NewGuid(), "+967700000001", "rider", Now.AddDays(-2));
        var other = new UserAccount(Guid.NewGuid(), "+967700000002", "rider", Now.AddDays(-1));
        var rider = new UserAccount(Guid.NewGuid(), "+967700000003", "rider", Now);
        await using var store = await Store.CreateAsync(inviter, other,
            new ReferralProfile(inviter.Id, "ONE", "https://example.invalid/one"),
            new ReferralProfile(other.Id, "TWO", "https://example.invalid/two"));
        async Task Signup(bool commit)
        {
            await using var db = store.Context();
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Add(new UserAccount(rider.Id, rider.Phone, "rider", Now));
            var repo = new ReferralProfileStore(db);
            var service = new ReferralSignupParticipant(repo, new ReferralIdentitySource(db),
                new Clock(), TimeSpan.FromMinutes(5));
            var a = await service.AttributeAsync(rider.Id, "ONE", default);
            Assert.Equal(inviter.Id, a.ReferrerId);
            Assert.Equal(a, await service.AttributeAsync(rider.Id, "ONE", default));
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                service.AttributeAsync(rider.Id, "TWO", default))).Status);
            await db.SaveChangesAsync();
            if (commit) await tx.CommitAsync(); else await tx.RollbackAsync();
        }
        await Signup(false);
        await using (var db = store.Context())
        {
            Assert.Empty(await db.Set<ReferralAttribution>().ToListAsync());
            Assert.False(await db.Set<UserAccount>().AnyAsync(x => x.Id == rider.Id));
        }
        await Signup(true);
        await using var fresh = store.Context();
        Assert.Equal(inviter.Id, (await fresh.Set<ReferralAttribution>().SingleAsync()).ReferrerId);
        Assert.True(await fresh.Set<UserAccount>().AnyAsync(x => x.Id == rider.Id));
        var profile = await new ReferralProfileStore(fresh).ReadAsync(inviter.Id, default);
        Assert.Equal("ONE", profile!.Code);
    }

    [PostgresFact]
    public async Task IncentiveCreditAndReceiptRollbackTogetherAndConcurrentRetriesSettleOnce()
    {
        var captain = Guid.NewGuid();
        var campaign = new IncentiveCampaign(Guid.NewGuid(), "Campaign", Now.AddDays(-1), Now.AddDays(1), 2, 1000);
        var trips = new CompletedTrips(new(Guid.NewGuid(), captain, Now.AddMinutes(-1)), new(Guid.NewGuid(), captain, Now));
        await using var store = await Store.CreateAsync(campaign, new IncentiveAssignment(campaign.Id, captain, null));
        async Task<IncentiveSettlement> Settle(bool commit)
        {
            await using var db = store.Context();
            await using var tx = await db.Database.BeginTransactionAsync();
            var service = new IncentiveSettlementParticipant(new EngagementRepository(db, trips), new TestLedger(db), new Clock());
            var result = await service.SettleAsync(campaign.Id, captain, default);
            Assert.Equal(result, await service.SettleAsync(campaign.Id, captain, default));
            await db.SaveChangesAsync();
            if (commit) await tx.CommitAsync(); else await tx.RollbackAsync();
            return result;
        }
        await Settle(false);
        await using (var db = store.Context())
        {
            Assert.Empty(await db.Set<IncentiveSettlement>().ToListAsync());
            Assert.Empty(await db.Set<TestLedgerCredit>().ToListAsync());
        }
        var outcomes = await Task.WhenAll(Settle(true), Settle(true));
        Assert.Equal(outcomes[0], outcomes[1]);
        await using var fresh = store.Context();
        var settlement = await fresh.Set<IncentiveSettlement>().SingleAsync();
        var credit = await fresh.Set<TestLedgerCredit>().SingleAsync();
        Assert.Equal(credit.Id, settlement.LedgerEntryId);
        Assert.Equal(1000, credit.Amount);
        var repo = new EngagementRepository(fresh, trips);
        Assert.Empty(await repo.ListAsync(Guid.NewGuid(), null, 10, default));
        Assert.Equal(campaign.Id, Assert.Single(await repo.ListAsync(captain, null, 10, default)).Campaign.Id);
    }
    [PostgresFact]
    public async Task DurableCouponBindingIsImmutableOwnerScopedAndRolledBackWithRedemption()
    {
        var campaign = Campaign("CODE");
        var other = Campaign("OTHER");
        var quote = Quote(Guid.NewGuid());
        await using var store = await Store.CreateAsync(campaign, other);
        PersistedCouponBookingParticipant Participant(TestContext db) =>
            new(Service(Repo(db)), new CouponQuoteBindingStore(db));

        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var binding = await Participant(db).BindForIssueAsync(Actor(quote.RiderId), quote, "CODE", default);
            Assert.Equal(500, binding.DiscountMinor);
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }
        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            Assert.Null(await new CouponQuoteBindingStore(db).ReadOwnedBindingAsync(quote.RiderId, quote.QuoteId, default));
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Participant(db)
                .RedeemForBookingAsync(Actor(quote.RiderId), quote, Guid.NewGuid(), default))).Status);
        }
        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var participant = Participant(db);
            var first = await participant.BindForIssueAsync(Actor(quote.RiderId), quote, "CODE", default);
            Assert.Equal(first, await participant.BindForIssueAsync(Actor(quote.RiderId), quote, "CODE", default));
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => participant
                .BindForIssueAsync(Actor(quote.RiderId), quote, "OTHER", default))).Status);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var bindings = new CouponQuoteBindingStore(db);
            Assert.Null(await bindings.ReadOwnedBindingAsync(Guid.NewGuid(), quote.QuoteId, default));
            var loaded = await bindings.ReadOwnedBindingAsync(quote.RiderId, quote.QuoteId, default);
            Assert.NotNull(loaded);
            Assert.Equal(campaign.Id, loaded.PromotionId);
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Participant(db).RedeemForBookingAsync(
                Actor(quote.RiderId), quote with { GrossFareMinor = 1 }, Guid.NewGuid(), default))).Status);
            await Participant(db).RedeemForBookingAsync(Actor(quote.RiderId), quote, Guid.NewGuid(), default);
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }
        await using (var db = store.Context())
        {
            Assert.Single(await db.Set<QuotedCoupon>().ToListAsync());
            Assert.Empty(await db.Set<CouponRedemption>().ToListAsync());
            await using var tx = await db.Database.BeginTransactionAsync();
            await Participant(db).RedeemForBookingAsync(Actor(quote.RiderId), quote, Guid.NewGuid(), default);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        await using var fresh = store.Context();
        Assert.Single(await fresh.Set<QuotedCoupon>().ToListAsync());
        Assert.Equal(500, Assert.Single(await fresh.Set<CouponRedemption>().ToListAsync()).DiscountMinor);
    }
    [PostgresFact]
    public async Task ReferralProfileProvisioningCommitsWithSignupAndReplaysAcrossContexts()
    {
        var rider = new UserAccount(Guid.NewGuid(), "+967700000004", "rider", Now);
        await using var store = await Store.CreateAsync();
        var policy = new ReferralSharePolicy("https://example.invalid/invite/");
        async Task<ReferralProfile> Signup(bool commit)
        {
            await using var db = store.Context();
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Add(new UserAccount(rider.Id, rider.Phone, "rider", Now));
            var participant = new ReferralProvisioningParticipant(new ReferralProfileStore(db),
                new ReferralIdentitySource(db), policy);
            var result = await participant.EnsureProfileAsync(rider.Id, default);
            Assert.Equal(result, await participant.EnsureProfileAsync(rider.Id, default));
            Assert.StartsWith(policy.BaseUri.AbsoluteUri, result.ShareUrl);
            await db.SaveChangesAsync();
            if (commit) await tx.CommitAsync(); else await tx.RollbackAsync();
            return result;
        }
        await Signup(false);
        await using (var db = store.Context())
        {
            Assert.Empty(await db.Set<ReferralProfile>().ToListAsync());
            Assert.Empty(await db.Set<UserAccount>().ToListAsync());
        }
        var expected = await Signup(true);
        async Task<ReferralProfile> Replay()
        {
            await using var db = store.Context();
            await using var tx = await db.Database.BeginTransactionAsync();
            var result = await new ReferralProvisioningParticipant(new ReferralProfileStore(db),
                new ReferralIdentitySource(db), new ReferralSharePolicy("https://example.invalid/new/"))
                .EnsureProfileAsync(rider.Id, default);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return result;
        }
        var results = await Task.WhenAll(Replay(), Replay());
        Assert.All(results, x => Assert.Equal(expected, x));
        await using var fresh = store.Context();
        Assert.Equal(expected, Assert.Single(await fresh.Set<ReferralProfile>().ToListAsync()));
        var reader = new ReferralReadService(new ReferralProfileStore(fresh));
        Assert.Equal(expected.Code, (await reader.GetAsync(Actor(rider.Id), default)).Code);
        Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
            reader.GetAsync(Actor(Guid.NewGuid()), default))).Status);
    }
    [PostgresFact]
    public async Task SignupWorkflowCommitsAccountAttributionAndProfileTogether()
    {
        var inviter = new UserAccount(Guid.NewGuid(), "+967700000005", "rider", Now.AddDays(-2));
        var rider = new UserAccount(Guid.NewGuid(), "+967700000006", "rider", Now);
        await using var store = await Store.CreateAsync(inviter,
            new ReferralProfile(inviter.Id, "INVITER", "https://example.invalid/inviter"));
        ReferralSignupWorkflow Workflow(DbContext db)
        {
            var repo = new ReferralProfileStore(db);
            var identities = new ReferralIdentitySource(db);
            return new(new ReferralSignupParticipant(repo, identities, new Clock(), TimeSpan.FromMinutes(5)),
                new ReferralProvisioningParticipant(repo, identities,
                    new ReferralSharePolicy("https://example.invalid/invite/")));
        }
        async Task<ReferralSignupResult> Signup(bool commit)
        {
            await using var db = store.Context();
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Add(new UserAccount(rider.Id, rider.Phone, "rider", Now));
            var workflow = Workflow(db);
            Assert.Equal(404, (await Assert.ThrowsAsync<AppFault>(() =>
                workflow.CompleteAsync(rider.Id, "UNKNOWN", default))).Status);
            Assert.DoesNotContain(db.ChangeTracker.Entries<ReferralProfile>(), e => e.State == EntityState.Added);
            var result = await workflow.CompleteAsync(rider.Id, "INVITER", default);
            Assert.Equal(inviter.Id, result.RequestedAttribution!.ReferrerId);
            Assert.Equal(rider.Id, result.Profile.OwnerId);
            Assert.Equal(result, await workflow.CompleteAsync(rider.Id, "INVITER", default));
            await db.SaveChangesAsync();
            if (commit) await tx.CommitAsync(); else await tx.RollbackAsync();
            return result;
        }
        await Signup(false);
        await using (var db = store.Context())
        {
            Assert.False(await db.Set<UserAccount>().AnyAsync(x => x.Id == rider.Id));
            Assert.False(await db.Set<ReferralProfile>().AnyAsync(x => x.OwnerId == rider.Id));
            Assert.Empty(await db.Set<ReferralAttribution>().ToListAsync());
        }
        var expected = await Signup(true);
        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var workflow = Workflow(db);
            Assert.Equal(expected.Profile, (await workflow.CompleteAsync(rider.Id, null, default)).Profile);
            Assert.Equal(expected.Profile, (await workflow.CompleteAsync(rider.Id, "INVITER", default)).Profile);
            Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() =>
                workflow.CompleteAsync(rider.Id, expected.Profile.Code, default))).Status);
            await tx.CommitAsync();
        }
        await using var fresh = store.Context();
        Assert.Equal(expected.Profile, await fresh.Set<ReferralProfile>().SingleAsync(x => x.OwnerId == rider.Id));
        Assert.Equal(inviter.Id, (await fresh.Set<ReferralAttribution>().SingleAsync()).ReferrerId);
        Assert.True(await fresh.Set<UserAccount>().AnyAsync(x => x.Id == rider.Id));
    }
    [PostgresFact]
    public async Task CouponBindingDeadlineRemainsExactAcrossStorageAndRedemption()
    {
        var rider = Guid.NewGuid();
        var quote = Quote(rider) with { ExpiresAt = Now.AddMinutes(5).AddTicks(7) };
        var promotion = new VersionedPromotion(new PromotionTerms(Guid.NewGuid(), "PRECISION", "Offer",
            Now.AddMinutes(-1).AddTicks(7), Now.AddMinutes(8).AddTicks(9), true,
            DiscountKind.Percentage, PromotionEligibility.All, 5000, null, null, 1, null, City));
        await using var store = await Store.CreateAsync(promotion);
        QuotedCoupon binding;
        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var participant = new PersistedCouponBookingParticipant(Service(Repo(db)), new CouponQuoteBindingStore(db));
            binding = await participant.BindForIssueAsync(Actor(rider), quote, "PRECISION", default);
            Assert.Equal(Now.AddMinutes(5), binding.ExpiresAt);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        await using (var db = store.Context())
        {
            Assert.Equal(promotion.ValidFrom, (await db.Set<VersionedPromotion>().SingleAsync()).ValidFrom);
            Assert.Equal(binding, await db.Set<QuotedCoupon>().SingleAsync());
            await using var tx = await db.Database.BeginTransactionAsync();
            var participant = new PersistedCouponBookingParticipant(Service(Repo(db)), new CouponQuoteBindingStore(db));
            var redeemed = await participant.RedeemForBookingAsync(Actor(rider), quote, Guid.NewGuid(), default);
            Assert.Equal(binding.DiscountMinor, redeemed.DiscountMinor);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
    }
    private sealed class AdvancingClock : TimeProvider
    {
        private long ticks = Now.UtcTicks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void AdvanceTo(DateTimeOffset instant) => Interlocked.Exchange(ref ticks, instant.UtcTicks);
    }

    [PostgresFact]
    public async Task ActualCatalogLockWaitCannotExtendQuoteDeadlineOrPersistCouponWrites()
    {
        var rider = Guid.NewGuid();
        var promotion = Campaign("LOCKWAIT", quota: null);
        var issued = Quote(rider);
        var unissued = Quote(rider);
        await using var store = await Store.CreateAsync(promotion);
        await using (var db = store.Context())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var participant = new PersistedCouponBookingParticipant(Service(Repo(db)), new CouponQuoteBindingStore(db));
            await participant.BindForIssueAsync(Actor(rider), issued, "LOCKWAIT", default);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        async Task VerifyBlockedRequest(bool redemption)
        {
            var clock = new AdvancingClock();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var ct = timeout.Token;
            await using var holder = store.Context();
            await using var holderTx = await holder.Database.BeginTransactionAsync(ct);
            // Take exactly the same transaction-scoped advisory lock as the production adapter.
            await Repo(holder).LockAndReadAsync(rider, issued.QuoteId, "LOCKWAIT", Zone, ct);
            await using var waiter = store.Context();
            await waiter.Database.OpenConnectionAsync(ct);
            var pid = ((NpgsqlConnection)waiter.Database.GetDbConnection()).ProcessID;
            await using var waiterTx = await waiter.Database.BeginTransactionAsync(ct);
            var participant = new PersistedCouponBookingParticipant(
                new CouponBookingService(Repo(waiter), clock, DiscountRounding.Down),
                new CouponQuoteBindingStore(waiter));
            Task attempt = redemption
                ? participant.RedeemForBookingAsync(Actor(rider), issued, Guid.NewGuid(), ct)
                : participant.BindForIssueAsync(Actor(rider), unissued, "LOCKWAIT", ct);
            try
            {
                // Observe PostgreSQL itself, not a timing-dependent sleep or a mocked lock.
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    Assert.False(attempt.IsCompleted, "Coupon request unexpectedly completed before lock release.");
                    var blocked = await holder.Database.SqlQuery<bool>(
                        $"""SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = {pid} AND locktype = 'advisory' AND NOT granted) AS "Value" """)
                        .SingleAsync(ct);
                    if (blocked) break;
                    await Task.Delay(20, ct);
                }
                clock.AdvanceTo(issued.ExpiresAt);
            }
            catch
            {
                timeout.Cancel();
                throw;
            }
            finally
            {
                await holderTx.RollbackAsync(CancellationToken.None);
                // Ensure an unsuccessful observation cannot leave an unobserved database task.
                if (ct.IsCancellationRequested)
                {
                    try { await attempt; }
                    catch (Exception) { /* Preserve the original observation failure. */ }
                }
            }
            var error = await Assert.ThrowsAsync<AppFault>(async () => await attempt);
            Assert.Equal(409, error.Status);
            Assert.DoesNotContain(waiter.ChangeTracker.Entries<QuotedCoupon>(), e => e.State == EntityState.Added);
            Assert.DoesNotContain(waiter.ChangeTracker.Entries<CouponRedemption>(), e => e.State == EntityState.Added);
            await waiter.SaveChangesAsync(ct);
            await waiterTx.CommitAsync(ct);
        }

        await VerifyBlockedRequest(false);
        await VerifyBlockedRequest(true);
        await using var verify = store.Context();
        Assert.Equal(issued.QuoteId, (await verify.Set<QuotedCoupon>().SingleAsync()).QuoteId);
        Assert.Empty(await verify.Set<CouponRedemption>().ToListAsync());
    }
}
