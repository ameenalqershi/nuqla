// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Trip(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("riderId"), JsonRequired] Guid RiderId,
    [property: JsonPropertyName("rider"), JsonRequired] TripParty Rider,
    [property: JsonPropertyName("paymentMethod"), JsonRequired] PaymentMethod PaymentMethod,
    [property: JsonPropertyName("timeline"), JsonRequired] IReadOnlyList<TripStatusEvent> Timeline,
    [property: JsonPropertyName("bookedAt"), JsonRequired] DateTimeOffset BookedAt,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("pickup"), JsonRequired] Address Pickup,
    [property: JsonPropertyName("destination"), JsonRequired] Address Destination,
    [property: JsonPropertyName("quote"), JsonRequired] FareQuote Quote,
    [property: JsonPropertyName("paymentStatus"), JsonRequired] string PaymentStatus,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("updatedAt"), JsonRequired] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("captainId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CaptainId = null,
    [property: JsonPropertyName("captain"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TripParty? Captain = null,
    [property: JsonPropertyName("vehicle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TripVehicle? Vehicle = null,
    [property: JsonPropertyName("pickupEtaSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PickupEtaSeconds = null,
    [property: JsonPropertyName("dropoffEtaSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DropoffEtaSeconds = null,
    [property: JsonPropertyName("completedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CompletedAt = null,
    [property: JsonPropertyName("finalFare"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? FinalFare = null,
    [property: JsonPropertyName("actualDistanceMeters"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ActualDistanceMeters = null,
    [property: JsonPropertyName("actualDurationSeconds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ActualDurationSeconds = null,
    [property: JsonPropertyName("arrivedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ArrivedAt = null,
    [property: JsonPropertyName("startedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? StartedAt = null,
    [property: JsonPropertyName("waitStartedAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? WaitStartedAt = null,
    [property: JsonPropertyName("cancellationReasonCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CancellationReasonCode = null,
    [property: JsonPropertyName("pickupDistanceMeters"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PickupDistanceMeters = null,
    [property: JsonPropertyName("remainingDistanceMeters"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? RemainingDistanceMeters = null,
    [property: JsonPropertyName("discount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Discount = null,
    [property: JsonPropertyName("fareBasis"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FareBasis = null);
