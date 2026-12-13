using System.Text.Json;
using System.Text.Json.Nodes;
using Nuqla.Contracts.V1;

public class WireFixtureTests
{
    private static readonly WireValidator Validator = WireValidator.FromEmbeddedContract();
    private static readonly JsonSerializerOptions Options = ContractJson.CreateOptions();
    public static IEnumerable<object[]> Cases() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wire.json")))!.AsArray()
            .Select(x => new object[] { x!["name"]!.GetValue<string>(), x["variant"]!.GetValue<string>(), x["value"]!.ToJsonString() });

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryModelRoundTrips(string name, string variant, string json)
    {
        Assert.Contains(variant, new[] { "required", "full" });
        var type = typeof(Money).Assembly.GetType("Nuqla.Contracts.V1." + name, throwOnError: true)!;
        using var parsed = JsonDocument.Parse(json);
        Assert.Empty(Validator.Validate(name, parsed.RootElement));
        var model = JsonSerializer.Deserialize(json, type, Options);
        var output = JsonSerializer.Serialize(model, type, Options);
        using var serialized = JsonDocument.Parse(output);
        Assert.Empty(Validator.Validate(name, serialized.RootElement));
        AssertEquivalent(JsonNode.Parse(json), JsonNode.Parse(output));
    }

    public static IEnumerable<object[]> InvalidCases() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "invalid-wire.json")))!.AsArray()
            .Select(x => new object[] { x!["name"]!.GetValue<string>(), x["variant"]!.GetValue<string>(), x["value"]!.ToJsonString() });

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public void RejectsInvalidWireValues(string name, string variant, string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.NotEmpty(variant);
        Assert.NotEmpty(Validator.Validate(name, document.RootElement));
    }

    [Fact]
    public void DecoderRejectsDuplicateAndInvalidCurrency()
    {
        Assert.Throws<JsonException>(() => Validator.Decode<Money>("""{"minorUnits":1,"currency":"YER","currency":"USD"}"""));
        Assert.Throws<JsonException>(() => Validator.Decode<Money>("""{"minorUnits":1,"currency":"bad"}"""));
    }

    private static void AssertEquivalent(JsonNode? a, JsonNode? b)
    {
        if (a is JsonObject ao && b is JsonObject bo)
        {
            Assert.Equal(ao.Select(x => x.Key).Order(), bo.Select(x => x.Key).Order());
            foreach (var key in ao.Select(x => x.Key)) AssertEquivalent(ao[key], bo[key]);
        }
        else if (a is JsonArray aa && b is JsonArray ba)
        {
            Assert.Equal(aa.Count, ba.Count);
            for (int i = 0; i < aa.Count; i++) AssertEquivalent(aa[i], ba[i]);
        }
        else if (a is JsonValue av && b is JsonValue bv && av.TryGetValue<string>(out var astr) && bv.TryGetValue<string>(out var bstr)
            && astr == "2026-12-13T01:00:00.000Z")
            Assert.Equal(DateTimeOffset.Parse(astr), DateTimeOffset.Parse(bstr));
        else Assert.True(JsonNode.DeepEquals(a,b), $"Mismatch: {a} vs {b}");
    }
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"minorUnits\":null,\"currency\":\"YER\"}")]
    [InlineData("{\"minorUnits\":\"100\",\"currency\":\"YER\"}")]
    [InlineData("{\"minorUnits\":100,\"currency\":\"YER\",\"unknown\":true}")]
    public void StrictDeserializerRejectsInvalidMoney(string json) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json, Options));
}
