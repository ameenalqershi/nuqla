using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Geography;

namespace Nuqla.Application.Geography;

public sealed class ZoneService(IZoneRepository repository, IUnitOfWork work, IIdempotentCommand commands)
{
    public async Task<ZonePage> ListAsync(AuthenticatedActor actor, Guid? cityId, string? cursor, int limit, CancellationToken ct)
    {
        Require(actor, "map-01.listZones");
        if (limit is < 1 or > 100 || cityId == Guid.Empty) throw AppFault.Invalid("مرشحات المناطق غير صحيحة");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id) || id == Guid.Empty)
                throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = id;
        }
        var items = await repository.ListAsync(cityId, after, limit + 1, ct);
        return new(items.Take(limit).Select(Map).ToArray(), items.Count > limit ? items[limit - 1].Id.ToString("N") : null);
    }

    public Task<Zone> CreateAsync(AuthenticatedActor actor, ZoneInput request, string key, CancellationToken ct)
    {
        Require(actor, "map-01.createZone");
        var zone = Build(Guid.NewGuid(), request, 1);
        return commands.ExecuteAsync(actor.Id, "createZone", key, request, ZoneCatalogTransaction.LockKey, () =>
        {
            repository.Add(zone);
            return Task.FromResult(Map(zone));
        }, ct);
    }

    public async Task<Zone> UpdateAsync(AuthenticatedActor actor, Guid id, ZoneInput request, long version, CancellationToken ct)
    {
        Require(actor, "map-01.updateZone");
        if (id == Guid.Empty || version < 1) throw AppFault.Invalid("معرف المنطقة أو الإصدار غير صحيح");
        await using var transaction = await work.BeginAsync(ZoneCatalogTransaction.LockKey, ct);
        var old = await repository.GetAsync(id, ct) ?? throw AppFault.Missing();
        if (old.Version != version) throw AppFault.Version();
        var zone = Build(old.Id, request, checked(old.Version + 1));
        repository.Replace(zone);
        await transaction.CommitAsync(ct);
        return Map(zone);
    }

    private static ServiceZone Build(Guid id, ZoneInput request, long version)
    {
        if (request.Polygon is null || request.Polygon.Any(p => p is null))
            throw AppFault.Invalid("حدود المنطقة مطلوبة");
        try
        {
            return new(id, request.CityId, request.Name,
                request.Polygon.Select(p => new GeoCoordinate(p.Latitude, p.Longitude)),
                request.Enabled, request.PriceMultiplierBasisPoints, version);
        }
        catch (ArgumentException) { throw AppFault.Invalid("بيانات منطقة الخدمة غير صحيحة"); }
    }

    private static void Require(AuthenticatedActor actor, string permission)
    {
        if (actor.Id == Guid.Empty || actor.Role != "control" || !actor.Permissions.Contains(permission, StringComparer.Ordinal))
            throw AppFault.Forbidden();
    }

    private static Zone Map(ServiceZone zone) => new(zone.Id, zone.Name,
        zone.Polygon.Select(p => new GeoPoint(p.Latitude, p.Longitude)).ToArray(),
        zone.Enabled, zone.Version, zone.CityId, zone.PriceMultiplierBasisPoints);
}
