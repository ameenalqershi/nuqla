using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Geography;
using Nuqla.Domain.Geography;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Geography;

public sealed class ZoneRepository(NuqlaDbContext db) : IZoneRepository
{
    public async Task<IReadOnlyList<ServiceZone>> ListAsync(Guid? cityId, Guid? after, int take, CancellationToken ct)
    {
        var rows = await db.Set<ServiceZoneRow>().AsNoTracking()
            .Where(x => (cityId == null || x.CityId == cityId) && (after == null || x.Id.CompareTo(after.Value) > 0))
            .OrderBy(x => x.Id).Take(take).ToListAsync(ct);
        return rows.Select(x => x.ToDomain()).ToArray();
    }

    public async Task<ServiceZone?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await db.Set<ServiceZoneRow>().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row?.ToDomain();
    }

    public void Add(ServiceZone zone)
    {
        RequireTransaction();
        var row = new ServiceZoneRow { Id = zone.Id };
        row.Apply(zone);
        db.Add(row);
    }

    public void Replace(ServiceZone zone)
    {
        RequireTransaction();
        var row = db.Set<ServiceZoneRow>().Local.SingleOrDefault(x => x.Id == zone.Id)
            ?? throw new InvalidOperationException("Load the current zone in the transaction before updating.");
        if (zone.Version != checked(row.Version + 1))
            throw new DbUpdateConcurrencyException("Zone version changed.");
        row.Apply(zone);
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Zone writes require a transaction.");
    }
}

internal sealed class ServiceZoneRow
{
    public Guid Id { get; set; }
    public Guid CityId { get; set; }
    public string Name { get; set; } = "";
    public string PolygonJson { get; set; } = "[]";
    public bool Enabled { get; set; }
    public int PriceMultiplierBasisPoints { get; set; }
    public long Version { get; set; }

    public ServiceZone ToDomain()
    {
        var coordinates = JsonSerializer.Deserialize<double[][]>(PolygonJson)
            ?? throw new InvalidOperationException("Invalid persisted zone geometry.");
        return new(Id, CityId, Name, coordinates.Select(p => new GeoCoordinate(p[0], p[1])),
            Enabled, PriceMultiplierBasisPoints, Version);
    }

    public void Apply(ServiceZone zone)
    {
        CityId = zone.CityId;
        Name = zone.Name;
        PolygonJson = JsonSerializer.Serialize(zone.Polygon.Select(p => new[] { p.Latitude, p.Longitude }));
        Enabled = zone.Enabled;
        PriceMultiplierBasisPoints = zone.PriceMultiplierBasisPoints;
        Version = zone.Version;
    }
}
