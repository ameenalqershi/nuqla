using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Administration;
using Nuqla.Domain.Administration;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Infrastructure.Administration;

/// <summary>The values staff changed, for policies that are built with each request. This server sees its own
/// change at once; another server sees it within the age below.</summary>
public sealed class LiveSettings(Func<Dictionary<string, (string Value, long Version)>> read)
{
    private const long MaximumAgeMilliseconds = 5_000;
    // Above any version a deployment uses, so a changed rule never shares a version with an earlier one.
    private const long ChangedVersions = 1_000_000;
    private readonly Lock _gate = new();
    private Dictionary<string, (string Value, long Version)>? _values;
    private long _readAt;

    public string? Text(string key) => Values().TryGetValue(key, out var row) ? row.Value : null;
    public long Number(string key, long configured) => OperatingValues.Number(Text(key)) ?? configured;
    public int Whole(string key, int configured) => (int)Number(key, configured);
    public TimeSpan Seconds(string key, TimeSpan configured) => OperatingValues.Number(Text(key)) is { } seconds ? TimeSpan.FromSeconds(seconds) : configured;
    public long Version(string key, long configured) => Values().TryGetValue(key, out var row) ? ChangedVersions + row.Version : configured;
    public void Forget() { lock (_gate) _values = null; }

    private Dictionary<string, (string Value, long Version)> Values()
    {
        lock (_gate)
        {
            if (_values is { } known && Environment.TickCount64 - _readAt < MaximumAgeMilliseconds) return known;
            _values = read();
            _readAt = Environment.TickCount64;
            return _values;
        }
    }

    /// <summary>A failed read fails the request. Falling back would quietly apply a rule staff replaced.</summary>
    public static LiveSettings Stored(IServiceScopeFactory scopes) => new(() =>
    {
        using var scope = scopes.CreateScope();
        var rows = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Set<SettingRevision>().AsNoTracking();
        return rows.Where(r => !rows.Any(x => x.Key == r.Key && x.Version > r.Version)).Select(r => new { r.Key, r.Value, r.Version })
            .ToDictionary(r => r.Key, r => (r.Value, r.Version), StringComparer.Ordinal);
    });
}
