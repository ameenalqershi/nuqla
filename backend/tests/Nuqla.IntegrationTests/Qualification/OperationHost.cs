using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.IntegrationTests.Qualification;

/// <summary>The real Program composition. No remote network/provider requests can escape this host.</summary>
internal sealed class OperationHost : IAsyncDisposable
{
    private sealed class Factory(Dictionary<string, string?> settings, TestClock clock) : WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(c => c.AddInMemoryCollection(settings));
            builder.UseEnvironment("Testing");
            return base.CreateHost(builder);
        }
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(l => l.ClearProviders());
            builder.ConfigureTestServices(s =>
            {
                s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock);
                s.RemoveAll<IOtpSender>(); s.AddSingleton<IOtpSender, TestSmsSender>();
                s.AddSingleton<IHttpMessageHandlerBuilderFilter, NoOutbound>();
            });
        }
    }
    // SMS, real maps, storage and FCM are deliberately not contacted. A request reaching a provider
    // in a malformed-input probe is not considered proof that its input was accepted.
    private sealed class NoOutbound : IHttpMessageHandlerBuilderFilter
    {
        public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) => b =>
        {
            next(b); b.PrimaryHandler = new OfflineHandler();
        };
        private sealed class OfflineHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }

    private Factory? factory;
    private HttpClient? client;
    private DbContextOptions<NuqlaDbContext> options = null!;
    private string connection = "";
    private string folder = "";
    private string? fingerprintSql;
    private readonly Dictionary<string, string> tokens = new(StringComparer.Ordinal);
    public Dictionary<string, UserAccount> People { get; } = new(StringComparer.Ordinal);
    public TestClock Clock { get; } = new() { Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero) };
    public Guid MissingId { get; } = Guid.NewGuid();
    public static readonly string[] EndedSessions = ["expired", "revoked", "suspended", "leaving"];
    public TestSmsSender Sms => (TestSmsSender)factory!.Services.GetRequiredService<IOtpSender>();
    /// <summary>Uses a session that the API itself handed out.</summary>
    public void SignIn(string name, string accessToken) => tokens[name] = accessToken;
    public NuqlaDbContext Db() => new(options);
    public HashSet<string> Routes => factory!.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText != null)
        .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m =>
            m.ToUpperInvariant() + " " + OperationSpec.Normalize(e.RoutePattern.RawText!))).ToHashSet(StringComparer.Ordinal);

    public static async Task<OperationHost> StartAsync()
    {
        var host = new OperationHost();
        try { await host.InitializeAsync(); return host; }
        catch { await host.DisposeAsync(); throw; }
    }

    private async Task InitializeAsync()
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw), "Real isolated PostgreSQL is mandatory.");
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_ops_" + Guid.NewGuid().ToString("N") + "_test";
        connection = cs.ConnectionString;
        var builder = new DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(builder, connection); options = builder.Options;
        var all = OperationAuthorization.AllControlPermissions();
        UserAccount Add(string name, string role, string[]? grants = null)
        {
            var user = new UserAccount(Guid.NewGuid(), role == "control" ? "admin:" + (name.Length <= 14 ? name : "person" + People.Count) : IdentityTestHost.Phone(), role, Clock.Now);
            user.UpdateProfile("Synthetic " + name, role == "control" ? name + "@example.test" : null, null);
            if (role == "control") user.SetPermissions(grants ?? []);
            People[name] = user; return user;
        }
        var owner = Add("owner", "control", all);
        // A session that once was good, in every way one ends. Each belongs to a person of every role, with every
        // grant, so nothing but the session itself can be the reason of a refusal.
        foreach (var kind in EndedSessions)
            foreach (var role in new[] { "rider", "captain", "control" })
            {
                var person = Add(kind + "-" + role, role, all);
                if (kind == "suspended") person.Suspend();
                if (kind == "leaving") { if (role == "control") person.Suspend(); else person.RequestDeletion(); }
            }
        Add("narrow", "control");
        Add("rider", "rider"); Add("captain", "captain");
        await using (var db = Db())
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(db);
            db.AddRange(People.Values);
            await StaffProvisioning.EnsureAsync(db, owner, owner.Email!, all, Clock.Now, default);
            await db.SaveChangesAsync();
        }
        folder = Path.Combine(Path.GetTempPath(), "nuqla-ops-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        // A generated test key enables the genuine registration route; never load a real service account.
        using var key = RSA.Create(2048);
        var firebase = Path.Combine(folder, "firebase.json");
        await File.WriteAllTextAsync(firebase, JsonSerializer.Serialize(new
        {
            project_id = "nuqla-adversarial-test", client_email = "fixture@example.test",
            token_uri = "https://oauth2.googleapis.com/token", private_key = key.ExportPkcs8PrivateKeyPem()
        }));
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings);
        global::RouteRegistrationTests.EnableJoining(settings);
        global::RouteRegistrationTests.EnablePayments(settings);
        settings["ConnectionStrings:Nuqla"] = connection;
        settings["Identity:OtpHashKey"] = new string('q', 40);
        settings["CashCycle:EnableReassignment"] = "true";
        settings["CashCycle:ReassignmentPolicyId"] = Guid.NewGuid().ToString();
        settings["CashCycle:ReassignmentPolicyVersion"] = "1";
        settings["CashCycle:MaximumReassignments"] = "2";
        settings["CashCycle:ReassignmentReasons:0"] = "captain_unavailable";
        settings["CashCycle:EnableReportedNoShow"] = "true";
        settings["CashCycle:NoShowPolicyId"] = Guid.NewGuid().ToString();
        settings["CashCycle:NoShowPolicyVersion"] = "1";
        settings["CashCycle:NoShowMinimumWaitSeconds"] = "120";
        settings["Reporting:ExportDirectory"] = folder;
        settings["Push:Enabled"] = "true";
        settings["Push:FirebaseServiceAccountFile"] = firebase;
        factory = new Factory(settings, Clock);
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await using var scope = factory.Services.CreateAsyncScope();
        var persisted = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
        foreach (var (name, person) in People)
            tokens[name] = sessions.Create(await persisted.Set<UserAccount>().SingleAsync(a => a.Id == person.Id)).AccessToken;
        tokens["forged"] = new string('z', 64);
        foreach (var name in People.Keys.Where(n => n.StartsWith("expired-", StringComparison.Ordinal)).ToArray())
        {
            var now = Clock.Now; Clock.Now = now.AddDays(-90);
            tokens[name] = sessions.Create(await persisted.Set<UserAccount>().SingleAsync(a => a.Id == People[name].Id)).AccessToken;
            Clock.Now = now;
        }
        await persisted.SaveChangesAsync();
        foreach (var id in People.Where(p => p.Key.StartsWith("revoked-", StringComparison.Ordinal)).Select(p => p.Value.Id).ToArray())
            foreach (var session in await persisted.Set<LoginSession>().Where(s => s.ActorId == id).ToListAsync()) session.End(Clock.Now);
        await persisted.SaveChangesAsync();
    }

    public async Task<(int Status, string Text)> Send(OperationSpec op, string actor, string? body = null,
        string? query = null, string? omitHeader = null, string? badHeader = null, string? key = null, Guid? resource = null, bool pair = false, string? path = null)
    {
        path ??= op.Url(resource ?? MissingId) + (query ?? "");
        using var request = new HttpRequestMessage(new HttpMethod(op.Method), path);
        if (actor != "anon") request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[actor]);
        // Include valid header envelopes unless deliberately testing one of them.
        if (op.Method != "GET" && omitHeader != "Idempotency-Key")
            request.Headers.TryAddWithoutValidation("Idempotency-Key", badHeader == "Idempotency-Key" ? "short" : key ?? Guid.NewGuid().ToString("N"));
        if (omitHeader != "If-Match")
            request.Headers.TryAddWithoutValidation("If-Match", badHeader == "If-Match" ? "0" : "\"1\"");
        if (pair) request.Headers.Add(PairedRequestEvidence.Wanted, "1");
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client!.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Read deterministic content fingerprints from PostgreSQL, not tracked EF objects.
    /// Security telemetry and framework bookkeeping are intentionally separated from business state.
    /// No response bodies, financial values or tokens leave the test database.</summary>
    public async Task<Dictionary<string, string>> SnapshotAsync()
    {
        await using var db = new NpgsqlConnection(connection); await db.OpenAsync();
        if (fingerprintSql == null)
        {
            var parts = new List<string>();
            await using var list = new NpgsqlCommand(
                "SELECT schemaname, tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY 1,2", db);
            await using var rows = await list.ExecuteReaderAsync();
            while (await rows.ReadAsync())
            {
                var schema = rows.GetString(0); var table = rows.GetString(1);
                if (schema == "foundation" || table is "audit_entries" or "withdrawal_audit" or "login_challenges" or "sessions" or "event_receipts"
                    || table.StartsWith("__EF", StringComparison.OrdinalIgnoreCase)) continue;
                var label = (schema + "." + table).Replace("'", "''", StringComparison.Ordinal);
                static string Ident(string s) => "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
                parts.Add($"SELECT '{label}', md5(COALESCE(string_agg(to_jsonb(t)::text, E'\\n' ORDER BY to_jsonb(t)::text), '')) FROM {Ident(schema)}.{Ident(table)} t");
            }
            Assert.NotEmpty(parts);
            fingerprintSql = string.Join(" UNION ALL ", parts);
        }
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand(fingerprintSql, db);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) result.Add(reader.GetString(0), reader.GetString(1));
        return result;
    }
    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        if (factory != null) await factory.DisposeAsync();
        if (options != null) { await using var db = Db(); await db.Database.EnsureDeletedAsync(); }
        if (folder.Length != 0 && Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}
