// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ReportFilter(
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To,
    [property: JsonPropertyName("cityId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId = null,
    [property: JsonPropertyName("categoryId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CategoryId = null,
    [property: JsonPropertyName("paymentMethodId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PaymentMethodId = null,
    [property: JsonPropertyName("status"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status = null);
