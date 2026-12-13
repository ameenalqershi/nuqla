// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripReceipt(
    [property: JsonPropertyName("tripId"), JsonRequired] Guid TripId,
    [property: JsonPropertyName("receiptNumber"), JsonRequired] string ReceiptNumber,
    [property: JsonPropertyName("fare"), JsonRequired] Money Fare,
    [property: JsonPropertyName("waitingFee"), JsonRequired] Money WaitingFee,
    [property: JsonPropertyName("tip"), JsonRequired] Money Tip,
    [property: JsonPropertyName("discount"), JsonRequired] Money Discount,
    [property: JsonPropertyName("paid"), JsonRequired] Money Paid,
    [property: JsonPropertyName("paymentMethod"), JsonRequired] PaymentMethod PaymentMethod,
    [property: JsonPropertyName("issuedAt"), JsonRequired] DateTimeOffset IssuedAt);
