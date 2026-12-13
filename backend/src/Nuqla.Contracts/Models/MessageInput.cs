// Generated transport model. Do not hand-edit.
#nullable enable
using System.Text.Json.Serialization;
namespace Nuqla.Contracts.V1;

public sealed record MessageInput(
    [property: JsonPropertyName("body"), JsonRequired] string Body,
    [property: JsonPropertyName("attachmentIds"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? AttachmentIds = null);
