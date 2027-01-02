using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nuqla.Contracts.V1;

/// <summary>Validates the explicitly supported OpenAPI schema subset used by NUQLA. Never substitutes for domain or authorization checks.</summary>
public sealed class WireValidator
{
    private readonly JsonElement schemas;
    public WireValidator(JsonElement schemas) => this.schemas = schemas.Clone();
    public static WireValidator FromEmbeddedContract()
    {
        using var stream = typeof(WireValidator).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")
            ?? throw new InvalidOperationException("Embedded API contract missing");
        using var document = JsonDocument.Parse(stream);
        return new WireValidator(document.RootElement.GetProperty("components").GetProperty("schemas"));
    }
    public T Decode<T>(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var errors = Validate(typeof(T).Name, doc.RootElement);
        if (errors.Count != 0) throw new JsonException(string.Join("; ", errors));
        return JsonSerializer.Deserialize<T>(json, ContractJson.CreateOptions())
            ?? throw new JsonException("Null contract value");
    }
    public IReadOnlyList<string> Validate(string name, JsonElement value)
    {
        var errors = new List<string>();
        if (!schemas.TryGetProperty(name, out var schema)) throw new ArgumentException("Unknown contract", nameof(name));
        Visit(schema, value, "$", errors);
        return errors;
    }
    /// <summary>JSON Schema patterns follow ECMA-262, where <c>$</c> is the end of the text. In .NET it
    /// also matches before a final line break, so "+967...\n" passed a phone pattern.</summary>
    internal static string Ecma(string pattern)
    {
        var result = new System.Text.StringBuilder(pattern.Length + 4);
        var inClass = false;
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length) { result.Append(pattern, i, 2); i++; continue; }
            if (c == '[') inClass = true; else if (c == ']') inClass = false;
            result.Append(c == '$' && !inClass ? "\\z" : c.ToString());
        }
        return result.ToString();
    }

    /// <summary>PostgreSQL text cannot hold U+0000, and UTF-8 cannot hold half of a surrogate pair.
    /// Such text is refused here, as invalid input, before any service sees it.</summary>
    public static bool Storable(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\0') return false;
            if (char.IsHighSurrogate(c)) { if (i + 1 >= text.Length || !char.IsLowSurrogate(text[++i])) return false; }
            else if (char.IsLowSurrogate(c)) return false;
        }
        return true;
    }

    private void Visit(JsonElement schema, JsonElement value, string path, List<string> errors)
    {
        void Fail(string code) => errors.Add(path + ": " + code);
        if (schema.TryGetProperty("$ref", out var reference))
        {
            Visit(schemas.GetProperty(reference.GetString()!.Split('/')[^1]), value, path, errors);
            return;
        }
        string type = schema.GetProperty("type").GetString()!;
        bool valid = type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "number" => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var n) && double.IsFinite(n),
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "string" => value.ValueKind == JsonValueKind.String,
            _ => throw new InvalidOperationException("Unsupported contract type: " + type)
        };
        if (!valid) { Fail("type"); return; }
        if (type == "object")
        {
            var properties = schema.GetProperty("properties");
            foreach (var required in schema.GetProperty("required").EnumerateArray())
                if (!value.TryGetProperty(required.GetString()!, out _)) errors.Add(path + "." + required.GetString() + ": required");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in value.EnumerateObject())
            {
                if (!seen.Add(prop.Name)) { errors.Add(path + "." + prop.Name + ": duplicate"); continue; }
                if (!properties.TryGetProperty(prop.Name, out var propSchema)) { errors.Add(path + "." + prop.Name + ": unknown"); continue; }
                Visit(propSchema, prop.Value, path + "." + prop.Name, errors);
            }
        }
        else if (type == "array")
        {
            int i = 0;
            foreach (var item in value.EnumerateArray()) Visit(schema.GetProperty("items"), item, $"{path}[{i++}]", errors);
        }
        else if (type == "string")
        {
            string text = value.GetString()!;
            if (!Storable(text)) Fail("text");
            if (schema.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(x => x.GetString() == text)) Fail("enum");
            // The time this takes grows with the text only, so no clock has to end it: one did, on a busy server, for genuine text.
            if (schema.TryGetProperty("pattern", out var pattern) && !Regex.IsMatch(text, Ecma(pattern.GetString()!), RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)) Fail("pattern");
            if (schema.TryGetProperty("minLength", out var min) && text.Length < min.GetInt32()) Fail("minLength");
            if (schema.TryGetProperty("maxLength", out var max) && text.Length > max.GetInt32()) Fail("maxLength");
            if (schema.TryGetProperty("format", out var format))
            {
                switch (format.GetString())
                {
                    case "uuid": if (!Guid.TryParseExact(text, "D", out _)) Fail("uuid"); break;
                    case "date-time": if (!value.TryGetDateTimeOffset(out _) || !Regex.IsMatch(text, @"(?:Z|[+-]\d{2}:\d{2})\z")) Fail("date-time"); break;
                    case "uri": if (!Uri.TryCreate(text, UriKind.Absolute, out _)) Fail("uri"); break;
                }
            }
        }
        else if (type is "integer" or "number")
        {
            if (type == "integer" && schema.TryGetProperty("format", out var format) && format.GetString() == "int32" && !value.TryGetInt32(out _)) Fail("int32");
            if (schema.TryGetProperty("minimum", out var min) && value.GetDouble() < min.GetDouble()) Fail("minimum");
            if (schema.TryGetProperty("maximum", out var max) && value.GetDouble() > max.GetDouble()) Fail("maximum");
        }
    }
}
