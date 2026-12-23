using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>The companies NUQLA talks to, speaking their real formats, so every adapter of ours runs.
/// Any address it does not know fails: no test may reach the internet.</summary>
public sealed class OutsideWorld : IAsyncDisposable
{
    public const string StorageHost = "storage.live.test";
    private readonly ConcurrentDictionary<string, string> messages = new();
    private readonly ConcurrentDictionary<string, (byte[] Bytes, string Type)> files = new();
    private readonly TcpListener scanner = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopping = new();
    private WebApplication? web;

    public string Address { get; private set; } = "";
    /// <summary>The places the map company knows. The demo data gives it more of them.</summary>
    public IReadOnlyList<(string Id, string Name, string Address, double Lat, double Lng)> Known { get; init; } = Wire.Known;
    /// <summary>Where uploaded files are kept; without it they live as long as this program.</summary>
    public string? Folder { get; init; }
    /// <summary>The host of the signed addresses. A served demo uses its own public one, so the phones reach the files.</summary>
    public string Storage { get; init; } = StorageHost;
    /// <summary>A better picture for a stored file, given its key. Set by the served demo.</summary>
    public Func<string, byte[]?>? Picture { get; set; }
    /// <summary>Hosts answered by the real companies instead of this world: a served demo given the owner's keys.
    /// Never set by the tests.</summary>
    public IReadOnlySet<string> Real { get; init; } = new HashSet<string>();
    private static readonly HttpMessageInvoker Internet = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
    public string? Message(string phone) => messages.TryGetValue(phone, out var text) ? text : null;
    public int ScannerPort => ((IPEndPoint)scanner.LocalEndpoint).Port;
    /// <summary>Moves the server's clock forward and runs the jobs that would run by then. Set by the live host.</summary>
    public Func<TimeSpan, CancellationToken, Task<(int Settlements, int Risks)>>? Advance { get; set; }

    public static Task<OutsideWorld> StartAsync() => StartAsync(new());

    public static async Task<OutsideWorld> StartAsync(OutsideWorld world)
    {
        world.scanner.Start();
        _ = world.ScanAsync();
        var builder = WebApplication.CreateEmptyBuilder(new());
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        builder.Services.AddRoutingCore();
        var app = world.web = builder.Build();
        app.UseRouting();
        // What the phone reads: its own messages.
        app.MapGet("/sms/{phone}", (string phone) => world.messages.TryGetValue(phone, out var text)
            ? Results.Text(text) : Results.NotFound());
        // Time the tests cannot wait for: this week ends, and its settlements are prepared.
        app.MapPost("/clock/{seconds:long}", async (long seconds, CancellationToken ct) =>
        {
            if (world.Advance is not { } advance) return Results.NotFound();
            try
            {
                var (settlements, risks) = await advance(TimeSpan.FromSeconds(seconds), ct);
                return Results.Json(new { settlements, risks });
            }
            catch (Exception e) when (e is not OperationCanceledException) { return Results.Text(e.ToString(), statusCode: 500); }
        });
        // What the phone sends to and reads from private storage with a signed address.
        app.Map("/storage/{**key}", async (string key, HttpContext c) =>
        {
            using var body = new MemoryStream();
            await c.Request.Body.CopyToAsync(body);
            var (status, bytes, type) = world.Store(c.Request.Method, "/" + key, c.Request.QueryString.Value ?? "", body.ToArray(),
                c.Request.ContentType ?? "", c.Request.Headers["x-amz-checksum-sha256"]);
            c.Response.StatusCode = (int)status;
            if (type.Length > 0) c.Response.ContentType = type;
            await c.Response.Body.WriteAsync(bytes);
        });
        await app.StartAsync();
        world.Address = app.Urls.Single();
        return world;
    }

    public async ValueTask DisposeAsync()
    {
        stopping.Cancel();
        scanner.Stop();
        if (web is not null) await web.DisposeAsync();
    }

