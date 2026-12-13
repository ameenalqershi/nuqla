using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Identity;

public sealed class AdminAuthenticationTests
{
    [PostgresFact]
    public async Task AdminRequiresPasswordAndFreshTotpAndCannotUseRiderResources()
    {
        await using var host = new IdentityTestHost(); host.Clock.Now = DateTimeOffset.FromUnixTimeSeconds(59); await host.InitializeAsync();
        var email = Guid.NewGuid() + "@example.test";
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
            var secrets = (SecretService)scope.ServiceProvider.GetRequiredService<ISecretService>();
            var account = new UserAccount(Guid.NewGuid(), "admin:" + Guid.NewGuid().ToString("N")[..12], "control", host.Clock.Now);
            account.SetPermissions([]);
            repository.Add(account);
            repository.Add(new AdminCredential(account.Id, email, secrets.HashPassword("a-long-test-only-password"), secrets.ProtectTotp("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveAsync(default);
        }
        using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/admin", new { email, password = "a-long-test-only-password" })).StatusCode);
        // RFC 6238 SHA-1 vector at t=59, truncated to the six displayed digits.
        var body = new { email, password = "a-long-test-only-password", otpCode = "287082" };
        var response = await client.PostAsJsonAsync("/api/v1/auth/admin", body); response.EnsureSuccessStatusCode();
        var session = WireValidator.FromEmbeddedContract().Decode<Session>(await response.Content.ReadAsStringAsync());
        Assert.Equal("control", session.Role);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/admin", body)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/me")).StatusCode);
    }
}
