// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record CategoryProposal(
    [property: JsonPropertyName("id"), JsonRequired] Guid Id,
    [property: JsonPropertyName("requesterId"), JsonRequired] Guid RequesterId,
    [property: JsonPropertyName("input"), JsonRequired] VehicleCategoryInput Input,
    [property: JsonPropertyName("expiresAt"), JsonRequired] DateTimeOffset ExpiresAt,
    [property: JsonPropertyName("vehiclesToReview"), JsonRequired] int VehiclesToReview,
    [property: JsonPropertyName("requesterName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequesterName = null);
