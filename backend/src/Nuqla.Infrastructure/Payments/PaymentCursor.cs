using Nuqla.Application.Common;
using Nuqla.Application.Payments;

namespace Nuqla.Infrastructure.Payments;

/// <summary>A page position: the time and identity of the last row shown.</summary>
internal static class PaymentCursor
{
    public static string Of(DateTimeOffset at, Guid id) => at.UtcTicks.ToString("x16") + id.ToString("N");
    public static (DateTimeOffset At, Guid Id)? Read(string? cursor, int limit)
    {
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        if (cursor is null) return null;
        if (cursor.Length == 48 && long.TryParse(cursor[..16], System.Globalization.NumberStyles.AllowHexSpecifier, null, out var ticks) &&
            ticks > 0 && ticks <= DateTimeOffset.MaxValue.UtcTicks && Guid.TryParseExact(cursor[16..], "N", out var id)) return (new(ticks, TimeSpan.Zero), id);
        throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
    }

    /// <summary>The providers stand in the fixed order of the server's settings; the cursor names the last one shown.</summary>
    public static (GatewayProvider[] Items, string? Next) Page(IReadOnlyList<GatewayProvider> providers, string? cursor, int limit)
    {
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        var rest = providers.AsEnumerable();
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var last) || providers.All(p => p.Id != last)) throw AppFault.Invalid("مؤشر الصفحة غير صحيح");
            rest = providers.SkipWhile(p => p.Id != last).Skip(1);
        }
        var items = rest.Take(limit).ToArray();
        return (items, items.Length > 0 && items[^1].Id != providers[^1].Id ? items[^1].Id.ToString("N") : null);
    }
}
