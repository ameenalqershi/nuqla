using Nuqla.Application.Administration;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;

namespace Nuqla.Application.Support;

/// <summary>Provides an explicitly configured reporting calendar and approved public
/// support contact. No fallback to a personal phone number or fabricated contact.</summary>
public sealed record SupportInformationOptions(string TimeZoneId, DayOfWeek WeekStartsOn,
    string? Phone, string? Uri);

public interface ISupportSummaryReader
{
    // Null means permission/account scope is denied, not a zero count.
    Task<int?> CountAssignedClosedAsync(AuthenticatedActor actor, DateTimeOffset from,
        DateTimeOffset through, CancellationToken ct);
}

public sealed class SupportInformationService(ISupportSummaryReader reader,
    SupportInformationOptions options, TimeProvider clock, IServiceSettings? settings = null)
{
    public async Task<SupportSummary> SummaryAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role != "control" ||
            !actor.Permissions.Contains("eng-02.getSupportSummary", StringComparer.Ordinal))
            throw AppFault.Forbidden();
        if (!Enum.IsDefined(options.WeekStartsOn)) throw new InvalidOperationException("Reporting week is not configured.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId);
        var now = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var days = ((int)local.DayOfWeek - (int)options.WeekStartsOn + 7) % 7;
        var start = DateTime.SpecifyKind(local.Date.AddDays(-days), DateTimeKind.Unspecified);
        var from = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(start, zone), TimeSpan.Zero);
        var count = await reader.CountAssignedClosedAsync(actor, from, now, ct);
        if (count is null) throw AppFault.Forbidden();
        return new SupportSummary(count.Value);
    }

    public async Task<SupportContact> ContactAsync(AuthenticatedActor actor, CancellationToken ct)
    {
        if (actor.Id == Guid.Empty || actor.Role is not ("rider" or "captain"))
            throw AppFault.Forbidden();
        var phone = await settings.PhoneAsync(options.Phone, ct);
        var uri = options.Uri;
        if (phone is not null && (phone.Length is < 8 or > 16 || phone[0] != '+' ||
            phone.Skip(1).Any(c => c is < '0' or > '9')))
            throw new InvalidOperationException("Invalid configured support phone.");
        if (uri is not null && (!System.Uri.TryCreate(uri, UriKind.Absolute, out var parsed) ||
            parsed.Scheme != "https" || string.IsNullOrEmpty(parsed.Host) || !string.IsNullOrEmpty(parsed.UserInfo)))
            throw new InvalidOperationException("Invalid configured support URI.");
        if (phone is null && uri is null) throw AppFault.Missing();
        return new SupportContact(phone, uri);
    }
}
