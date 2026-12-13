// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainAdminSummary(
    [property: JsonPropertyName("captain"), JsonRequired] Captain Captain,
    [property: JsonPropertyName("acceptanceBasisPoints"), JsonRequired] int AcceptanceBasisPoints,
    [property: JsonPropertyName("payable"), JsonRequired] Money Payable);
