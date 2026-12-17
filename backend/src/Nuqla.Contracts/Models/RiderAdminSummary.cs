// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record RiderAdminSummary(
    [property: JsonPropertyName("profile"), JsonRequired] Profile Profile,
    [property: JsonPropertyName("tripCount"), JsonRequired] int TripCount,
    [property: JsonPropertyName("cancelledTripCount"), JsonRequired] int CancelledTripCount,
    [property: JsonPropertyName("openTicketCount"), JsonRequired] int OpenTicketCount,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("wallet"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Wallet? Wallet = null,
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Rating = null);
