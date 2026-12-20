using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Fleet;
using Nuqla.Api.Http;
using Nuqla.Api.Identity;
using Nuqla.Api.Messaging;
using Nuqla.Api.Places;
using Nuqla.Api.Profiles;
using Nuqla.Api.Support;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Storage;
using Nuqla.IntegrationTests.Storage;

namespace Nuqla.IntegrationTests.Coverage;

/// <summary>One real host for the group C coverage tests: every identity, staff, support, safety,
/// reporting and notification route, a private PostgreSQL database, and signed-in sessions for a
/// rider, a captain, the owner (every permission) and a staff member with no permission.
/// Fixture people are invented; nothing here resembles a real person.</summary>
internal sealed class CHost : IAsyncDisposable
{
    public readonly TestClock Clock = new() { Now = new(2026, 12, 18, 6, 0, 0, TimeSpan.Zero) };
    public readonly CHostCodes Codes = new();
    public readonly Dictionary<string, UserAccount> People = new();
    private readonly Dictionary<string, string> tokens = new();
    private readonly string connection;
    private readonly DbContextOptions<NuqlaDbContext> options;
    private WebApplication app = null!;
    private HttpClient client = null!;
    private readonly MemoryS3 s3 = new();
    public string? LastCode { get; private set; }

    private CHost(string connection)
    {
        this.connection = connection;
        var builder = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder, connection);
        options = builder.Options;
    }

    public NuqlaDbContext Context() => new(options);
    public IServiceProvider Services => app.Services;

    public static async Task<CHost> StartAsync(string name)
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_cov_" + name + "_" + Guid.NewGuid().ToString("N")[..12] + "_test";
        var host = new CHost(cs.ConnectionString);
        await host.InitializeAsync();
        return host;
    }

    private UserAccount Person(string key, string role, string phone, params string[] permissions)
    {
        var account = new UserAccount(Guid.NewGuid(), phone, role, Clock.Now);
        account.UpdateProfile("Test " + key, role == "control" ? key + "@example.test" : null, null);
        if (permissions.Length > 0 || role == "control") account.SetPermissions(permissions);
        People[key] = account;
        return account;
    }

    private async Task InitializeAsync()
    {
        var owner = Person("owner", "control", "admin:owner");
        Person("narrow", "control", "admin:narrow");
        Person("rider", "rider", IdentityTestHost.Phone());
        Person("other", "rider", IdentityTestHost.Phone());
        Person("captain", "captain", IdentityTestHost.Phone());
        await using (var db = Context())
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(db);
            db.AddRange(People.Values);
            await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", OperationAuthorization.AllControlPermissions(), Clock.Now, default);
            await db.SaveChangesAsync();
        }
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        var settings = global::RouteRegistrationTests.QualificationSettings();
        settings["ConnectionStrings:Nuqla"] = connection;
        global::RouteRegistrationTests.EnableDocuments(settings);
        global::RouteRegistrationTests.EnableJoining(settings);
        settings["Identity:OtpHashKey"] = new string('k', 40);
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddNuqla();
        builder.Services.AddFleetCatalog();
        builder.Services.AddSupportRepository().AddSupportInbox();
        builder.Services.RemoveAll<TimeProvider>();
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddScoped<Nuqla.Infrastructure.Trips.TripReadService>();
        builder.Services.AddScoped(s => new Nuqla.Infrastructure.Messaging.PushDeviceService(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<IUnitOfWork>(), s.GetRequiredService<TimeProvider>()));
        var composition = CashCycleComposition.Configure(builder);
        builder.Services.RemoveAll<IOtpSender>();
        builder.Services.AddSingleton<IOtpSender>(Codes);
        builder.Services.RemoveAll<IMalwareScanner>();
        builder.Services.AddSingleton<IMalwareScanner>(new StubScanner());
        builder.Services.AddHttpClient("private-storage").ConfigurePrimaryHttpMessageHandler(() => s3);
        app = builder.Build();
        app.UseExceptionHandler(); app.UseStatusCodePages(); app.UseRouting();
        app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
        app.MapIdentity();
        app.MapProfiles();
        app.MapPlaces();
        app.MapSupportOperations("listNotifications", "readNotification");
        app.MapPush();
        app.MapFleetCategoryCatalog();
        composition.Map(app);
        await app.StartAsync();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
            var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
            foreach (var (key, account) in People)
                tokens[key] = sessions.Create(await db.Set<UserAccount>().SingleAsync(a => a.Id == account.Id)).AccessToken;
            await db.SaveChangesAsync();
        }
        client = app.GetTestClient();
    }

    /// <summary>Sends a request. body may be an object (sent as JSON) or a string (sent as raw JSON text).</summary>
    public async Task<(int Status, string Text)> Send(HttpMethod method, string path, string? who, object? body = null, long? version = null)
    {
        using var request = new HttpRequestMessage(method, path.StartsWith("/api/", StringComparison.Ordinal) ? path : "/api/v1" + path);
        if (who is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[who]);
        if (method == HttpMethod.Post || method == HttpMethod.Put || method == HttpMethod.Delete) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        if (body is string raw) request.Content = new StringContent(raw, Encoding.UTF8, "application/json");
        else if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        LastCode = null;
        if (text.StartsWith('{'))
            try { using var doc = JsonDocument.Parse(text); if (doc.RootElement.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String) LastCode = code.GetString(); }
            catch (JsonException) { }
        return ((int)response.StatusCode, text);
    }

    public async Task<string> Expect(int status, HttpMethod method, string path, string? who, object? body = null, long? version = null)
    {
        var (got, text) = await Send(method, path, who, body, version);
        Assert.True(got == status, $"{method} {path} as {who ?? "nobody"}: expected {status}, got {got} {text}");
        return text;
    }

    /// <summary>A malformed request: 400 or 422, with a problem code.</summary>
    public async Task Invalid(HttpMethod method, string path, string? who, object? body = null, long? version = null)
    {
        var (got, text) = await Send(method, path, who, body, version);
        Assert.True(got is 400 or 422, $"{method} {path} as {who}: expected 400/422, got {got} {text}");
        Assert.False(string.IsNullOrEmpty(LastCode), $"{method} {path}: no problem code in {text}");
    }

    public async Task<JsonElement> Ok(HttpMethod method, string path, string? who, object? body = null, long? version = null)
    {
        var (got, text) = await Send(method, path, who, body, version);
        Assert.True(got is >= 200 and < 300, $"{method} {path} as {who}: {got} {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private static readonly string[] Volatile = ["session", "idempot", "audit", "security_event", "rate", "login_attempt", "event"];

    /// <summary>Every business table's content, hashed, so a refused request can be shown to change nothing.
    /// Session, idempotency and audit bookkeeping are left out: recording a refusal is allowed.</summary>
    public async Task<Dictionary<string, string>> Snapshot()
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        var tables = new List<string>();
        await using (var list = new NpgsqlCommand("select quote_ident(table_schema)||'.'||quote_ident(table_name) from information_schema.tables where table_type='BASE TABLE' and table_schema not in ('pg_catalog','information_schema')", db))
        await using (var reader = await list.ExecuteReaderAsync())
            while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
        var result = new Dictionary<string, string>();
        foreach (var table in tables.Where(t => !Volatile.Any(v => t.Contains(v, StringComparison.OrdinalIgnoreCase))))
        {
            await using var hash = new NpgsqlCommand($"select coalesce(md5(string_agg(t::text, '|' order by t::text)), '') from {table} t", db);
            result[table] = (string)(await hash.ExecuteScalarAsync())!;
        }
        return result;
    }

    /// <summary>Runs the refused requests and asserts no business table changed.</summary>
    public async Task Unchanged(Func<Task> refused)
    {
        var before = await Snapshot();
        await refused();
        var after = await Snapshot();
        var changed = before.Keys.Where(k => !after.TryGetValue(k, out var v) || v != before[k]).ToArray();
        Assert.True(changed.Length == 0, "Refused requests changed: " + string.Join(", ", changed));
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        if (app is not null) { await app.StopAsync(); await app.DisposeAsync(); }
        await using var db = Context();
        await db.Database.EnsureDeletedAsync();
    }
}

internal sealed class CHostCodes : IOtpSender
{
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, string> Codes { get; } = new();
    public Task SendAsync(Guid challengeId, string phone, string code, DateTimeOffset expiresAt, CancellationToken ct)
    { Codes[challengeId] = code; return Task.CompletedTask; }
}
