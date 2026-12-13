// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record FinancialDashboard(
    [property: JsonPropertyName("revenue"), JsonRequired] Money Revenue,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("cash"), JsonRequired] Money Cash,
    [property: JsonPropertyName("electronic"), JsonRequired] Money Electronic,
    [property: JsonPropertyName("cashBasisPoints"), JsonRequired] int CashBasisPoints,
    [property: JsonPropertyName("electronicBasisPoints"), JsonRequired] int ElectronicBasisPoints,
    [property: JsonPropertyName("daily"), JsonRequired] IReadOnlyList<DailyEarnings> Daily,
    [property: JsonPropertyName("pendingSettlement"), JsonRequired] Money PendingSettlement,
    [property: JsonPropertyName("paidSettlement"), JsonRequired] Money PaidSettlement,
    [property: JsonPropertyName("reconciliationMismatchCount"), JsonRequired] int ReconciliationMismatchCount,
    [property: JsonPropertyName("failedPayments"), JsonRequired] int FailedPayments,
    [property: JsonPropertyName("pendingRefunds"), JsonRequired] int PendingRefunds);
