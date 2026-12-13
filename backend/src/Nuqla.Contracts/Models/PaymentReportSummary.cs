// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PaymentReportSummary(
    [property: JsonPropertyName("successBasisPoints"), JsonRequired] int SuccessBasisPoints,
    [property: JsonPropertyName("pendingCount"), JsonRequired] int PendingCount,
    [property: JsonPropertyName("failedCount"), JsonRequired] int FailedCount,
    [property: JsonPropertyName("refunds"), JsonRequired] Money Refunds,
    [property: JsonPropertyName("reconciliationMismatchCount"), JsonRequired] int ReconciliationMismatchCount);
