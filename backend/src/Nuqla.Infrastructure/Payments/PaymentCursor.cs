using Nuqla.Application.Common;
using Nuqla.Application.Payments;

namespace Nuqla.Infrastructure.Payments;

/// <summary>A page position: the time and identity of the last row shown. Whoever reads it must find that row
/// among the rows the actor may see, with that time; anything else is not a position this server gave.
/// A list that puts waiting work first also keeps the group the row stood in. Someone may decide the row
/// before the next page is read, and the rows still waiting must follow it all the same.</summary>
internal static class PaymentCursor
{
    public static string Of(DateTimeOffset at, Guid id) => at.UtcTicks.ToString("x16") + id.ToString("N");
    public static (DateTimeOffset At, Guid Id)? Read(string? cursor, int limit)
    {
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        if (cursor is null) return null;
        if (cursor.Length == 48 && long.TryParse(cursor[..16], System.Globalization.NumberStyles.AllowHexSpecifier, null, out var ticks) &&
            ticks > 0 && ticks <= DateTimeOffset.MaxValue.UtcTicks && Guid.TryParseExact(cursor[16..], "N", out var id)) return (new(ticks, TimeSpan.Zero), id);
        throw Invalid();
    }

    /// <summary>The groups of a list that shows undecided rows first.</summary>
    public const int Waiting = 0, Decided = 1;
    public static string Of(int group, DateTimeOffset at, Guid id) => Of(at, id) + (char)('0' + group);
    public static (int Group, DateTimeOffset At, Guid Id)? ReadGrouped(string? cursor, int limit)
    {
        if (cursor is null) { Read(null, limit); return null; }
        if (cursor.Length != 49 || cursor[^1] is not (>= '0' and <= '9')) throw Invalid();
        var (at, id) = Read(cursor[..48], limit)!.Value;
        return (cursor[^1] - '0', at, id);
    }
    /// <summary>What was decided never waits again, so a row that waits now also waited when it was shown.</summary>
    public static void RequireGroup(int group, bool? waitsNow)
    { if (waitsNow is not { } waits || group is not (Waiting or Decided) || waits && group != Waiting) throw Invalid(); }
    public static AppFault Invalid() => AppFault.Invalid("مؤشر الصفحة غير صحيح");

    /// <summary>The providers stand in the fixed order of the server's settings; the cursor names the last one shown.</summary>
    public static (GatewayProvider[] Items, string? Next) Page(IReadOnlyList<GatewayProvider> providers, string? cursor, int limit)
    {
        if (limit is < 1 or > 100) throw AppFault.Invalid("حجم الصفحة غير صحيح");
        var rest = providers.AsEnumerable();
        if (cursor is not null)
        {
            if (!Guid.TryParseExact(cursor, "N", out var last) || providers.All(p => p.Id != last)) throw Invalid();
            rest = providers.SkipWhile(p => p.Id != last).Skip(1);
        }
        var items = rest.Take(limit).ToArray();
        return (items, items.Length > 0 && items[^1].Id != providers[^1].Id ? items[^1].Id.ToString("N") : null);
    }
}
