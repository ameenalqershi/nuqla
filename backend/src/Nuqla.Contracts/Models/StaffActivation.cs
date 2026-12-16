// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record StaffActivation(
    [property: JsonPropertyName("totpSecret"), JsonRequired] string TotpSecret,
    [property: JsonPropertyName("totpUri"), JsonRequired] string TotpUri);
