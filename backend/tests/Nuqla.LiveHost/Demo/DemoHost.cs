using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Domain.Identity;
using Nuqla.Infrastructure.Catalog;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;

namespace Demo;

internal sealed record DemoSize(int Days, int Captains, int Riders, int TripsPerDay);

/// <summary>Fills a demo database by living in it: the real API, its real rules and workers, and a clock that
/// runs a month in minutes. Nothing is written into the tables by hand. It only ever touches a database whose
/// name ends in _demo, and payments are the simulated provider, so no demo record can meet a real one.</summary>
internal static class DemoHost
{
    private const string Usage = "Usage: Nuqla.LiveHost demo build|serve REPOSITORY FOLDER [--days N] [--captains N] [--riders N] [--trips N] [--port N] [--public]";

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 3 || args[0] is not ("build" or "serve")) { Console.Error.WriteLine(Usage); return 2; }
        int Number(string name, int otherwise) => Array.IndexOf(args, "--" + name) is > 0 and var i ? int.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
        var connection = Database(Environment.GetEnvironmentVariable("NUQLA_DEMO_POSTGRES"));
        var folder = Path.GetFullPath(args[2]);
        return args[0] == "build"
            ? await BuildAsync(Path.GetFullPath(args[1]), folder, connection, new(Number("days", 30), Number("captains", 60), Number("riders", 260), Number("trips", 90)))
            : await ServeAsync(folder, connection, Number("port", 5080), args.Contains("--public"));
    }

    private static string Database(string? value)
    {
        var parsed = new NpgsqlConnectionStringBuilder(value ?? throw new InvalidOperationException("NUQLA_DEMO_POSTGRES is required."));
        if (parsed.Database?.EndsWith("_demo", StringComparison.Ordinal) != true || !parsed.Database.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
            throw new InvalidOperationException("The demo only uses a database whose name ends in _demo.");
        return parsed.ConnectionString;
    }

    private static Dictionary<string, string> Settings(string repository, string folder, string connection, OutsideWorld outside)
    {
        var docker = Path.Combine(repository, "infra", "docker");
        var settings = LiveHost.Settings(docker, connection, folder, outside);
        File.WriteAllText(settings["Catalog__File"], DemoWorld.Catalog(File.ReadAllText(Path.Combine(docker, "catalog.json"))));
        foreach (var (key, value) in new Dictionary<string, string>
        {
            // The simulated payment company is refused in Production, so the demo can never be one.
            ["ASPNETCORE_ENVIRONMENT"] = "Testing",
            ["Payments__Enabled"] = "true", ["Payments__Provider"] = "Sandbox", ["Payments__SandboxDelaySeconds"] = "3",
            // Idle captains report every few minutes here, not every few seconds.
            ["CashCycle__PresenceSeconds"] = "900", ["CashFinance__PresenceSeconds"] = "900", ["CashCycle__LocationMaximumAgeSeconds"] = "900",
            ["CashCycle__CandidateScanLimit"] = "100",
            ["Support__Phone"] = "+967770000000",
            ["CashFinance__Collection__Office__Address"] = "شارع الستين، صنعاء (عنوان تجريبي)",
            ["CashFinance__Collection__Office__Hours"] = "السبت - الخميس، 8 ص - 4 م",
        }) settings[key] = value;
        for (var c = 0; c < DemoWorld.Cities.Length; c++)
        {
            settings[$"CashCycle__Cities__{c}__Id"] = DemoWorld.Cities[c].Id.ToString();
            settings[$"CashCycle__Cities__{c}__Name"] = DemoWorld.Cities[c].Name;
        }
        return settings;
    }

    private static async Task<int> BuildAsync(string repository, string folder, string connection, DemoSize size)
    {
        if (Directory.Exists(folder))
        {
            if (!File.Exists(Path.Combine(folder, "settings.json")) && Directory.EnumerateFileSystemEntries(folder).Any())
                throw new InvalidOperationException($"{folder} is not a demo folder.");
            Directory.Delete(folder, true);
        }
        Directory.CreateDirectory(folder); Directory.CreateDirectory(Path.Combine(folder, "files"));
        await using var outside = await OutsideWorld.StartAsync(new() { Known = DemoWorld.Known, Folder = Path.Combine(folder, "files") });
        var settings = Settings(repository, folder, connection, outside);
        await File.WriteAllTextAsync(Path.Combine(folder, "settings.json"), JsonSerializer.Serialize(settings));
        await EmptyAsync(connection);

        var end = DateTimeOffset.UtcNow;
        var start = new DateTimeOffset(end.UtcDateTime.Date.AddDays(-size.Days), TimeSpan.Zero).AddHours(3); // 06:00 in Yemen
        var clock = new DemoClock(start);
        // Triggers read the server's clock. While the demo is made, its own schema answers first.
        var made = new NpgsqlConnectionStringBuilder(connection) { SearchPath = "demo_clock,pg_catalog,public", Options = "-c synchronous_commit=off", MaxPoolSize = 20 };
        settings["ConnectionStrings__Nuqla"] = made.ConnectionString;
        foreach (var (key, value) in settings) Environment.SetEnvironmentVariable(key, value);
        await using var data = NpgsqlDataSource.Create(made.ConnectionString);
        await using (var command = data.CreateCommand("CREATE SCHEMA demo_clock; CREATE TABLE demo_clock.moment(at timestamptz NOT NULL); " +
            "CREATE FUNCTION demo_clock.clock_timestamp() RETURNS timestamptz LANGUAGE sql VOLATILE AS 'SELECT at FROM demo_clock.moment'; " +
            $"INSERT INTO demo_clock.moment VALUES ('{start:O}')")) await command.ExecuteNonQueryAsync();

        await using var api = new Api(outside, clock);
        var owners = await ProvisionAsync(api, settings["Catalog__File"], clock);
        using var client = api.CreateDefaultClient(); client.Timeout = TimeSpan.FromMinutes(2);
        using var wire = new HttpClient(new OutsideWorld.Wire(outside));
        var engine = new DemoEngine(client, wire, outside, data, clock, end);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var story = new DemoStory(engine, size, owners);
        var told = new HashSet<string>();
        await story.BuildAsync(day =>
        {
            Console.WriteLine($"{day:yyyy-MM-dd}  {engine.Requests,8} requests  {watch.Elapsed:hh\\:mm\\:ss}");
            lock (engine.Faults) foreach (var step in engine.Faults.Keys.Where(told.Add)) Console.WriteLine($"  refused: {step}");
        });
        await File.WriteAllTextAsync(Path.Combine(folder, "people.json"), JsonSerializer.Serialize(story.People(), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Console.WriteLine($"Made in {watch.Elapsed:hh\\:mm\\:ss} with {engine.Requests} requests.");
        foreach (var (on, cost) in engine.Cost.OrderByDescending(c => c.Value.Milliseconds).Take(14)) Console.WriteLine($"{cost.Milliseconds / 1000,7:0.0} s  {cost.Times,6} × {cost.Milliseconds / cost.Times,6:0} ms  {on}");
        foreach (var (step, fault) in engine.Faults) Console.WriteLine($"Refused {fault.Times,5} × {step}\n        {string.Join("\n        ", fault.First.Split('\n').Where((line, i) => i == 0 || line.Contains("Demo.")).Take(3))}");
        var complete = await DemoCoverage.ReportAsync(data, Path.Combine(folder, "report.md"), size.Days >= 25);
        await using (var command = data.CreateCommand("DROP SCHEMA demo_clock CASCADE")) await command.ExecuteNonQueryAsync();
        // A step the story did not expect to be refused is a mistake in the story or in the system.
        return complete && engine.Faults.Keys.All(k => k.Contains("(then handled)")) ? 0 : 1;
    }

    private static async Task<int> ServeAsync(string folder, string connection, int port, bool everywhere)
    {
        var settings = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(Path.Combine(folder, "settings.json")))!;
        // The owner's own keys, kept outside the repository: search and roads from Google, notifications from Firebase.
        // Geocoding follows only with NUQLA_DEMO_GEOCODING=true, as it needs billing on the key's project.
        var real = new HashSet<string>();
        if (Environment.GetEnvironmentVariable("NUQLA_DEMO_MAPS_KEY_FILE") is { Length: > 0 } mapsKey)
        {
            settings["Maps__GoogleApiKey"] = (await File.ReadAllTextAsync(mapsKey)).Trim();
            real.UnionWith(["places.googleapis.com", "routes.googleapis.com"]);
            if (Environment.GetEnvironmentVariable("NUQLA_DEMO_GEOCODING") == "true") real.Add("maps.googleapis.com");
        }
        if (Environment.GetEnvironmentVariable("NUQLA_DEMO_FIREBASE_FILE") is { Length: > 0 } firebase)
        {
            settings["Push__Enabled"] = "true"; settings["Push__FirebaseServiceAccountFile"] = firebase;
            real.UnionWith(["oauth2.googleapis.com", "fcm.googleapis.com"]);
        }
        // The key in the source signs nothing that a phone can reach.
        settings["Storage__SecretAccessKey"] = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        // The address the phones use. Files, reports and shared links live there too, or no phone could open them.
        var address = DemoFiles.PublicAddress();
        if (address is not null)
        {
            settings["Storage__Endpoint"] = settings["Reporting__PublicOrigin"] = address.GetLeftPart(UriPartial.Authority);
            settings["Safety__ShareUrl"] = new Uri(address, "/share").AbsoluteUri;
            settings["Promotions__InviteUrl"] = new Uri(address, "/invite/").AbsoluteUri;
        }
        await using var data = NpgsqlDataSource.Create(connection);
        await using var outside = await OutsideWorld.StartAsync(new()
        {
            Known = DemoWorld.Known, Folder = Path.Combine(folder, "files"), Real = real,
            Storage = new Uri(settings["Storage__Endpoint"]).Host, Picture = new DemoPapers(data).Picture,
        });
        settings["ConnectionStrings__Nuqla"] = connection; settings["AllowedHosts"] = "*";
        settings["MalwareScanner__Port"] = outside.ScannerPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (key, value) in settings) Environment.SetEnvironmentVariable(key, value);
        // A served demo follows the code: a newer build brings its schema changes to the data already there.
        var schema = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<NuqlaDbContext>();
        NuqlaDbContext.Configure(schema, connection);
        await using (var db = new NuqlaDbContext(schema.Options)) await DatabaseMigrator.MigrateAsync(db);
        await using var api = new Api(outside, null);
        if (everywhere) api.UseKestrel(k => k.ListenAnyIP(port)); else api.UseKestrel(port);
        api.StartServer();
        using var client = api.CreateDefaultClient();
        using var wire = new HttpClient(new OutsideWorld.Wire(outside));
        var engine = new DemoEngine(client, wire, outside, data, null, DateTimeOffset.MaxValue);
        var people = JsonSerializer.Deserialize<DemoPeople>(await File.ReadAllTextAsync(Path.Combine(folder, "people.json")))!;
        new DemoLife(engine, people).Start();
        await File.WriteAllTextAsync(Path.Combine(folder, "messages.txt"), outside.Address + "/sms/");
        Console.WriteLine($"Demo API: {api.ClientOptions.BaseAddress} for {address?.AbsoluteUri ?? "this computer only"}\nMessages: {outside.Address}/sms/+967...");
        var stop = new TaskCompletionSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
        using var term = System.Runtime.InteropServices.PosixSignalRegistration.Create(
            System.Runtime.InteropServices.PosixSignal.SIGTERM, e => { e.Cancel = true; stop.TrySetResult(); });
        await stop.Task;
        return 0;
    }

    private static async Task EmptyAsync(string connection)
    {
        var name = new NpgsqlConnectionStringBuilder(connection).Database!;
        await using var db = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connection) { Database = "postgres", Pooling = false }.ConnectionString);
        await db.OpenAsync();
        foreach (var sql in new[] { $"DROP DATABASE IF EXISTS {name} WITH (FORCE)", $"CREATE DATABASE {name}" })
        { await using var command = new NpgsqlCommand(sql, db); await command.ExecuteNonQueryAsync(); }
    }

    /// <summary>What --migrate, --apply-catalog and --bootstrap-admin do, at the first moment of the demo.</summary>
    private static async Task<(string Name, string Email, string Password, string Totp)[]> ProvisionAsync(Api api, string catalog, DemoClock clock)
    {
        await using (var outside = new NuqlaDbContext(Options())) await DatabaseMigrator.MigrateAsync(outside);
        await using (var db = new NuqlaDbContext(Options()))
            await CatalogProvisioning.ApplyAsync(db, CatalogFile.Parse(await File.ReadAllTextAsync(catalog)), DemoWorld.Cities.Select(c => c.Id).ToArray(), clock.GetUtcNow(), default);
        await using var scope = api.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>();
        var secrets = (SecretService)scope.ServiceProvider.GetRequiredService<ISecretService>();
        var permissions = OperationAuthorization.AllControlPermissions();
        // Settings that move money need two people who answer for every city.
        (string Name, string Email, string Password, string Totp)[] owners = [("مالك النظام التجريبي", "owner@nuqla.demo", Secret(), SecretService.NewTotpSecret()), ("شريك النظام التجريبي", "partner@nuqla.demo", Secret(), SecretService.NewTotpSecret())];
        foreach (var (name, email, password, totp) in owners)
        {
            var account = new UserAccount(Guid.NewGuid(), "admin:" + Guid.NewGuid().ToString("N")[..12], "control", clock.GetUtcNow());
            account.UpdateProfile(name, email, null); account.SetPermissions(permissions);
            database.Add(account); database.Add(new AdminCredential(account.Id, email, secrets.HashPassword(password), secrets.ProtectTotp(totp)));
            await StaffProvisioning.EnsureAsync(database, account, email, permissions, clock.GetUtcNow(), default);
            await database.SaveChangesAsync();
        }
        return owners;

        static Microsoft.EntityFrameworkCore.DbContextOptions<NuqlaDbContext> Options()
        {
            var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<NuqlaDbContext>();
            NuqlaDbContext.Configure(options, Environment.GetEnvironmentVariable("ConnectionStrings__Nuqla")!);
            return options.Options;
        }
    }

    public static string Secret() => "Demo-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));

    private sealed class Api(OutsideWorld outside, DemoClock? clock) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment("Testing").UseContentRoot(AppContext.BaseDirectory)
            .ConfigureTestServices(services =>
            {
                services.Configure<LoggerFilterOptions>(log => { log.Rules.Clear(); log.MinLevel = clock is null ? LogLevel.Warning : LogLevel.Error; });
                services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => new OutsideWorld.Wire(outside)));
                if (clock is null) services.AddSingleton<IStartupFilter>(new DemoFiles(outside));
                if (clock is not null) services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                // The owner's test server only: one known sign-in code (see DemoFixedCode).
                if (clock is null && Environment.GetEnvironmentVariable("NUQLA_DEMO_FIXED_CODE") is { } fixedCode)
                {
                    if (!DemoFixedCode.Valid(fixedCode)) throw new InvalidOperationException("NUQLA_DEMO_FIXED_CODE must be six digits.");
                    var secrets = services.Single(d => d.ServiceType == typeof(ISecretService));
                    services.Remove(secrets);
                    services.AddScoped(secrets.ImplementationType!);
                    services.AddScoped<ISecretService>(s => new DemoFixedCode((ISecretService)s.GetRequiredService(secrets.ImplementationType!), fixedCode));
                }
                // The limits count real minutes and real addresses. A month of people arrives here in minutes from one program.
                services.RemoveAll<Microsoft.Extensions.Options.IConfigureOptions<RateLimiterOptions>>();
                services.Configure<RateLimiterOptions>(limits =>
                {
                    foreach (var policy in new[] { "maps", "authentication" })
                        limits.AddPolicy(policy, _ => System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("demo"));
                });
            });
    }
}
