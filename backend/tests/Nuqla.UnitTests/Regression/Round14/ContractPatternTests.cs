using System.Text.Json;
using Nuqla.Contracts.V1;

namespace Nuqla.UnitTests.Regression.Round14;

/// <summary>Whether text fits its pattern depends on the text only, never on how busy the server is at that moment.
/// Found while round 14 ran: on a loaded machine a genuine answer failed with a time-out of the pattern check.</summary>
public sealed class ContractPatternTests
{
    private static IReadOnlyList<string> Check(string pattern, string text)
    {
        var schemas = JsonSerializer.SerializeToElement(new { Sample = new { type = "string", pattern } });
        return new WireValidator(schemas).Validate("Sample", JsonSerializer.SerializeToElement(text));
    }

    [Theory]
    [InlineData("^(a+)+$", 40)]
    [InlineData("^(a|aa)+$", 60)]
    [InlineData("^([a-z]+)*$", 40)]
    public void ASlowCheckStillEndsWithAnAnswer(string pattern, int length)
    {
        Assert.Single(Check(pattern, new string('a', length) + "!"));
        Assert.Empty(Check(pattern, new string('a', length)));
    }

    [Theory]
    [InlineData("^\\+[1-9][0-9]{7,14}$", "+12345678", true)]
    [InlineData("^\\+[1-9][0-9]{7,14}$", "+1234567", false)]
    [InlineData("^\\+[1-9][0-9]{7,14}$", "+12345678\n", false)]
    [InlineData("^[0-9]{4,8}$", "0000", true)]
    [InlineData("^[0-9]{4,8}$", "٠٠٠٠", false)]
    [InlineData("^[A-Z]{3}$", "YER", true)]
    [InlineData("^[A-Z]{3}$", "YERR", false)]
    public void ThePatternsOfTheContractDecideAsBefore(string pattern, string text, bool fits) =>
        Assert.Equal(fits, Check(pattern, text).Count == 0);
}
