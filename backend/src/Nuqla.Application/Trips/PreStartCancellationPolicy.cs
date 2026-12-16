namespace Nuqla.Application.Trips;

/// <summary>Explicitly approved bounded zero-fee pre-start policy. Paid
/// cancellation and no-show require separate settlement/proof authority.
/// No default policy or reason catalog is installed.</summary>
public sealed class PreStartCancellationPolicy
{
    public Guid Id { get; }
    public long Version { get; }
    public TimeSpan QuoteLifetime { get; }
    public TimeSpan PresenceLimit { get; }
    public IReadOnlyList<string> Reasons { get; }

    public PreStartCancellationPolicy(Guid id,long version,TimeSpan quoteLifetime,TimeSpan presenceLimit,
        IEnumerable<string> reasons)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        var values=reasons.Take(33).ToArray();
        if(id==Guid.Empty || version<1 || quoteLifetime<TimeSpan.FromSeconds(1) ||
            quoteLifetime>TimeSpan.FromMinutes(15) || presenceLimit<=TimeSpan.Zero ||
            presenceLimit>TimeSpan.FromHours(1) || values.Length is <1 or >32 ||
            values.Any(x=>string.IsNullOrWhiteSpace(x)||x.Length>128||x.Any(char.IsControl)||x!=x.Trim()) ||
            values.Distinct(StringComparer.Ordinal).Count()!=values.Length)
            throw new ArgumentException("Explicit versioned pre-start cancellation policy required.");
        Id=id;Version=version;QuoteLifetime=quoteLifetime;PresenceLimit=presenceLimit;
        Reasons=Array.AsReadOnly(values);
    }
}
