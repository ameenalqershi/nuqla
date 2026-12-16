using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Catalog;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.IntegrationTests.Catalog;

public sealed class CatalogProvisioningTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero);

    /// <summary>The very file that ships with the product prices a trip in an empty database.</summary>
    [PostgresFact]
    public async Task PublishedCatalogOpensServiceAndReappliesSafely()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "infra/docker/catalog.json"))) root = root.Parent;
        var text = await File.ReadAllTextAsync(Path.Combine(root!.FullName, "infra/docker/catalog.json"));
        var policy = await File.ReadAllTextAsync(Path.Combine(root.FullName, "infra/docker/policy.env"));
        var published = CatalogFile.Parse(text);
        // The owner, not the repository, approves prices.
        Assert.False(published.Approved);
        Assert.All(published.Zones, z => Assert.Contains(z.CityId.ToString(), policy, StringComparison.Ordinal));
        Guid[] cities = published.Zones.Select(z => z.CityId).ToArray();
        var file = published with { Approved = true };

        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_catalog_" + Guid.NewGuid().ToString("N") + "_test";
        var options = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(options, cs.ConnectionString);
        NuqlaDbContext Context() => new(options.Options);
        async Task<IReadOnlyList<string>> Apply(CatalogFile f, DateTimeOffset at)
        {
            await using var db = Context();
            return await CatalogProvisioning.ApplyAsync(db, f, cities, at, default);
        }
        async Task Refused(CatalogFile f)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(f, Now));
        }
        try
        {
            await using (var db = Context())
            {
                await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
                await DatabaseMigrator.MigrateAsync(db);
            }
            await Refused(published);
            await Refused(file with { Zones = [file.Zones[0] with { CityId = Guid.NewGuid() }] });
            await Refused(file with { Tariffs = [file.Tariffs[0] with { CategoryId = Guid.NewGuid() }] });
            await Refused(file with { Tariffs = [file.Tariffs[0] with { BaseFare = 1.001m }] });
            await Refused(file with { Tariffs = [file.Tariffs[0], file.Tariffs[0] with { Id = Guid.NewGuid() }] });
            // Overlap is only known after saving, and must roll everything back.
            await Refused(file with { Zones = [file.Zones[0], file.Zones[0] with { Id = Guid.NewGuid() }] });
            await using (var db = Context()) Assert.False(await db.Set<FleetCategory>().AnyAsync());

            Assert.Equal(7, (await Apply(file, Now)).Count);
            Assert.Empty(await Apply(file, Now.AddHours(1)));
            var economy = file.Tariffs[0];
            await using (var db = Context())
            {
                var zone = Assert.Single(await new ZoneRepository(db).ListAsync(null, null, 10, default));
                Assert.True(zone.Contains(new GeoCoordinate(15.3547, 44.2066)));  // Old City of Sana'a
                var price = await new PricingRepository(db).EffectiveAsync(zone.Id, economy.CategoryId, Now, default);
                Assert.Equal((40_000, 18_000, 80_000, 1_500), (price!.BaseFare, price.PerKilometer, price.MinimumFare, price.CommissionBasisPoints));
            }
            var raised = file with { Tariffs = [economy with { BaseFare = 450 }, .. file.Tariffs.Skip(1)], Categories = [.. file.Categories.Take(2), file.Categories[2] with { Enabled = false }] };
            Assert.Equal(2, (await Apply(raised, Now.AddHours(2))).Count);
            await using (var db = Context())
            {
                // The old revision stays for trips that were priced with it.
                var fares = await db.Set<FareTariff>().Where(t => t.Id == economy.Id).OrderBy(t => t.Version).Select(t => t.BaseFare).ToListAsync();
                Assert.Equal(new List<long> { 40_000, 45_000 }, fares);
                var family = await db.Set<FleetCategory>().SingleAsync(c => c.Id == file.Categories[2].Id);
                Assert.Equal((false, 2L), (family.Enabled, family.Version));
                var audit = await db.Set<AuditEntry>().ToListAsync();
                Assert.Equal(9, audit.Count);
                Assert.Contains(audit, a => a.Action == "tariff.update" && a.Before!.Contains("بداية 400", StringComparison.Ordinal) && a.After!.Contains("بداية 450", StringComparison.Ordinal));
            }
        }
        finally
        {
            await using var db = Context();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
