using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.IntegrationTests.AdversarialOperations;

[assembly: HostingStartup(typeof(PairedRequestEvidence))]

namespace Nuqla.IntegrationTests.AdversarialOperations;

/// <summary>
/// Sends one deliberately broken version of a genuine, structurally valid integration request
/// just before the original request, using the same TestServer, identity, resource IDs and database.
/// Runs in a separate CI job: an incorrectly accepted mutant may change state and fail the journey.
/// </summary>
public sealed class PairedRequestEvidence : IHostingStartup
{
    private const string Marker = "X-Nuqla-Test-Preflight";
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static readonly object Gate = new();
    private static readonly HashSet<string> RateLimited = new(StringComparer.Ordinal)
    {
        "requestDeletionChallenge", "requestDeletion", "requestPhoneChange", "confirmPhoneChange", "getTripStartCode",
        "acceptOffer", "bookTrip", "listDispatchCandidates", "reassignTrip", "updateLocation", "shareTrip", "searchLocations",
        "reverseGeocode", "getFleetSnapshot", "getDemandMap", "listCaptainLocations", "getMapContext", "getTripRoute", "quoteFare", "quoteFareOptions"
    };
    private static readonly ConcurrentDictionary<string, int> Attempts = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, byte> HasSuccessfulControl = new(StringComparer.Ordinal);
    private static readonly (OperationSpec Op, Regex Regex)[] Routes = OperationSpec.All
        .OrderBy(o => o.Route.Count(c => c == '{'))
        .Select(o => (o, new Regex("^" + Regex.Replace(Regex.Escape(o.Route), @"\\\{[^}]+}", "[^/]+") + "$",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))).ToArray();

    private sealed record Probe(string Name, string? Body, string? RemoveHeader, string? InvalidHeader, string? Query = null);
    private sealed record Result(string Operation, string Area, string Probe, int MutantStatus, int OriginalStatus, string Outcome);
    public void Configure(IWebHostBuilder builder)
    {
        if (Environment.GetEnvironmentVariable("NUQLA_ADVERSARIAL_PAIRED") is { Length: > 0 } file)
            builder.ConfigureServices(s => s.AddTransient<IStartupFilter>(_ => new Capture(file)));
    }

