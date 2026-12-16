using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Nuqla.Application.Fleet;
using Nuqla.Application.Geography;
using Nuqla.Application.Pricing;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.Fleet;
using Nuqla.Domain.Geography;
using Nuqla.Domain.Pricing;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Pricing;

namespace Nuqla.Infrastructure.Catalog;

/// <summary>What the owner offers: vehicle categories, service zones and prices.
/// Amounts are whole or decimal riyals, polygons are [latitude, longitude] pairs.</summary>
public sealed record CatalogFile(bool Approved, IReadOnlyList<CatalogCategory> Categories,
    IReadOnlyList<CatalogZone> Zones, IReadOnlyList<CatalogTariff> Tariffs)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true, ReadCommentHandling = JsonCommentHandling.Skip,
    };
    public static CatalogFile Parse(string json)
    {
        try { return JsonSerializer.Deserialize<CatalogFile>(json, Options) ?? throw new InvalidOperationException("Catalog file is empty."); }
        catch (JsonException e) { throw new InvalidOperationException("Catalog file is not valid: " + e.Message, e); }
    }
}
public sealed record CatalogCategory(Guid Id, string Name, int Seats, bool Enabled, string? Requirements = null);
public sealed record CatalogZone(Guid Id, Guid CityId, string Name, bool Enabled, IReadOnlyList<double[]> Polygon);
public sealed record CatalogTariff(Guid Id, Guid ZoneId, Guid CategoryId, bool Enabled, decimal BaseFare, decimal PerKilometer,
    decimal PerMinute, decimal MinimumFare, decimal WaitingPerMinute, decimal PeakMultiplier, decimal CommissionPercent);

/// <summary>Applies the catalog file from the server console in one transaction.
/// Unchanged rows are left alone, a changed price becomes a new revision, and
/// nothing is ever deleted: disable a row to withdraw it.</summary>
public static class CatalogProvisioning
{
    public static async Task<IReadOnlyList<string>> ApplyAsync(NuqlaDbContext db, CatalogFile file,
        IReadOnlyCollection<Guid> cities, DateTimeOffset now, CancellationToken ct)
    {
        if (!file.Approved) throw new InvalidOperationException("Review the catalog, then set \"approved\": true.");
        Distinct(file.Categories.Select(c => c.Id), "category"); Distinct(file.Zones.Select(z => z.Id), "zone");
        Distinct(file.Tariffs.Select(t => t.Id), "tariff");
        Distinct(file.Tariffs.Select(t => (t.ZoneId, t.CategoryId)), "zone and category price");
        // Construct everything first, so an invalid file never reaches the database.
        var categories = file.Categories.Select(c => Build("category " + c.Name, () => new FleetCategory(c.Id, c.Name, c.Seats, c.Enabled, c.Requirements))).ToArray();
        var zones = file.Zones.Select(z => Build("zone " + z.Name, () => new ServiceZone(z.Id, z.CityId, z.Name, z.Polygon.Select(Point), z.Enabled, 10_000))).ToArray();
        var tariffs = file.Tariffs.Select(t => Build("tariff " + t.Id, () => Tariff(t, 1, now))).ToArray();
        if (zones.FirstOrDefault(z => !cities.Contains(z.CityId)) is { } lost)
            throw new InvalidOperationException($"Zone {lost.Name} names a city that is not in CashCycle__Cities.");
        foreach (var t in tariffs)
            if (categories.All(c => c.Id != t.CategoryId) || zones.All(z => z.Id != t.ZoneId))
                throw new InvalidOperationException($"Tariff {t.Id} names a category or zone that is not in the file.");

        var changes = new List<string>();
        void Changed(string kind, Guid id, string? before, string after)
        {
            changes.Add($"{kind}: {after}");
            db.Add(new AuditEntry(AuditEntry.Console, kind + (before is null ? ".create" : ".update"), kind, id, before, after, now));
        }
        await using var tx = await new EfUnitOfWork(db).BeginAsync(FleetTransaction.LockKey, ct);
        foreach (var key in new[] { ZoneCatalogTransaction.LockKey, PricingService.TariffLock })
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);

