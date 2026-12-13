// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record TripRating(
    [property: JsonPropertyName("score"), JsonRequired] int Score,
    [property: JsonPropertyName("comment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Comment = null,
    [property: JsonPropertyName("tipBasisPoints"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TipBasisPoints = null);