    internal (HttpStatusCode Status, byte[] Bytes, string Type) Store(string method, string path, string query, byte[] body, string type, string? checksum)
    {
        // A signed address is the only credential storage accepts.
        if (!query.Contains("X-Amz-Signature=", StringComparison.Ordinal)) return (HttpStatusCode.Forbidden, [], "");
        switch (method)
        {
            case "PUT":
                if (checksum is { Length: > 0 } && checksum != Convert.ToBase64String(SHA256.HashData(body))) return (HttpStatusCode.BadRequest, [], "");
                files[path] = (body, type);
                if (Folder is not null) File.WriteAllBytes(Kept(path), [.. System.Text.Encoding.UTF8.GetBytes(type + "\n"), .. body]);
                return (HttpStatusCode.OK, [], "");
            case "GET":
                if (Picture?.Invoke(path) is { } picture) return (HttpStatusCode.OK, picture, "image/png");
                if (files.TryGetValue(path, out var file)) return (HttpStatusCode.OK, file.Bytes, file.Type);
                if (Folder is null || !File.Exists(Kept(path))) return (HttpStatusCode.NotFound, [], "");
                var kept = File.ReadAllBytes(Kept(path));
                var line = Array.IndexOf(kept, (byte)'\n');
                return (HttpStatusCode.OK, kept[(line + 1)..], System.Text.Encoding.UTF8.GetString(kept, 0, line));
            case "DELETE":
                files.TryRemove(path, out _);
                if (Folder is not null) File.Delete(Kept(path));
                return (HttpStatusCode.NoContent, [], "");
            default: return (HttpStatusCode.MethodNotAllowed, [], "");
        }
    }

