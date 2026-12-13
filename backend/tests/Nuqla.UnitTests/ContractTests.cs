using System.Text.Json;
using Nuqla.Contracts.V1;

public class ContractTests
{
    [Fact]
    public void MoneyUsesIntegerMinorUnitsAndWireNames()
    {
        var json = JsonSerializer.Serialize(new Money(1234567890123, "YER"));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(1234567890123L, doc.RootElement.GetProperty("minorUnits").GetInt64());
        Assert.Equal("YER", doc.RootElement.GetProperty("currency").GetString());
        Assert.Equal(new Money(1234567890123, "YER"), JsonSerializer.Deserialize<Money>(json));
    }
    [Fact]
    public void CoordinatesRoundTrip()
    {
        var value = new GeoPoint(12.7855, 45.0187);
        Assert.Equal(value, JsonSerializer.Deserialize<GeoPoint>(JsonSerializer.Serialize(value)));
    }
    [Fact]
    public void ContractAssemblyDoesNotReferenceInfrastructure()
    {
        Assert.DoesNotContain(typeof(Money).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Nuqla.Infrastructure") || a.Name.StartsWith("Nuqla.Api"));
    }
}
