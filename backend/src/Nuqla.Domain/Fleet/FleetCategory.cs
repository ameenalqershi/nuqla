namespace Nuqla.Domain.Fleet;

public sealed class FleetCategory
{
    private FleetCategory() { }
    public FleetCategory(Guid id, string name, int seats, bool enabled, string? requirements)
    {
        if (id == Guid.Empty) throw new ArgumentException("Category identity required.", nameof(id));
        Id = id;
        Set(name, seats, enabled, requirements);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public int Seats { get; private set; }
    public bool Enabled { get; private set; }
    public string? Requirements { get; private set; }
    public long Version { get; private set; } = 1;

    public void Update(long expectedVersion, string name, int seats, bool enabled, string? requirements)
    {
        if (expectedVersion != Version) throw new InvalidOperationException("Stale category version.");
        var next = checked(Version + 1);
        Set(name, seats, enabled, requirements);
        Version = next;
    }

    public bool Allows(int seats) => Enabled && seats >= Seats;

    private void Set(string name, int seats, bool enabled, string? requirements)
    {
        var normalized = FleetText.Required(name, nameof(name), 120);
        if (seats <= 0) throw new ArgumentOutOfRangeException(nameof(seats));
        var details = FleetText.Optional(requirements, nameof(requirements), 2000);
        Name = normalized; Seats = seats; Enabled = enabled; Requirements = details;
    }
}

internal static class FleetText
{
    internal static string Required(string value, string field, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Required text.", field);
        var normalized = value.Trim();
        if (normalized.Length > max || normalized.Any(char.IsControl))
            throw new ArgumentException("Invalid text.", field);
        return normalized;
    }

    internal static string? Optional(string? value, string field, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(value, field, max);
}
