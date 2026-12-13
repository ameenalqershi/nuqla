// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CaptainRegistration(
    [property: JsonPropertyName("fullName"), JsonRequired] string FullName,
    [property: JsonPropertyName("cityId"), JsonRequired] Guid CityId);
