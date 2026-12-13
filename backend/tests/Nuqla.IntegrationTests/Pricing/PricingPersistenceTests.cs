using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class PricingPersistenceTests
{
    private static NuqlaDbContext Context()
    {
        var connection = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(connection).Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, connection!);
        return new(options.Options);
    }

    private static AuthenticatedActor Actor(string role, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), role, permissions);

    private static PricingService Service(NuqlaDbContext db, TestClock clock) =>
        new(new PricingRepository(db), new EfUnitOfWork(db), clock);

    private static Money Yer(long value) => new(value, "YER");
    private static PricingRuleInput Revision(DateTimeOffset when, bool enabled = true) =>
        new(Yer(200), Yer(300), Yer(60), Yer(0), Yer(30), 15000, 1250, when, enabled);

    [PostgresFact]
    public async Task ScopedRevisionRequiresExactIndependentApprovalAndLiveScope()
    {
        var clock = new TestClock { Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero) };
        var admin = Actor("control", "prc-01.updatePricing");
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            100, 200, 60, 0, 30, 15000, 1250, clock.Now, true);
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            db.Add(tariff);
            await db.SaveChangesAsync();
        }
        var authority = new Approval(clock);
        var input = Revision(clock.Now.AddMinutes(2));
        async Task<PricingRule> Update(long version)
        {
            await using var db = Context();
            return await new ScopedPricingAdministration(Service(db, clock), authority)
                .UpdateAsync(admin, tariff.Id, version, input, default);
        }
        authority.Access = false;
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Update(1))).Status);
        Assert.Equal(0, authority.Calls);
        authority.Access = true;
        authority.Mode = "self";
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Update(1))).Status);
        authority.Mode = "digest";
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Update(1))).Status);
        authority.Mode = "expired";
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Update(1))).Status);
        authority.Mode = "revoke";
        Assert.Equal(403, (await Assert.ThrowsAsync<AppFault>(() => Update(1))).Status);
        authority.Access = true;
        authority.Mode = "valid";
        await using (var verify = Context())
            Assert.Equal(1, await verify.Set<FareTariff>().CountAsync(t => t.Id == tariff.Id));
        var revised = await Update(1);
        Assert.Equal(2, revised.Version);
        Assert.Equal(tariff.ZoneId, revised.ZoneId);
        Assert.Equal(input.BaseFare, revised.BaseFare);
        Assert.Equal(412, (await Assert.ThrowsAsync<AppFault>(() => Update(1))).Status);
        await using var final = Context();
        Assert.Equal(2, await final.Set<FareTariff>().CountAsync(t => t.Id == tariff.Id));
    }

    // Controlled authority only: durable ID-02 proposal/audit is a separate gate.
    private sealed class Approval(TestClock clock) : IPricingAdministrationAuthority
    {
        public bool Access { get; set; } = true;
        public string Mode { get; set; } = "valid";
        public int Calls { get; private set; }
        public Task<bool> CanAccessAsync(AuthenticatedActor actor, Guid tariffId, CancellationToken ct) =>
            Task.FromResult(Access);
        public Task<PricingApprovalReceipt?> StageApprovedChangeAsync(AuthenticatedActor actor,
            PricingChange change, CancellationToken ct)
        {
            Calls++;
            Assert.Equal(change.Before.Version + 1, change.After.Version);
            Assert.Equal(ScopedPricingAdministration.ComputeDigest(change.Before, change.After), change.Digest);
            if (Mode == "revoke") Access = false;
            return Task.FromResult<PricingApprovalReceipt?>(new(Guid.NewGuid(), Guid.NewGuid(),
                Mode == "self" ? actor.Id : Guid.NewGuid(), actor.Id,
                Mode == "digest" ? "different" : change.Digest,
                Mode == "expired" ? clock.Now : clock.Now.AddMinutes(1)));
        }
    }

    [PostgresFact]
    public async Task ImmutableRevisionsAndQuotesSurviveRestartAndEnforceActorAndEffectiveVersion()
    {
        var clock = new TestClock { Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero) };
        var rider = Actor("rider");
        var control = Actor("control", "prc-01.listPricing", "prc-01.updatePricing");
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            100, 200, 60, 0, 30, 15000, 1250, clock.Now, true);
        var route = new ResolvedFareContext(Guid.NewGuid(), Guid.NewGuid(), tariff.ZoneId,
            tariff.CategoryId, 4, 1500, 90, false);
        Guid quoteId;
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            db.Add(tariff);
            await db.SaveChangesAsync();
            var service = Service(db, clock);
            var quote = await service.IssueResolvedAsync(rider, route, TimeSpan.FromMinutes(5), default);
            quoteId = quote.Id;
            Assert.Equal(490L, quote.AmountMinorUnits);
            var revision = await new ScopedPricingAdministration(service, new Approval(clock)).UpdateAsync(control, tariff.Id, 1, Revision(clock.Now.AddMinutes(1)), default);
            Assert.Equal(2L, revision.Version);
            var stale = await Assert.ThrowsAsync<AppFault>(() =>
                new ScopedPricingAdministration(service, new Approval(clock)).UpdateAsync(control, tariff.Id, 1, Revision(clock.Now.AddMinutes(2)), default));
            Assert.Equal(412, stale.Status);
        }
        await using (var db = Context())
        {
            var service = Service(db, clock);
            var quote = await service.GetOwnedQuoteAsync(rider, quoteId, default);
            Assert.Equal(490L, quote.AmountMinorUnits);
            Assert.Equal(61L, quote.CommissionMinorUnits);
            Assert.Equal(route.PickupId, quote.PickupId);
            var foreign = await Assert.ThrowsAsync<AppFault>(() => service.GetOwnedQuoteAsync(Actor("rider"), quoteId, default));
            Assert.Equal(404, foreign.Status);
            var forbidden = await Assert.ThrowsAsync<AppFault>(() => service.ListAsync(rider, null, 25, default));
            Assert.Equal(403, forbidden.Status);
            var repository = new PricingRepository(db);
            Assert.Equal(1L, (await repository.EffectiveAsync(tariff.ZoneId, tariff.CategoryId, clock.Now, default))!.Version);
            clock.Now = clock.Now.AddMinutes(1);
            var effective = (await repository.EffectiveAsync(tariff.ZoneId, tariff.CategoryId, clock.Now, default))!;
            Assert.Equal(2L, effective.Version);
            Assert.False(quote.CanBook(rider.Id, route.PickupId, route.DestinationId, route.ZoneId,
                route.CategoryId, 4, 4, effective, clock.Now));
            var fresh = await service.IssueResolvedAsync(rider, route, TimeSpan.FromMinutes(5), default);
            Assert.Equal(740L, fresh.AmountMinorUnits);
            await new ScopedPricingAdministration(service, new Approval(clock)).UpdateAsync(control, tariff.Id, 2, Revision(clock.Now, false), default);
            var disabled = await Assert.ThrowsAsync<AppFault>(() =>
                service.IssueResolvedAsync(rider, route, TimeSpan.FromMinutes(5), default));
            Assert.Equal(409, disabled.Status);
            Assert.Equal(3, await db.Set<FareTariff>().CountAsync(x => x.Id == tariff.Id));
        }
    }

    [PostgresFact]
    public async Task ConcurrentRevisionsAllowExactlyOneExpectedVersionAndRejectForeignCurrency()
    {
        var clock = new TestClock { Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero) };
        var admin = Actor("control", "prc-01.updatePricing");
        var tariff = new FareTariff(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            100, 200, 60, 0, 30, 15000, 1250, clock.Now, true);
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            db.Add(tariff);
            await db.SaveChangesAsync();
            var service = Service(db, clock);
            var invalid = await Assert.ThrowsAsync<AppFault>(() => new ScopedPricingAdministration(service, new Approval(clock)).UpdateAsync(admin, tariff.Id, 1,
                Revision(clock.Now) with { BaseFare = new Money(200, "USD") }, default));
            Assert.Equal(400, invalid.Status);
            var denied = await Assert.ThrowsAsync<AppFault>(() => new ScopedPricingAdministration(service, new Approval(clock)).UpdateAsync(Actor("control"), tariff.Id, 1,
                Revision(clock.Now), default));
            Assert.Equal(403, denied.Status);
        }
        async Task<int> Attempt()
        {
            await using var db = Context();
            try { await new ScopedPricingAdministration(Service(db, clock), new Approval(clock)).UpdateAsync(admin, tariff.Id, 1, Revision(clock.Now), default); return 200; }
            catch (AppFault fault) { return fault.Status; }
        }
        Assert.Equal(new[] { 200, 412 }, (await Task.WhenAll(Attempt(), Attempt())).Order().ToArray());
        await using var verify = Context();
        Assert.Equal(2, await verify.Set<FareTariff>().CountAsync(x => x.Id == tariff.Id));
    }
}