    private sealed class Capture(string file) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, invoke) =>
            {
                if (context.Request.Headers.ContainsKey(Marker) || !context.Request.Path.StartsWithSegments("/api/v1") ||
                    context.RequestServices.GetService<IServer>() is not TestServer server) { await invoke(); return; }
                var request = context.Request;
                var op = Routes.FirstOrDefault(r => r.Op.Method == request.Method && r.Regex.IsMatch(request.Path.Value ?? "")).Op;
                if (op is null || op.Anonymous || RateLimited.Contains(op.Id) || op.Route.StartsWith("/api/v1/auth/", StringComparison.Ordinal)) { await invoke(); return; }
                // Only known legitimate roles, using actual persisted sessions. Public OTP and rate-limited
                // maps are left to the standalone matrix, to avoid poisoning other tests' rate limits.
                var authorization = request.Headers.Authorization.ToString();
                if (!AuthenticationHeaderValue.TryParse(authorization, out var auth) || auth.Scheme != "Bearer" ||
                    string.IsNullOrWhiteSpace(auth.Parameter))
                { await invoke(); return; }
                AuthenticatedActor? active;
                await using (var authScope = context.RequestServices.CreateAsyncScope())
                {
                    if (authScope.ServiceProvider.GetService<SessionService>() is not { } sessions) { await invoke(); return; }
                    try { active = await sessions.AuthenticateAsync(auth.Parameter, context.RequestAborted); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { await invoke(); return; }
                }
                if (active == null || !op.Roles.Contains(active.Role) ||
                    (active.Role == "control" && (!op.Definition.TryGetProperty("x-control-permission", out var perm) ||
                        !active.Permissions.Contains(perm.GetString()!)))) { await invoke(); return; }

                string? body = null;
                var probes = new List<Probe>();
                if (op.Body)
                {
                    if (!(request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) ?? false) ||
                        request.ContentLength is > 65536) { await invoke(); return; }
                    request.EnableBuffering();
                    using (var read = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true))
                        body = await read.ReadToEndAsync(context.RequestAborted);
                    request.Body.Position = 0;
                    bool validBody = false;
                    try
                    {
                        using var doc = JsonDocument.Parse(body);
                        validBody = Wire.Validate(op.BodySchema!, doc.RootElement).Count == 0 &&
                            doc.RootElement.ValueKind == JsonValueKind.Object;
                        if (validBody)
                        {
                            var members = doc.RootElement.EnumerateObject().Select(p => JsonSerializer.Serialize(p.Name) + ":" + p.Value.GetRawText()).ToList();
                            members.Add("\"__nuqla_adversarial_extra\":true");
                            probes.Add(new("real-body-unknown-member", "{" + string.Join(",", members) + "}", null, null));
                        }
                    }
                    catch (JsonException) { }
                    if (!validBody) { await invoke(); return; }
                }
                if (op.Requires("Idempotency-Key"))
                {
                    var value = request.Headers["Idempotency-Key"].ToString();
                    if (value.Length is < 16 or > 128) { await invoke(); return; }
                    probes.Add(new("real-request-without-idempotency", body, "Idempotency-Key", null));
                }
                if (op.Requires("If-Match"))
                {
                    var version = request.Headers.IfMatch.ToString().Trim('"');
                    if (!long.TryParse(version, out var v) || v < 1) { await invoke(); return; }
                    probes.Add(new("real-request-invalid-version", body, null, "If-Match"));
                }
                if (op.Parameters.Any(p => p.GetProperty("in").GetString() == "query" && p.GetProperty("name").GetString() == "limit"))
                {
                    var query = string.Join("&", request.Query.Where(p => p.Key != "limit").SelectMany(p =>
                        p.Value.Select(v => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(v ?? ""))));
                    probes.Add(new("real-query-out-of-range", body, null, null, "?" + (query.Length == 0 ? "" : query + "&") + "limit=101"));
                }
                var taken = new List<(Probe Probe, int Status)>();
                using var client = server.CreateClient();
                foreach (var probe in probes)
                {
                    var key = op.Id + ":" + probe.Name;
                    if (HasSuccessfulControl.ContainsKey(key) || Attempts.AddOrUpdate(key, 1, (_, n) => n + 1) > 12) continue;
                    using var mutant = new HttpRequestMessage(new HttpMethod(op.Method),
                        request.PathBase.Value + request.Path.Value + (probe.Query ?? request.QueryString.Value ?? ""));
                    foreach (var header in request.Headers)
                    {
                        if (header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase) ||
                            header.Key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase) ||
                            header.Key.Equals(probe.RemoveHeader, StringComparison.OrdinalIgnoreCase) ||
                            header.Key.Equals(probe.InvalidHeader, StringComparison.OrdinalIgnoreCase)) continue;
                        mutant.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
                    }
                    if (probe.InvalidHeader != null) mutant.Headers.TryAddWithoutValidation(probe.InvalidHeader, "0");
                    mutant.Headers.Add(Marker, "1");
                    if (probe.Body != null) mutant.Content = new StringContent(probe.Body, Encoding.UTF8, "application/json");
                    using var response = await client.SendAsync(mutant, context.RequestAborted);
                    var status = (int)response.StatusCode;
                    taken.Add((probe, status));
                    // If a bad write succeeded, avoid additional mutations before the original request.
                    if (status is >= 200 and < 300 && op.Method != "GET") break;
                }
                bool completed = false;
                try { await invoke(); completed = true; }
                finally
                {
                    var original = completed ? context.Response.StatusCode : 0;
                    var control = original is >= 200 and < 300;
                    var results = taken.Select(t =>
                    {
                        var key = op.Id + ":" + t.Probe.Name;
                        if (control) HasSuccessfulControl.TryAdd(key, 0);
                        var outcome = t.Status is >= 200 and < 300 ? (control ? "failed" : "accepted-control-not-successful") :
                            t.Status >= 500 && t.Status != 503 ? (control ? "failed" : "server-error-control-not-successful") :
                            control && (t.Status is 400 or 422) ? "passed" : "inconclusive";
                        return new Result(op.Id, op.Area, t.Probe.Name, t.Status, original, outcome);
                    }).ToArray();
                    lock (Gate) File.AppendAllLines(file, results.Select(x => JsonSerializer.Serialize(x)));
                }
            });
            next(app);
        };
    }
}
