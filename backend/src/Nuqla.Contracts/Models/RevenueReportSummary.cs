// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record RevenueReportSummary(
    [property: JsonPropertyName("grossRevenue"), JsonRequired] Money GrossRevenue,
    [property: JsonPropertyName("commission"), JsonRequired] Money Commission,
    [property: JsonPropertyName("captainPayable"), JsonRequired] Money CaptainPayable,
    [property: JsonPropertyName("electronicBasisPoints"), JsonRequired] int ElectronicBasisPoints,
    [property: JsonPropertyName("cashBasisPoints"), JsonRequired] int CashBasisPoints,
    [property: JsonPropertyName("refunds"), JsonRequired] Money Refunds);
