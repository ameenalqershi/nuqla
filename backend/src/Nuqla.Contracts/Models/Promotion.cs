// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Promotion(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("title"), JsonRequired] string Title,
    [property: JsonPropertyName("validFrom"), JsonRequired] DateTimeOffset ValidFrom,
    [property: JsonPropertyName("validTo"), JsonRequired] DateTimeOffset ValidTo,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("discountKind"), JsonRequired] string DiscountKind,
    [property: JsonPropertyName("eligibility"), JsonRequired] string Eligibility,
    [property: JsonPropertyName("discountBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DiscountBasisPoints = null,
    [property: JsonPropertyName("discountAmount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? DiscountAmount = null,
    [property: JsonPropertyName("maximumDiscount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? MaximumDiscount = null,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null);
