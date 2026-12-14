namespace Nuqla.Application.CaptainOnboarding;

/// <summary>Explicit owner-approved policy input. No default required kinds or
/// empty-set approval. Changing requirements requires a new policy revision.</summary>
public sealed class DocumentRequirements
{
    public DocumentRequirements(Guid id, long version, IEnumerable<string> captainKinds, IEnumerable<string> vehicleKinds)
    {
        if (id == Guid.Empty || version < 1) throw new ArgumentException("Versioned policy required.");
        Id = id; Version = version;
        CaptainKinds = Validate(captainKinds);
        VehicleKinds = Validate(vehicleKinds);
    }
    public Guid Id { get; }
    public long Version { get; }
    public IReadOnlyList<string> CaptainKinds { get; }
    public IReadOnlyList<string> VehicleKinds { get; }
    private static IReadOnlyList<string> Validate(IEnumerable<string> kinds)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        var values = kinds.Take(33).ToArray();
        if (values.Length is < 1 or > 32 || values.Any(k => string.IsNullOrWhiteSpace(k) ||
                k.Length > 128 || k != k.Trim() || k.Any(char.IsControl)) ||
            values.Distinct(StringComparer.Ordinal).Count() != values.Length)
            throw new ArgumentException("Explicit distinct document kinds required.");
        return Array.AsReadOnly(values);
    }
}
