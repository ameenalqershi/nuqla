namespace Nuqla.Domain.Pricing;

/// <summary>PostgreSQL timestamps retain microseconds, not .NET's 100 ns ticks.
/// Truncate rather than extend a validity deadline beyond the original instant.</summary>
internal static class FareTimestamp
{
    internal static DateTimeOffset Persisted(DateTimeOffset value) =>
        new(value.UtcTicks - value.UtcTicks % 10, TimeSpan.Zero);
}
