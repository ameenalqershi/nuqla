using Npgsql;
using static Nuqla.IntegrationTests.Security.SessionSecuritySupport;

namespace Nuqla.IntegrationTests.Security;

public sealed class TestDatabaseValidationTests
{
    // These are connection-string-only tests: no environment mutation, host,
    // database connection, migrations or PostgreSQL availability are needed.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Host=localhost;Username=nuqla_test")]
    [InlineData("Host=localhost;Database=")]
    [InlineData("Host=localhost;Database=nuqla")]
    [InlineData("Host=localhost;Database=nuqla_test_production")]
    [InlineData("Host=localhost;Database=nuqla_TEST")]
    [InlineData("Host=localhost;Database=production;Username=nuqla_test;Application Name=nuqla_test")]
    [InlineData("Host=localhost;Database=nuqla_test;Database=production")]
    [InlineData("not a connection string")]
    [InlineData("Host=localhost;Database=nuqla_test;Timeout=not-a-number")]
    public void RejectsMissingNonTestAndMalformedDatabaseTargets(string? connectionString)
    {
        Assert.Throws<InvalidOperationException>(() => ValidateTestDatabase(connectionString));
    }

    [Theory]
    [InlineData("Host=localhost;Database=nuqla_test", "nuqla_test")]
    [InlineData("Host=localhost;dAtAbAsE=nuqla_qa01_test", "nuqla_qa01_test")]
    [InlineData("Host=localhost;Database=\"isolated suite_test\"", "isolated suite_test")]
    public void AcceptsAnExplicitTestDatabaseUsingNpgsqlParsing(string connectionString, string database)
    {
        var validated = new NpgsqlConnectionStringBuilder(ValidateTestDatabase(connectionString));
        Assert.Equal(database, validated.Database);
        Assert.Equal("localhost", validated.Host);
    }

    [Fact]
    public void RejectionDoesNotExposeConnectionValuesOrParserDetails()
    {
        const string sentinel = "test-only-private-value";
        foreach (var connectionString in new[]
        {
            $"Host=localhost;Database=production;Password={sentinel}",
            $"Host=localhost;Database=nuqla_test;Password={sentinel};Timeout={sentinel}"
        })
        {
            var error = Assert.Throws<InvalidOperationException>(() => ValidateTestDatabase(connectionString));
            Assert.DoesNotContain(sentinel, error.ToString());
            Assert.Null(error.InnerException);
        }
    }
}
