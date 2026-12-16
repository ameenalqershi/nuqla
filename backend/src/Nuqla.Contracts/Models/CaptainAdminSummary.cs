// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainAdminSummary(
    [property: JsonPropertyName("captain"), JsonRequired] Captain Captain,
    [property: JsonPropertyName("acceptanceBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AcceptanceBasisPoints = null,
    [property: JsonPropertyName("payable"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Money? Payable = null,
    [property: JsonPropertyName("nationalNumber"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NationalNumber = null);
