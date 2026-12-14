namespace Nuqla.Domain.Reporting;

/// <summary>A report interval is half-open [From, To), expressed in UTC.</summary>
public sealed record ReportSelection
{
    public ReportSelection(string kind, DateTimeOffset from, DateTimeOffset to,
        Guid? zoneId = null, Guid? cityId = null, Guid? categoryId = null,
        Guid? paymentMethodId = null, string? status = null)
    {
        if (kind is not ("trips" or "revenue" or "captains" or "riders" or "payments" or "audit"))
            throw new ArgumentException("Unsupported report kind.", nameof(kind));
        if (from >= to) throw new ArgumentException("Report interval must be nonempty.", nameof(to));
        if (zoneId == Guid.Empty || cityId == Guid.Empty || categoryId == Guid.Empty || paymentMethodId == Guid.Empty)
            throw new ArgumentException("Filter identifiers must not be empty.");
        if (status is not null && (string.IsNullOrWhiteSpace(status) || status.Any(char.IsControl)))
            throw new ArgumentException("Invalid status filter.", nameof(status));
        Kind = kind;
        From = from.ToUniversalTime();
        To = to.ToUniversalTime();
        ZoneId = zoneId;
        CityId = cityId;
        CategoryId = categoryId;
        PaymentMethodId = paymentMethodId;
        Status = status;
    }

    public string Kind { get; }
    public DateTimeOffset From { get; }
    public DateTimeOffset To { get; }
    public Guid? ZoneId { get; }
    public Guid? CityId { get; }
    public Guid? CategoryId { get; }
    public Guid? PaymentMethodId { get; }
    public string? Status { get; }

    public bool Includes(DateTimeOffset timestamp) => timestamp >= From && timestamp < To;
}
