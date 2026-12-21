using System.Text.Json;
using System.Text.RegularExpressions;
using Nuqla.Contracts.V1;

namespace Nuqla.IntegrationTests.AdversarialOperations;

/// <summary>Independent operation inventory, sourced from the embedded, versioned API contract.</summary>
internal sealed record OperationSpec(string Id, string Area, string Method, string Route, JsonElement Definition)
{
    public string[] Roles => Definition.GetProperty("x-roles").EnumerateArray().Select(x => x.GetString()!).ToArray();
    public bool Anonymous => Roles.Contains("anonymous");
    public bool StaffPermission => Definition.TryGetProperty("x-control-permission", out _);
    public bool Body => Definition.TryGetProperty("requestBody", out _);
    public string? BodySchema => Body ? Definition.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
        .GetProperty("schema").GetProperty("$ref").GetString()!.Split('/')[^1] : null;
    public JsonElement[] Parameters => Definition.TryGetProperty("parameters", out var parameters) ? parameters.EnumerateArray().ToArray() : [];
    public bool Requires(string header) => Parameters.Any(p => p.GetProperty("in").GetString() == "header" &&
        p.GetProperty("name").GetString() == header && p.TryGetProperty("required", out var r) && r.GetBoolean());
    public string Shape => Method + " " + Normalize(Route);
    public static string Normalize(string route) => Regex.Replace(route, @"\{[^}]+\}", "{}");
    public string Url(Guid resource) => Regex.Replace(Route, @"\{[^}]+\}", resource.ToString("D"));
    public string AllowedActor => Anonymous ? "anon" : Roles.Contains("rider") ? "rider" : Roles.Contains("captain") ? "captain" : "owner";

    private static readonly JsonDocument Contract = JsonDocument.Parse(typeof(Health).Assembly.GetManifestResourceStream("Nuqla.OpenApi.V1")!);
    public static IReadOnlyList<OperationSpec> All { get; } = Contract.RootElement.GetProperty("paths").EnumerateObject().SelectMany(p =>
        p.Value.EnumerateObject().Select(m => new OperationSpec(m.Value.GetProperty("operationId").GetString()!,
            m.Value.GetProperty("x-work-item").GetString()!, m.Name.ToUpperInvariant(), p.Name, m.Value))).OrderBy(x => x.Id).ToArray();
    public static JsonElement Schema(string name) => Contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(name);

    // Canonical contract samples already exercised by the repository's cross-stack fixture tests.
    private static readonly Lazy<Dictionary<string, JsonElement>> Samples = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "docs", "contracts", "fixtures", "wire.json");
            if (!File.Exists(path)) continue;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.EnumerateArray()
              .ToDictionary(v => v.GetProperty("name").GetString()! + ":" + v.GetProperty("variant").GetString()!, v => v.GetProperty("value").Clone(), StringComparer.Ordinal);
        }
        throw new InvalidOperationException("Canonical wire fixtures not found in checkout.");
    });
    public JsonElement Sample => Samples.Value[(BodySchema ?? throw new InvalidOperationException("No request body")) + ":required"];
    public JsonElement FullSample => Samples.Value.GetValueOrDefault(BodySchema + ":full", Sample);
    public string BodySample => Sample.GetRawText();
    public string? SuccessSchema(int status)
    {
        if (!Definition.GetProperty("responses").TryGetProperty(status.ToString(System.Globalization.CultureInfo.InvariantCulture), out var response)) return null;
        return response.TryGetProperty("content", out var content) && content.TryGetProperty("application/json", out var json)
          ? json.GetProperty("schema").GetProperty("$ref").GetString()!.Split('/')[^1] : null;
    }
}
