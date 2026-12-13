// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record PhoneChangeRequest(
    [property: JsonPropertyName("newPhone"), JsonRequired] string NewPhone);
