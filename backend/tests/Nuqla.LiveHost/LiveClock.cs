/// <summary>
/// The server's clock in the live tests: the real time plus whatever the tests have moved it forward,
/// so five minutes or a week pass at once instead of being waited out. It only moves forward, and
/// every part of the server reads it, so nothing it writes is ever dated after its own "now".
/// Timers and elapsed time stay real: only the date the server sees moves.
/// </summary>
public sealed class LiveClock : TimeProvider
{
    private long ahead;

    public TimeSpan Ahead => TimeSpan.FromTicks(Interlocked.Read(ref ahead));

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Ahead;

    public override TimeZoneInfo LocalTimeZone => System.LocalTimeZone;

    public void Advance(TimeSpan by)
    {
        if (by <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(by), "The clock only moves forward.");
        Interlocked.Add(ref ahead, by.Ticks);
    }
}
