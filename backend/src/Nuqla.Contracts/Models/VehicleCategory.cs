// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record VehicleCategory(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("name"), JsonRequired] string Name,
    [property: JsonPropertyName("seats"), JsonRequired] int Seats,
    [property: JsonPropertyName("enabled"), JsonRequired] bool Enabled,
    [property: JsonPropertyName("version"), JsonRequired] long Version,
    [property: JsonPropertyName("vehicleRequirements"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? VehicleRequirements = null,
    [property: JsonPropertyName("pendingChange"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CategoryProposal? PendingChange = null);
