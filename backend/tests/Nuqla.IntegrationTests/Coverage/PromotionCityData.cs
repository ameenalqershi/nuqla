using Nuqla.Application.Promotions;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>Test data that places promotions and trips in cities: a service zone of a city, a staff
/// member assigned to a city, and a fixed zone-to-city answer for stores without geography tables.</summary>
internal static class PromotionCityData
{
    /// <summary>A service zone of the city, committed with everything else the context holds.</summary>
    public static async Task AddZoneAsync(NuqlaDbContext db, Guid zone, Guid city)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        new ZoneRepository(db).Add(new ServiceZone(zone, city, "Zone " + zone.ToString("N")[..6],
            [new(15, 44), new(15, 45), new(16, 45), new(16, 44)], true, 10000));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Assigns the staff member, creating their account when it does not exist yet; a null city is the owner.</summary>
    public static async Task AssignAsync(NuqlaDbContext db, Guid actor, Guid? city)
    {
        var now = DateTimeOffset.UtcNow;
        if (await db.Set<UserAccount>().FindAsync(actor) is null)
            db.Add(new UserAccount(actor, "admin:" + actor.ToString("N")[..12], "control", now));
        var role = new StaffRoleRecord(Guid.NewGuid(), Random.Shared.Next(1000, int.MaxValue), "Promotions " + actor.ToString("N")[..6], "",
            false, ["eng-01.listPromotions", "eng-01.createPromotion", "eng-01.updatePromotion"]);
        db.AddRange(role, new StaffAssignment(actor, role.Id, city, actor.ToString("N")[..12] + "@example.test", null, now));
        await db.SaveChangesAsync();
    }

    /// <summary>Answers the city of known zones only, for stores that carry no geography tables.</summary>
    public static IServiceZoneCitySource Zones(params (Guid Zone, Guid City)[] zones) => new Fixed(zones);

    private sealed class Fixed((Guid Zone, Guid City)[] zones) : IServiceZoneCitySource
    {
        public Task<Guid?> CityOfAsync(Guid zoneId, CancellationToken ct) =>
            Task.FromResult(zones.Where(z => z.Zone == zoneId).Select(z => (Guid?)z.City).SingleOrDefault());
    }
}
