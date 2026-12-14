using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Security;

internal static class SessionSecuritySupport
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();

    public static IdentityTestHost CreateHost()
    {
        TestDatabaseConnection();
        var host = new IdentityTestHost();
        // Exact seconds survive PostgreSQL timestamp precision unchanged.
        host.Clock.Now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        return host;
    }

    public static string TestDatabaseConnection() =>
        ValidateTestDatabase(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));

    public static string ValidateTestDatabase(string? connectionString)
    {
        const string error = "NUQLA_TEST_POSTGRES must explicitly name an isolated database ending in _test.";
        if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException(error);
        NpgsqlConnectionStringBuilder connection;
        try
        {
            connection = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            // Parser errors may contain connection values; never include credentials.
            throw new InvalidOperationException(error);
        }
        if (string.IsNullOrWhiteSpace(connection.Database) ||
            !connection.Database.EndsWith("_test", StringComparison.Ordinal))
            throw new InvalidOperationException(error);
        return connection.ConnectionString;
    }

    public static async Task<T> Read<T>(HttpResponseMessage response)
    {
        using (response)
        {
            response.EnsureSuccessStatusCode();
            return Wire.Decode<T>(await response.Content.ReadAsStringAsync());
        }
    }

    public static async Task Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var problem = Wire.Decode<Problem>(await response.Content.ReadAsStringAsync());
            Assert.Equal((int)status, problem.Status);
            Assert.Equal(code, problem.Code);
            Assert.False(string.IsNullOrWhiteSpace(problem.TraceId));
        }
    }

    public static async Task<Session> SignIn(IdentityTestHost host, HttpClient client, string? phone = null)
    {
        var challenge = await Read<OtpChallenge>(await client.PostAsJsonAsync("/api/v1/auth/otp",
            new { phone = phone ?? IdentityTestHost.Phone(), role = "rider", purpose = "signIn" }));
        return await Read<Session>(await client.PostAsJsonAsync("/api/v1/auth/otp/verify",
            new { challengeId = challenge.ChallengeId, code = host.Sms.Codes[challenge.ChallengeId] }));
    }

    public static Task<HttpResponseMessage> Refresh(HttpClient client, string token) =>
        client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = token });

    public static async Task<HttpResponseMessage> Authorized(HttpClient client, HttpMethod method, string path, string token)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> Profile(HttpClient client, string token) =>
        Authorized(client, HttpMethod.Get, "/api/v1/me", token);

    public static async Task<List<LoginSession>> Sessions(IdentityTestHost host, Guid actor)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Set<LoginSession>()
            .AsNoTracking().Where(session => session.ActorId == actor).ToListAsync();
    }

    public static async Task ChangeAccount(IdentityTestHost host, Guid actor, Action<UserAccount> change)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        change(await db.Set<UserAccount>().SingleAsync(account => account.Id == actor));
        await db.SaveChangesAsync();
    }
}
