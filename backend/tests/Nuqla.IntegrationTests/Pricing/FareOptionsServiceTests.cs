using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Pricing;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;
using StoredQuote = Nuqla.Domain.Pricing.FareQuote;

namespace Nuqla.IntegrationTests.Pricing;

public sealed class FareOptionsServiceTests
{
    [PostgresFact]
    public async Task AvailableOptionsShareRouteAndSnapshotAndPersistAtomically()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw));
        Assert.EndsWith("_test", new NpgsqlConnectionStringBuilder(raw).Database ?? "", StringComparison.Ordinal);
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, raw!);
        NuqlaDbContext Context() => new(options.Options);
        var clock = new TestClock { Now = new(2026, 12, 13, 4, 0, 0, TimeSpan.Zero) };
        var actor = new AuthenticatedActor(Guid.NewGuid(), Guid.NewGuid(), "rider", []);
        var zone = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var unavailable = Guid.NewGuid();
        var request = new FareRequest(new Address(Guid.NewGuid(), "from", "from", new GeoPoint(15.3, 44.2)),
            new Address(Guid.NewGuid(), "to", "to", new GeoPoint(15.4, 44.3)));
        VerifiedQuoteInput Input(Guid category, string name, int seats, int eta) =>
            new(new(request.Pickup.Id, request.Destination.Id, zone, category, seats, 1500, 90, false,
                new(zone, 1, 10000, zone, 1, 10000, 1, 15.3, 44.2, 15.4, 44.3, clock.Now), clock.Now.AddSeconds(30)), name, eta, eta + 10);
        var first = Input(a, "Economy", 4, 30);
        var second = Input(b, "Large", 6, 60);
        await using (var db = Context())
        {
            await DatabaseMigrator.MigrateAsync(db);
            db.AddRange(new FareTariff(Guid.NewGuid(), zone, a, 1, 100, 200, 60, 0, 30, 15000, 1250, clock.Now, true),
                new FareTariff(Guid.NewGuid(), zone, b, 1, 200, 300, 60, 0, 30, 15000, 1250, clock.Now, true));
            await db.SaveChangesAsync();
        }
        async Task<FareOptions> Issue(FareRequest payload, params VerifiedQuoteInput[] inputs)
        {
            await using var db = Context();
            var service = new FareOptionsService(new PricingService(new PricingRepository(db), new EfUnitOfWork(db), clock, zoneGuard: new TestZoneCommitGuard(), fleetGuard: new TestZoneCommitGuard()));
            return await service.IssueAsync(actor, payload, _ => Task.FromResult<IReadOnlyList<VerifiedQuoteInput>>(inputs),
                10, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), default);
        }
        Assert.Empty((await Issue(request)).Quotes);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Issue(request, first,
            second with { Fare = second.Fare with { AvailabilityValidUntil = clock.Now } }))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Issue(request,
            first with { Fare = first.Fare with { AvailabilityValidUntil = null } }))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Issue(request, first, first))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Issue(request, first,
            second with { Fare = second.Fare with { DistanceMeters = 2000 } }))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Issue(request with { CategoryId = a }, first, second))).Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<AppFault>(() => Issue(request, first, Input(unavailable, "Missing", 4, 30)))).Status);
        await using (var verify = Context())
            Assert.Empty(await verify.Set<StoredQuote>().Where(q => q.RiderId == actor.Id).ToListAsync());

        var result = await Issue(request, first, second);
        Assert.Equal(2, result.Quotes.Count);
        Assert.Equal(new Money(490, "YER"), result.Quotes[0].Amount);
        Assert.Equal(new Money(740, "YER"), result.Quotes[1].Amount);
        Assert.Equal(60, result.Quotes[1].PickupEtaMinSeconds);
        Assert.Equal(result.Quotes[0].ExpiresAt, result.Quotes[1].ExpiresAt);
        Assert.Null(result.Route);
        await using var final = Context();
        var stored = await final.Set<StoredQuote>().Where(q => q.RiderId == actor.Id).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(result.Quotes, q => Assert.Contains(stored, s => s.Id == q.Id && s.ExpiresAt == q.ExpiresAt));
        Assert.Single(stored.Select(q => q.IssuedAt).Distinct());
    }
}
