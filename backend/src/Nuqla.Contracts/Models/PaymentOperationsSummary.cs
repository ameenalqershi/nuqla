// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentOperationsSummary(
    [property: JsonPropertyName("providers"), JsonRequired] IReadOnlyList<ProviderPaymentSummary> Providers,
    [property: JsonPropertyName("failedCount"), JsonRequired] int FailedCount,
    [property: JsonPropertyName("refundCount"), JsonRequired] int RefundCount);