    private string Kept(string path) => Path.Combine(Folder!, Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path))));

    /// <summary>clamd's INSTREAM protocol. The EICAR test text is the one known virus.</summary>
    private async Task ScanAsync()
    {
        while (!stopping.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await scanner.AcceptTcpClientAsync(stopping.Token); }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { return; }
            _ = Task.Run(async () =>
            {
                using var connection = client;
                var stream = client.GetStream();
                await stream.ReadExactlyAsync(new byte["zINSTREAM\0".Length]);
                using var content = new MemoryStream();
                var length = new byte[4];
                while (true)
                {
                    await stream.ReadExactlyAsync(length);
                    var size = BinaryPrimitives.ReadInt32BigEndian(length);
                    if (size == 0) break;
                    var chunk = new byte[size];
                    await stream.ReadExactlyAsync(chunk);
                    content.Write(chunk);
                }
                var virus = content.ToArray().AsSpan().IndexOf("EICAR-STANDARD-ANTIVIRUS-TEST-FILE"u8) >= 0;
                await stream.WriteAsync(virus ? "stream: Eicar-Test FOUND\0"u8.ToArray() : "stream: OK\0"u8.ToArray());
            });
        }
    }

    /// <summary>Every request the API sends out ends here.</summary>
    public sealed class Wire(OutsideWorld world) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!;
            if (world.Real.Contains(url.Host)) return await Internet.SendAsync(request, ct);
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(ct);
            switch (url.Host)
            {
                case "api.twilio.com":
                    var form = HttpUtility.ParseQueryString(System.Text.Encoding.UTF8.GetString(body));
                    world.messages[form["To"]!] = form["Body"]!;
                    return new(HttpStatusCode.Created) { Content = new StringContent("{}") };
                case var host when host == world.Storage:
                    var checksum = request.Headers.TryGetValues("x-amz-checksum-sha256", out var sums) ? sums.First() : null;
                    var (status, bytes, type) = world.Store(request.Method.Method, url.AbsolutePath, url.Query, body,
                        request.Content?.Headers.ContentType?.ToString() ?? "", checksum);
                    var reply = new HttpResponseMessage(status) { Content = new ByteArrayContent(bytes) };
                    if (type.Length > 0) reply.Content.Headers.ContentType = new(type);
                    return reply;
                case "routes.googleapis.com": return Json(Route(JsonDocument.Parse(body).RootElement, ReferenceEquals(world.Known, Known)));
                case "places.googleapis.com": return Json(Places(world.Known, JsonDocument.Parse(body).RootElement.GetProperty("textQuery").GetString()!));
                case "maps.googleapis.com": return Json(Geocode(world.Known, HttpUtility.ParseQueryString(url.Query)["latlng"]!));
                default: throw new HttpRequestException($"The live tests know no company at {url.Host}.");
            }
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

        /// <summary>A straight road driven at 36 km/h, with a point every 50 metres or so.</summary>
        /// <remarks>The demo drives along the real streets of its cities instead.</remarks>
        private static object Route(JsonElement body, bool straight)
        {
            static (double Lat, double Lng) Point(JsonElement e)
            {
                var p = e.GetProperty("location").GetProperty("latLng");
                return (p.GetProperty("latitude").GetDouble(), p.GetProperty("longitude").GetDouble());
            }
            var (from, to) = (Point(body.GetProperty("origin")), Point(body.GetProperty("destination")));
            if (!straight && Demo.DemoStreets.Route(from, to) is { } road)
                return new
                {
                    routes = new[] { new { distanceMeters = road.Meters, duration = $"{road.Seconds}s", polyline = new { geoJsonLinestring = new
                    {
                        type = "LineString", coordinates = road.Points.Select(p => new[] { p.Lng, p.Lat }),
                    } } } },
                };
            const double radius = 6371000, degree = Math.PI / 180;
            var a = Math.Pow(Math.Sin((to.Lat - from.Lat) * degree / 2), 2) + Math.Cos(from.Lat * degree) * Math.Cos(to.Lat * degree) *
                Math.Pow(Math.Sin((to.Lng - from.Lng) * degree / 2), 2);
            var meters = Math.Max(1, (long)(2 * radius * Math.Asin(Math.Sqrt(a))));
            var steps = (int)Math.Clamp(meters / 50, 1, 500);
            // Google never returns a line of one repeated point.
            if (from == to) to = (to.Lat + 0.00001, to.Lng);
            return new
            {
                routes = new[] { new { distanceMeters = meters, duration = $"{Math.Max(1, meters / 10)}s", polyline = new { geoJsonLinestring = new
                {
                    type = "LineString",
                    coordinates = Enumerable.Range(0, steps + 1).Select(i => new[]
                        { from.Lng + (to.Lng - from.Lng) * i / steps, from.Lat + (to.Lat - from.Lat) * i / steps }),
                } } } },
            };
        }

        internal static readonly (string Id, string Name, string Address, double Lat, double Lng)[] Known =
        [
            ("live-tahrir", "ميدان التحرير", "ميدان التحرير، صنعاء", 15.3540, 44.2060),
            ("live-bab-yemen", "باب اليمن", "باب اليمن، صنعاء القديمة", 15.3475, 44.2140),
            ("live-outside", "مدينة عدن", "كريتر، عدن", 12.7855, 45.0187),
        ];

        private static object Places(IReadOnlyList<(string Id, string Name, string Address, double Lat, double Lng)> known, string query) => new
        {
            places = known.Where(p => p.Name.Contains(query) || p.Address.Contains(query)).Select(p => new
            {
                id = p.Id, displayName = new { text = p.Name }, formattedAddress = p.Address,
                location = new { latitude = p.Lat, longitude = p.Lng },
                addressComponents = new[] { new { shortText = "YE", types = new[] { "country" } } },
            }),
        };

        private static object Geocode(IReadOnlyList<(string Id, string Name, string Address, double Lat, double Lng)> known, string at)
        {
            var point = at.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            var address = ReferenceEquals(known, Known) ? "شارع الزبيري، صنعاء"
                : known.MinBy(p => Math.Pow(p.Lat - point[0], 2) + Math.Pow(p.Lng - point[1], 2)).Address;
            return new
            {
                status = "OK",
                results = new[] { new
                {
                    place_id = "live-point-" + at, formatted_address = address,
                    geometry = new { location = new { lat = point[0], lng = point[1] } },
                    address_components = new[] { new { short_name = "YE", types = new[] { "country" } } },
                } },
            };
        }
    }
}
