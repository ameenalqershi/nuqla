using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Places;
namespace Nuqla.Application.Places;

public sealed class PlaceService(IPlaceRepository repository, IUnitOfWork work, IIdempotentCommand commands)
{
    public async Task<SavedPlacePage> ListAsync(Guid actor, string? cursor, int limit, CancellationToken ct)
    {
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        Guid? after = null;
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var id)) throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            after = id;
        }
        var items = await repository.ListAsync(actor, after, limit + 1, ct);
        return new SavedPlacePage(items.Take(limit).Select(Map).ToArray(), items.Count > limit ? items[limit - 1].Id.ToString("N") : null);
    }
    public Task<SavedPlace> SaveAsync(Guid actor, SavePlace request, string key, CancellationToken ct) =>
        commands.ExecuteAsync(actor, "savePlace", key, request, "places:" + actor, async () =>
        {
            if (await repository.CountAsync(actor, ct) >= 50) throw new AppFault(409, "places_limit", "وصلت إلى الحد الأقصى للأماكن المحفوظة");
            var address = request.Address;
            var place = new SavedLocation(actor, request.Label, request.Kind, address.Id, address.Label,
                address.FormattedAddress, address.Point.Latitude, address.Point.Longitude);
            repository.Add(place);
            return Map(place);
        }, ct);
    public async Task<SavedPlace> UpdateAsync(Guid actor, Guid id, SavePlace request, long version, CancellationToken ct)
    {
        await using var tx = await work.BeginAsync("places:" + actor, ct);
        var place = await Owned(actor, id, version, ct);
        var address = request.Address;
        place.Update(request.Label, request.Kind, address.Id, address.Label, address.FormattedAddress,
            address.Point.Latitude, address.Point.Longitude);
        await tx.CommitAsync(ct);
        return Map(place);
    }
    public async Task DeleteAsync(Guid actor, Guid id, long version, CancellationToken ct)
    {
        await using var tx = await work.BeginAsync("places:" + actor, ct);
        repository.Remove(await Owned(actor, id, version, ct));
        await tx.CommitAsync(ct);
    }
    private async Task<SavedLocation> Owned(Guid actor, Guid id, long version, CancellationToken ct)
    {
        var place = await repository.GetAsync(actor, id, ct) ?? throw AppFault.Missing();
        if (place.Version != version) throw AppFault.Version();
        return place;
    }
    private static SavedPlace Map(SavedLocation p) => new(p.Id, p.Kind, p.Label,
        new Address(p.AddressId, p.AddressLabel, p.FormattedAddress, new GeoPoint(p.Latitude, p.Longitude)), p.Version);
}
