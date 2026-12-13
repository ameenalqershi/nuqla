// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Settlement(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("captainId"), JsonRequired] Guid CaptainId,
    [property: JsonPropertyName("gross"), JsonRequired] Money Gross,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("net"), JsonRequired] Money Net,
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("cashCollected"), JsonRequired] Money CashCollected,
    [property: JsonPropertyName("periodFrom"), JsonRequired] DateTimeOffset PeriodFrom,
    [property: JsonPropertyName("periodTo"), JsonRequired] DateTimeOffset PeriodTo,
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber);
