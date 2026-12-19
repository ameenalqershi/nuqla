namespace Demo;

/// <summary>The time inside the demo. It stands still until the story moves it, and the workers of the API
/// wake only when they are rung, so a month passes in minutes and every record carries its own moment.</summary>
internal sealed class DemoClock(DateTimeOffset start) : TimeProvider
{
    private readonly Lock gate = new();
    private readonly List<Alarm> alarms = [];
    private DateTimeOffset now = start;

    public override DateTimeOffset GetUtcNow() { lock (gate) return now; }
    public override long GetTimestamp() => GetUtcNow().UtcTicks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Set(DateTimeOffset at) { lock (gate) if (at > now) now = at; }

    /// <summary>Wakes every worker due by now or within the minute, once, however much time has passed.</summary>
    public void Ring()
    {
        Alarm[] due;
        lock (gate)
        {
            due = alarms.Where(a => a.Due <= now.AddMinutes(1)).ToArray();
            foreach (var alarm in due) alarm.Due = alarm.Period is { } period ? now + period : null;
        }
        foreach (var alarm in due) alarm.Call();
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var alarm = new Alarm(this, callback, state);
        // A time limit protects real work from hanging; demo time must not run it out.
        if (state is CancellationTokenSource) return alarm;
        lock (gate) alarms.Add(alarm);
        alarm.Change(dueTime, period);
        return alarm;
    }

    private sealed class Alarm(DemoClock clock, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset? Due;
        public TimeSpan? Period;
        public void Call() => callback(state);
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (clock.gate)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.now + dueTime;
                Period = period == Timeout.InfiniteTimeSpan || period == TimeSpan.Zero ? null : period;
            }
            return true;
        }
        public void Dispose() { lock (clock.gate) clock.alarms.Remove(this); }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
