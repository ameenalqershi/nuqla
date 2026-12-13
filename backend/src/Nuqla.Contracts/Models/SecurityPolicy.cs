// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SecurityPolicy(
    [property: JsonPropertyName("staffMfaRequired"), JsonRequired] bool StaffMfaRequired,
    [property: JsonPropertyName("sessionMinutes"), JsonRequired] int SessionMinutes,
    [property: JsonPropertyName("maxLoginAttempts"), JsonRequired] int MaxLoginAttempts,
    [property: JsonPropertyName("financialApprovalRequired"), JsonRequired] bool FinancialApprovalRequired,
    [property: JsonPropertyName("version"), JsonRequired] long Version);
