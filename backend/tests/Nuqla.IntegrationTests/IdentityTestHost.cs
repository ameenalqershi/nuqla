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
