using System.Text.Json;
using System.Text.Json.Nodes;
using Nuqla.Contracts.V1;

namespace Nuqla.IntegrationTests.AdversarialOperations;

/// <summary>Systematic single-field mutations: one contract restriction at a time, retaining all other
/// fields from the canonical full fixture. The canonical validator checks that the mutation really violates a rule.</summary>
internal static class FieldMutations
{
    private readonly record struct Segment(string? Name, int Index = -1)
    {
        public override string ToString() => Name != null ? "." + Name : "[" + Index + "]";
    }

    private sealed record Change(Segment[] Path, string Kind, JsonNode? Value, bool Remove = false);
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    public static IReadOnlyList<(string Name, string Body)> For(OperationSpec op)
    {
        var schema = OperationSpec.Schema(op.BodySchema!);
        var baseline = op.FullSample;
        Assert.Empty(Wire.Validate(op.BodySchema!, baseline));
        var original = JsonNode.Parse(baseline.GetRawText())!;
        var unique = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<(string Name, string Body)>();
        foreach (var change in Walk(schema, original, []))
        {
            if (change.Path.Length == 0) continue;
            var root = original.DeepClone();
            var parent = root;
            foreach (var part in change.Path[..^1]) parent = (part.Name != null ? parent[part.Name] : parent[part.Index])!;
            var leaf = change.Path[^1];
            if (change.Remove) ((JsonObject)parent).Remove(leaf.Name!);
            else if (leaf.Name != null) parent[leaf.Name] = change.Value?.DeepClone();
            else parent[leaf.Index] = change.Value?.DeepClone();
            var json = root.ToJsonString();
            using var mutated = JsonDocument.Parse(json);
            if (Wire.Validate(op.BodySchema!, mutated.RootElement).Count == 0 || !unique.Add(json)) continue;
            result.Add(("field-" + change.Kind + ":$" + string.Concat(change.Path.Select(p => p.ToString())), json));
        }
        return result;
    }

    private static IEnumerable<Change> Walk(JsonElement schema, JsonNode? node, Segment[] path)
    {
        if (schema.TryGetProperty("$ref", out var reference))
            schema = OperationSpec.Schema(reference.GetString()!.Split('/')[^1]);
        var type = schema.GetProperty("type").GetString()!;
        if (path.Length > 0)
        {
            yield return new(path, "null", null);
            JsonNode wrong = type switch
            {
                "string" => JsonValue.Create(7)!, "integer" or "number" or "boolean" => JsonValue.Create("not-a-value")!,
                "array" => new JsonObject(), "object" => new JsonArray(), _ => JsonValue.Create("bad")!
            };
            yield return new(path, "type", wrong);
            if (type == "string")
            {
                if (schema.TryGetProperty("enum", out _)) yield return new(path, "enum", JsonValue.Create("__invalid_enum__"));
                if (schema.TryGetProperty("pattern", out _)) yield return new(path, "pattern", JsonValue.Create("!!invalid!!"));
                if (schema.TryGetProperty("format", out _)) yield return new(path, "format", JsonValue.Create("invalid-format"));
                if (schema.TryGetProperty("minLength", out var min) && min.GetInt32() > 0)
                    yield return new(path, "min-length", JsonValue.Create(new string('x', min.GetInt32() - 1)));
                if (schema.TryGetProperty("maxLength", out var max) && max.GetInt32() < 8192)
                    yield return new(path, "max-length", JsonValue.Create(new string('x', max.GetInt32() + 1)));
            }
            if (type is "integer" or "number")
            {
                if (schema.TryGetProperty("minimum", out var min) && min.TryGetDecimal(out var lo) && lo > decimal.MinValue + 1)
                    yield return new(path, "minimum", JsonValue.Create(lo - 1));
                if (schema.TryGetProperty("maximum", out var max) && max.TryGetDecimal(out var hi) && hi < decimal.MaxValue - 1)
                    yield return new(path, "maximum", JsonValue.Create(hi + 1));
                if (type == "integer" && schema.TryGetProperty("format", out var format) && format.GetString() == "int32")
                    yield return new(path, "int32-overflow", JsonValue.Create((long)int.MaxValue + 1));
            }
        }
        if (type == "object" && node is JsonObject obj)
        {
            var required = schema.GetProperty("required").EnumerateArray().Select(x => x.GetString()!).ToHashSet(StringComparer.Ordinal);
            foreach (var prop in schema.GetProperty("properties").EnumerateObject())
            {
                if (!obj.TryGetPropertyValue(prop.Name, out var value)) continue;
                Segment[] child = [..path, new(prop.Name)];
                if (required.Contains(prop.Name)) yield return new(child, "required", null, true);
                foreach (var change in Walk(prop.Value, value, child)) yield return change;
            }
            if (path.Length > 0)
            {
                var extra = (JsonObject)obj.DeepClone();
                extra["__adversarial_nested_extra"] = true;
                yield return new(path, "nested-unknown", extra);
            }
        }
        if (type == "array" && node is JsonArray arr)
        {
            for (var i = 0; i < Math.Min(arr.Count, 1); i++)
                foreach (var change in Walk(schema.GetProperty("items"), arr[i], [..path, new(null, i)])) yield return change;
        }
    }
}