        foreach (var next in categories)
        {
            var row = await db.Set<FleetCategory>().SingleOrDefaultAsync(c => c.Id == next.Id, ct);
            var before = row is null ? null : Describe(row);
            if (before == Describe(next)) continue;
            if (row is null) db.Add(next); else row.Update(row.Version, next.Name, next.Seats, next.Enabled, next.Requirements);
            Changed("category", next.Id, before, Describe(next));
        }
        var repository = new ZoneRepository(db);
        foreach (var next in zones)
        {
            var row = await repository.GetAsync(next.Id, ct);
            if (row is not null && Describe(row) == Describe(next) && row.CityId == next.CityId &&
                row.PriceMultiplierBasisPoints == next.PriceMultiplierBasisPoints && row.Polygon.SequenceEqual(next.Polygon)) continue;
            if (row is null) repository.Add(next);
            else repository.Replace(row.Revise(next.CityId, next.Name, next.Polygon, next.Enabled, next.PriceMultiplierBasisPoints));
            Changed("zone", next.Id, row is null ? null : Describe(row), Describe(next));
        }
        await db.SaveChangesAsync(ct);
        var live = (await repository.ListAsync(null, null, 10_000, ct)).Where(z => z.Enabled).ToArray();
        foreach (var a in live)
            foreach (var b in live)
                if (a.Id != b.Id && a.Polygon.Any(b.Contains))
                    throw new InvalidOperationException($"Zones {a.Name} and {b.Name} overlap, so a pickup there has no single price.");
        foreach (var source in file.Tariffs)
        {
            var revisions = db.Set<FareTariff>().AsNoTracking();
            var row = await revisions.Where(t => t.Id == source.Id).OrderByDescending(t => t.Version).FirstOrDefaultAsync(ct);
            if (row is not null && (row.ZoneId != source.ZoneId || row.CategoryId != source.CategoryId))
                throw new InvalidOperationException($"Tariff {source.Id} already prices another zone or category. Use a new id.");
            if (await revisions.AnyAsync(t => t.Id != source.Id && t.ZoneId == source.ZoneId && t.CategoryId == source.CategoryId, ct))
                throw new InvalidOperationException($"Tariff {source.Id} competes with an existing price for the same zone and category.");
            var next = Tariff(source, checked((row?.Version ?? 0) + 1), now);
            var name = categories.Single(c => c.Id == source.CategoryId).Name + " / " + zones.Single(z => z.Id == source.ZoneId).Name;
            var before = row is null ? null : Describe(name, row);
            if (before == Describe(name, next)) continue;
            db.Add(next);
            Changed("tariff", next.Id, before, Describe(name, next));
        }
        await tx.CommitAsync(ct);
        return changes;
    }

    private static FareTariff Tariff(CatalogTariff t, long version, DateTimeOffset now) => new(t.Id, t.ZoneId, t.CategoryId, version,
        Scaled(t.BaseFare, 100), Scaled(t.PerKilometer, 100), Scaled(t.PerMinute, 100), Scaled(t.MinimumFare, 100), Scaled(t.WaitingPerMinute, 100),
        checked((int)Scaled(t.PeakMultiplier, 10_000)), checked((int)Scaled(t.CommissionPercent, 100)), now, t.Enabled);
    private static long Scaled(decimal value, int scale)
    {
        var exact = value * scale;
        // A million riyals per unit is far above any real fare; it catches a misplaced zero.
        return exact == decimal.Truncate(exact) && exact is >= 0 and <= 100_000_000 ? (long)exact
            : throw new ArgumentException($"{value} is out of range or has too many decimals.");
    }
    private static GeoCoordinate Point(double[] p) => p.Length == 2 ? new(p[0], p[1]) : throw new ArgumentException("Each point is [latitude, longitude].");
    private static T Build<T>(string what, Func<T> build)
    {
        try { return build(); }
        catch (Exception e) when (e is ArgumentException or OverflowException) { throw new InvalidOperationException($"Invalid {what}: {e.Message}", e); }
    }
    private static void Distinct<T>(IEnumerable<T> keys, string what)
    {
        var all = keys.ToArray();
        if (all.Length is 0 or > 1000 || all.Distinct().Count() != all.Length) throw new InvalidOperationException($"The catalog needs at least one {what}, without repeats.");
    }
    private static string State(bool enabled) => enabled ? "مفعّل" : "موقوف";
    private static string Describe(FleetCategory c) => $"{c.Name} • {c.Seats} مقاعد • {State(c.Enabled)}" + (c.Requirements is null ? "" : " • " + c.Requirements);
    private static string Describe(ServiceZone z) => $"{z.Name} • {State(z.Enabled)} • {z.Polygon.Count} نقاط";
    private static string Describe(string name, FareTariff t) => FormattableString.Invariant(
        $"{name} • بداية {t.BaseFare / 100m:0.##} • كم {t.PerKilometer / 100m:0.##} • دقيقة {t.PerMinute / 100m:0.##} • حد أدنى {t.MinimumFare / 100m:0.##} • انتظار {t.WaitingPerMinute / 100m:0.##} • ذروة {t.PeakMultiplierBasisPoints / 10000m:0.####} • عمولة {t.CommissionBasisPoints / 100m:0.##}% • {State(t.Enabled)}");
}
