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
    [property: JsonPropertyName("referenceNumber"), JsonRequired] string ReferenceNumber,
    [property: JsonPropertyName("captainName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CaptainName = null,
    [property: JsonPropertyName("collectionMethod"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CollectionMethod = null,
    [property: JsonPropertyName("externalReference"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExternalReference = null,
    [property: JsonPropertyName("paidAt"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? PaidAt = null,
    [property: JsonPropertyName("pendingApproval"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Approval? PendingApproval = null,
    [property: JsonPropertyName("collectionChannels"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CollectionChannel>? CollectionChannels = null,
    [property: JsonPropertyName("discount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Discount = null,
    [property: JsonPropertyName("bonus"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Bonus = null,
    [property: JsonPropertyName("due"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Due = null,
    [property: JsonPropertyName("dueTo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DueTo = null);
