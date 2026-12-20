using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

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
        var work = Directory.CreateTempSubdirectory("nuqla-live-").FullName;
        try
        {
            await using var outside = await OutsideWorld.StartAsync();
            var email = "owner@live.test";
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var totp = Base32(RandomNumberGenerator.GetBytes(20));
            foreach (var (key, value) in Settings(docker, connection, work, outside)) Environment.SetEnvironmentVariable(key, value);
            await EmptyAsync(connection);
            // The same three commands as docs/KEYS.ar.md, run by the same program.
            await CommandAsync("--migrate");
            await CommandAsync("--apply-catalog");
            await CommandAsync("--bootstrap-admin", ("Bootstrap__Email", email), ("Bootstrap__Password", password), ("Bootstrap__TotpSecret", totp));

            await using var api = new Api(outside);
            api.UseKestrel(0);
            api.StartServer();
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

    /// <summary>The deployed policy, then the owner's keys replaced by values that only work here.</summary>
    internal static Dictionary<string, string> Settings(string docker, string connection, string work, OutsideWorld outside)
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
        Directory.CreateDirectory(settings["Identity__KeyDirectory"]);
        Directory.CreateDirectory(settings["Reporting__ExportDirectory"]);
        return settings;
    }

    private static string TestDatabase(string? value)
    {
        var parsed = new NpgsqlConnectionStringBuilder(value ?? throw new InvalidOperationException("NUQLA_TEST_POSTGRES is required."));
        if (parsed.Database?.EndsWith("_test", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Only a database whose name ends in _test may be emptied.");
        // Its own database, so it never meets the backend integration tests.
        parsed.Database = "nuqla_live_test";
        return parsed.ConnectionString;
    }

    private static async Task EmptyAsync(string connection)
    {
        var server = new NpgsqlConnectionStringBuilder(connection) { Database = "postgres", Pooling = false };
        await using var db = new NpgsqlConnection(server.ConnectionString);
        await db.OpenAsync();
        foreach (var sql in new[] { "DROP DATABASE IF EXISTS nuqla_live_test WITH (FORCE)", "CREATE DATABASE nuqla_live_test" })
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

    private sealed class Api(OutsideWorld outside) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment("Production").UseContentRoot(AppContext.BaseDirectory)
            .ConfigureServices(services => services.ConfigureHttpClientDefaults(client =>
                client.ConfigurePrimaryHttpMessageHandler(() => new OutsideWorld.Wire(outside))));
    }
}
