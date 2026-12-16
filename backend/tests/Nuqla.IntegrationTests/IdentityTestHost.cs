using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nuqla.Application.Identity;
using Nuqla.Infrastructure.Persistence;

public sealed class IdentityTestHost : WebApplicationFactory<Program>
{
    public TestSmsSender Sms { get; } = new();
    /// <summary>RFC 6238 code, computed as a phone's authenticator would.</summary>
    public static string Totp(string secret, DateTimeOffset now)
    {
        var counter = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(now.ToUnixTimeSeconds() / 30));
        var hash = System.Security.Cryptography.HMACSHA1.HashData(Nuqla.Infrastructure.Identity.SecretService.DecodeBase32(secret), counter);
        var at = hash[^1] & 15;
        var value = (hash[at] & 127) << 24 | hash[at + 1] << 16 | hash[at + 2] << 8 | hash[at + 3];
        return (value % 1000000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
    public TestClock Clock { get; } = new();
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Nuqla"] = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"),
            ["Identity:OtpHashKey"] = "isolated-test-key-not-a-real-production-secret"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOtpSender>(); services.AddSingleton<IOtpSender>(Sms);
            services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(Clock);
        });
    }
    public async Task InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        await DatabaseMigrator.MigrateAsync(scope.ServiceProvider.GetRequiredService<NuqlaDbContext>());
    }
    public static string Phone() => "+9677" + Random.Shared.Next(10000000, 99999999);
}
public sealed class TestSmsSender : IOtpSender
{
    public ConcurrentDictionary<Guid, string> Codes { get; } = new();
    public Task SendAsync(Guid challengeId, string phone, string code, DateTimeOffset expiresAt, CancellationToken ct)
    { Codes[challengeId] = code; return Task.CompletedTask; }
}
public sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}
