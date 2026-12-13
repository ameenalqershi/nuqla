// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Preferences(
    [property: JsonPropertyName("language"), JsonRequired] string Language,
    [property: JsonPropertyName("pushEnabled"), JsonRequired] bool PushEnabled,
    [property: JsonPropertyName("marketingEnabled"), JsonRequired] bool MarketingEnabled,
    [property: JsonPropertyName("autoTipBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AutoTipBasisPoints = null);
