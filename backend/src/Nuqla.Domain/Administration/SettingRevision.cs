using Nuqla.Domain.Common;

namespace Nuqla.Domain.Administration;

/// <summary>One value a setting has had. Rows are only added, so a rule that began in the past,
/// such as a weekly goal, can still be read as it was. The deployment's own value counts as version 1.</summary>
public sealed class SettingRevision
{
    private SettingRevision() { }
    public SettingRevision(string key, long version, string value, Guid actor, DateTimeOffset now)
    {
        if (key.Length is 0 or > 64 || version < 2 || value.Length > 2000 || !StoredText.Fits(value) || actor == Guid.Empty) throw new ArgumentException("Complete setting required.");
        Key = key; Version = version; Value = value; ChangedBy = actor; ChangedAt = now;
    }
    public string Key { get; private set; } = "";
    public long Version { get; private set; }
    public string Value { get; private set; } = "";
    public Guid ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
}
