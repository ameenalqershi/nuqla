// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record ExpenseSummary(
    [property: JsonPropertyName("totalExpenses"), JsonRequired] Money TotalExpenses,
    [property: JsonPropertyName("netAfterExpenses"), JsonRequired] Money NetAfterExpenses,
    [property: JsonPropertyName("from"), JsonRequired] DateTimeOffset From,
    [property: JsonPropertyName("to"), JsonRequired] DateTimeOffset To);
