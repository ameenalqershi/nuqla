using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Nuqla.Infrastructure.Administration;
using Nuqla.Infrastructure.CaptainOnboarding;
using Nuqla.Infrastructure.Finance;

/// <summary>
/// Runs the real API for the tests of the three apps: the Production environment, the deployed
/// policy.env and catalog.json, a real PostgreSQL database and real HTTP. Only the companies
/// outside NUQLA are played by <see cref="OutsideWorld"/>: SMS, maps, file storage and virus scanner.
/// It never runs against a database whose name does not end in _test, and it empties that database.
/// </summary>
public static class LiveHost
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "demo") return await Demo.DemoHost.RunAsync(args[1..]);
        if (args.Length != 2) { Console.Error.WriteLine("Usage: Nuqla.LiveHost REPOSITORY READY_FILE"); return 2; }
        var docker = Path.Combine(Path.GetFullPath(args[0]), "infra", "docker");
        var ready = Path.GetFullPath(args[1]);
        var connection = TestDatabase(Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES"));
        // Electronic payment runs only with the trial provider, which the server accepts in Testing alone.
        // Everything else is the deployed policy; the release settings of the apps stay off.
        var sandbox = Environment.GetEnvironmentVariable("NUQLA_LIVE_PAYMENTS") == "sandbox";
        var environment = sandbox ? "Testing" : "Production";
        var work = Directory.CreateTempSubdirectory("nuqla-live-").FullName;
        try
        {
            await using var outside = await OutsideWorld.StartAsync();
            var email = "owner@live.test";
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var totp = Base32(RandomNumberGenerator.GetBytes(20));
            foreach (var (key, value) in Settings(docker, connection, work, outside, sandbox)) Environment.SetEnvironmentVariable(key, value);
            await EmptyAsync(connection);
            // The same three commands as docs/KEYS.ar.md, run by the same program.
            await CommandAsync("--migrate");
            await CommandAsync("--apply-catalog");
            await CommandAsync("--bootstrap-admin", ("Bootstrap__Email", email), ("Bootstrap__Password", password), ("Bootstrap__TotpSecret", totp));

            var clock = new LiveClock();
            // Triggers read the database's clock. Its own schema answers first, moved forward with the server's.
            await using (var db = new NpgsqlConnection(connection))
            {
                await db.OpenAsync();
                await using var command = new NpgsqlCommand("""
                    CREATE SCHEMA live_clock;
                    CREATE TABLE live_clock.ahead(by interval NOT NULL);
                    INSERT INTO live_clock.ahead VALUES (interval '0');
                    CREATE FUNCTION live_clock.clock_timestamp() RETURNS timestamptz LANGUAGE sql VOLATILE
                        AS 'SELECT pg_catalog.clock_timestamp() + by FROM live_clock.ahead';
                    CREATE FUNCTION live_clock.statement_timestamp() RETURNS timestamptz LANGUAGE sql STABLE
                        AS 'SELECT pg_catalog.statement_timestamp() + by FROM live_clock.ahead';
                    CREATE FUNCTION live_clock.now() RETURNS timestamptz LANGUAGE sql STABLE
                        AS 'SELECT pg_catalog.now() + by FROM live_clock.ahead';
                    """, db);
                await command.ExecuteNonQueryAsync();
            }
            Environment.SetEnvironmentVariable("ConnectionStrings__Nuqla",
                new NpgsqlConnectionStringBuilder(connection) { SearchPath = "live_clock,pg_catalog,public" }.ConnectionString);
            await using var api = new Api(outside, environment, clock);
            api.UseKestrel(0);
            api.StartServer();
            outside.Advance = (by, ct) => AdvanceAsync(clock, connection, api.Services, by, ct);
            var address = api.ClientOptions.BaseAddress;
            await File.WriteAllTextAsync(ready + ".tmp", JsonSerializer.Serialize(new
            { api = address, outside = outside.Address, adminEmail = email, adminPassword = password, adminTotpSecret = totp }));
            File.Move(ready + ".tmp", ready, true);
            Console.WriteLine($"Live API: {address}");
            var stop = new TaskCompletionSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
            using var term = System.Runtime.InteropServices.PosixSignalRegistration.Create(
                System.Runtime.InteropServices.PosixSignal.SIGTERM, e => { e.Cancel = true; stop.TrySetResult(); });
            await stop.Task;
            return 0;
        }
        finally
        {
            File.Delete(ready);
            Directory.Delete(work, true);
        }
    }

    /// <summary>Time passes: the server's clock moves forward, then the jobs that run on a timer run now,
    /// as they would on their next tick: the weekly cash settlement, the risk scan and the notices about documents that end.</summary>
    private static async Task<(int Settlements, int Risks)> AdvanceAsync(LiveClock clock, string connection, IServiceProvider services, TimeSpan by, CancellationToken ct)
    {
        if (by <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(by), "The clock only moves forward.");
        await using (var db = new NpgsqlConnection(connection))
        {
            await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand("UPDATE live_clock.ahead SET by = by + @by", db);
            command.Parameters.AddWithValue("by", by);
            await command.ExecuteNonQueryAsync(ct);
        }
        clock.Advance(by);
        await using var scope = services.CreateAsyncScope();
        var (created, refused) = await scope.ServiceProvider.GetRequiredService<CashSettlementCycleService>().PrepareDueAsync(ct);
        if (refused > 0) throw new InvalidOperationException($"{refused} captains' cash evidence did not agree.");
        var risks = await scope.ServiceProvider.GetRequiredService<RiskDetector>().ScanAsync(ct);
        await scope.ServiceProvider.GetRequiredService<DocumentExpiryNotices>().TellAsync(ct);
        return (created, risks);
    }

    /// <summary>The deployed policy, then the owner's keys replaced by values that only work here.</summary>
    internal static Dictionary<string, string> Settings(string docker, string connection, string work, OutsideWorld outside, bool sandbox = false)
    {
        var settings = File.ReadAllLines(Path.Combine(docker, "policy.env"))
            .Where(line => line.Length > 0 && !line.StartsWith('#')).Select(line => line.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => pair[1]);
        var catalog = Path.Combine(work, "catalog.json");
        File.WriteAllText(catalog, File.ReadAllText(Path.Combine(docker, "catalog.json")).Replace("\"approved\": false", "\"approved\": true"));
        foreach (var (key, value) in new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
            ["ConnectionStrings__Nuqla"] = connection,
            ["AllowedHosts"] = "127.0.0.1;localhost;[::1]",
            ["Identity__KeyDirectory"] = Path.Combine(work, "keys"),
            ["Identity__OtpHashKey"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            ["Identity__NationalNumberKey"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            ["CashCycle__StartCodeSecret"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["CashCycle__ProductionApproved"] = "true",
            ["Catalog__File"] = catalog,
            ["Reporting__ExportDirectory"] = Path.Combine(work, "reports"),
            ["Reporting__PublicOrigin"] = "https://api.live.test",
            ["Safety__ShareUrl"] = "https://api.live.test/share",
            ["Promotions__InviteUrl"] = "https://api.live.test/invite/",
            ["Support__Phone"] = "+967700000000",
            ["CashFinance__Collection__Office__Address"] = "مكتب الاختبار",
            ["CashFinance__Collection__Office__Hours"] = "8 - 4",
            ["Push__Enabled"] = "false",
            ["Sms__Provider"] = "Twilio",
            ["Sms__Twilio__AccountSid"] = "AC" + new string('0', 32),
            ["Sms__Twilio__AuthToken"] = new string('t', 32),
            ["Sms__Twilio__Sender"] = "NUQLA",
            ["Maps__GoogleApiKey"] = "live-test-key",
            ["Storage__Endpoint"] = "https://" + OutsideWorld.StorageHost,
            ["Storage__Region"] = "auto",
            ["Storage__Bucket"] = "nuqla-live",
            ["Storage__AccessKeyId"] = "live",
            ["Storage__SecretAccessKey"] = "live-test-only",
            ["MalwareScanner__Host"] = "127.0.0.1",
            ["MalwareScanner__Port"] = outside.ScannerPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }) settings[key] = value;
        if (sandbox)
        {
            settings["ASPNETCORE_ENVIRONMENT"] = "Testing";
            settings["Payments__Enabled"] = "true";
            settings["Payments__Provider"] = "Sandbox";
            settings["Payments__SandboxDelaySeconds"] = "3";
        }
        Directory.CreateDirectory(settings["Identity__KeyDirectory"]);
        Directory.CreateDirectory(settings["Reporting__ExportDirectory"]);
        return settings;
    }

    private static string TestDatabase(string? value)
    {
        var parsed = new NpgsqlConnectionStringBuilder(value ?? throw new InvalidOperationException("NUQLA_TEST_POSTGRES is required."));
        if (parsed.Database?.EndsWith("_test", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Only a database whose name ends in _test may be emptied.");
        // Its own database, so it never meets the backend integration tests. Runs side by side name
        // theirs nuqla_live_<name>_test, each emptying only its own.
        if (!System.Text.RegularExpressions.Regex.IsMatch(parsed.Database, "^nuqla_live_([a-z0-9]+_)*test$"))
            parsed.Database = "nuqla_live_test";
        return parsed.ConnectionString;
    }

    private static async Task EmptyAsync(string connection)
    {
        var server = new NpgsqlConnectionStringBuilder(connection) { Database = "postgres", Pooling = false };
        await using var db = new NpgsqlConnection(server.ConnectionString);
        await db.OpenAsync();
        var name = new NpgsqlConnectionStringBuilder(connection).Database!; // checked by TestDatabase: letters, digits and _
        foreach (var sql in new[] { $"DROP DATABASE IF EXISTS {name} WITH (FORCE)", $"CREATE DATABASE {name}" })
        {
            await using var command = new NpgsqlCommand(sql, db);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task CommandAsync(string command, params (string Key, string Value)[] extra)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath is { } p && Path.GetFileNameWithoutExtension(p) == "dotnet" ? p : "dotnet")
        { ArgumentList = { Path.Combine(AppContext.BaseDirectory, "Nuqla.Api.dll"), command } };
        foreach (var (key, value) in extra) start.Environment[key] = value;
        using var process = Process.Start(start)!;
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{command} failed.");
    }

    internal static string Base32(byte[] bytes)
    {
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(bytes.Select(b => Convert.ToString(b, 2).PadLeft(8, '0')));
        return string.Concat(bits.Chunk(5).Select(c => letters[Convert.ToInt32(new string(c), 2)]));
    }

    private sealed class Api(OutsideWorld outside, string environment, LiveClock clock) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment(environment).UseContentRoot(AppContext.BaseDirectory)
            .ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.ConfigureHttpClientDefaults(client =>
                    client.ConfigurePrimaryHttpMessageHandler(() => new OutsideWorld.Wire(outside)));
            });
    }
}
