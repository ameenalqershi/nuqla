// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record SystemStatus(
    [property: JsonPropertyName("status"), JsonRequired] string Status,
    [property: JsonPropertyName("checkedAt"), JsonRequired] DateTimeOffset CheckedAt,
    [property: JsonPropertyName("services"), JsonRequired] IReadOnlyList<ServiceStatus> Services,
    [property: JsonPropertyName("pendingJobs"), JsonRequired] int PendingJobs,
    [property: JsonPropertyName("lastIncidentSummary"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LastIncidentSummary = null);
