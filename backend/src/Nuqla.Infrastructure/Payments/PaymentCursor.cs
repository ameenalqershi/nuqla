using Nuqla.Application.Common;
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
}
