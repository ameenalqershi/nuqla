namespace Nuqla.Application.Common;

public sealed class AppFault(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    /// How long the caller should wait, when that is known.
    public int? RetryAfterSeconds { get; init; }
    public static AppFault Invalid(string message) => new(400, "validation_failed", message);
    public static AppFault Missing() => new(404, "not_found", "المورد غير موجود");
    public static AppFault Forbidden() => new(403, "forbidden", "ليست لديك صلاحية لهذا الإجراء");
    public static AppFault TooMany(string message, TimeSpan wait) =>
        new(429, "rate_limited", message) { RetryAfterSeconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) };
    /// One code a minute and five an hour: how long until the next, or null when one may be sent now.
    public static TimeSpan? CodeWait(IEnumerable<DateTimeOffset> sentWithinAnHour, DateTimeOffset now)
    {
        var sent = sentWithinAnHour.OrderDescending().ToArray();
        var next = sent.Length == 0 ? now : sent[0].AddSeconds(60);
        if (sent.Length >= 5 && sent[4].AddHours(1) is var freed && freed > next) next = freed;
        return next > now ? next - now : null;
    }
    public static AppFault Version() => new(412, "version_conflict", "تغيرت البيانات؛ حدّث الصفحة وأعد المحاولة");
}
