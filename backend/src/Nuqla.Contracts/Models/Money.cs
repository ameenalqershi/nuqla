// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record Money(
    [property: JsonPropertyName("minorUnits"), JsonRequired] long MinorUnits,
    [property: JsonPropertyName("currency"), JsonRequired] string Currency);
