using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Application.Geography;
using Nuqla.Contracts.V1;
namespace Nuqla.Infrastructure.Geography;

public sealed class GoogleLocationProvider(HttpClient http, IConfiguration configuration) : ILocationProvider
{
    private string Key => configuration["Maps:GoogleApiKey"] is { } key && !string.IsNullOrWhiteSpace(key)
        ? key : throw Unavailable();
    public async Task<AddressPage> SearchAsync(PlaceQuery query, string? cursor, int limit, CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            ["textQuery"] = query.Query, ["languageCode"] = "ar", ["regionCode"] = "YE",
            ["pageSize"] = Math.Min(limit, 20)
        };
        if (cursor is not null) body["pageToken"] = cursor;
        if (query.Near is not null) body["locationBias"] = new
        { circle = new { center = new { latitude = query.Near.Latitude, longitude = query.Near.Longitude }, radius = 30000 } };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchText")
        { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Goog-Api-Key", Key);
        request.Headers.Add("X-Goog-FieldMask", "places.id,places.displayName,places.formattedAddress,places.location,places.addressComponents,nextPageToken");
        using var document = await SendAsync(request, ct);
        return Parse(() =>
        {
            var root = document.RootElement;
            RequireObject(root);
            var items = new List<Address>();
            var ids = new HashSet<Guid>();
            if (root.TryGetProperty("places", out var places))
            {
                if (places.ValueKind != JsonValueKind.Array || places.GetArrayLength() > Math.Min(limit, 20))
                    throw Unavailable();
                foreach (var place in places.EnumerateArray())
                {
                    if (!InYemen(place, "addressComponents", "shortText")) continue;
                    var id = StableId(RequiredText(place, "id", 1024));
                    var location = place.GetProperty("location");
                    var address = new Address(id,
                        RequiredText(place.GetProperty("displayName"), "text", 2048),
                        RequiredText(place, "formattedAddress", 4096),
                        ReadPoint(location, "latitude", "longitude"));
                    if (!ids.Add(id)) throw Unavailable();
                    items.Add(address);
                }
            }
            string? next = null;
            if (root.TryGetProperty("nextPageToken", out var token))
            {
                if (token.ValueKind != JsonValueKind.String) throw Unavailable();
                next = token.GetString();
                if (string.IsNullOrWhiteSpace(next) || next.Length > 2048 || next == cursor)
                    throw Unavailable();
            }
            return new AddressPage(items, next);
        });
    }
    public async Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct)
    {
        var coordinates = string.Create(CultureInfo.InvariantCulture, $"{point.Latitude},{point.Longitude}");
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://maps.googleapis.com/maps/api/geocode/json?latlng={coordinates}&language=ar&key={Uri.EscapeDataString(Key)}");
        using var document = await SendAsync(request, ct);
        return Parse<Address?>(() =>
        {
            var root = document.RootElement;
            RequireObject(root);
            var status = RequiredText(root, "status", 100);
            if (status == "ZERO_RESULTS")
            {
                if (root.TryGetProperty("results", out var empty) &&
                    (empty.ValueKind != JsonValueKind.Array || empty.GetArrayLength() != 0))
                    throw Unavailable();
                return null;
            }
            if (status != "OK") throw Unavailable();
            var results = root.GetProperty("results");
            if (results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0 ||
                results.GetArrayLength() > 100) throw Unavailable();
            foreach (var place in results.EnumerateArray())
            {
                if (!InYemen(place, "address_components", "short_name")) continue;
                var address = RequiredText(place, "formatted_address", 4096);
                var location = place.GetProperty("geometry").GetProperty("location");
                return new Address(StableId(RequiredText(place, "place_id", 1024)), address, address,
                    ReadPoint(location, "lat", "lng"));
            }
            return null;
        });
    }

    private static T Parse<T>(Func<T> read)
    {
        try { return read(); }
        catch (KeyNotFoundException) { throw Unavailable(); }
        catch (InvalidOperationException) { throw Unavailable(); }
        catch (FormatException) { throw Unavailable(); }
        catch (ArgumentException) { throw Unavailable(); }
    }

    private static void RequireObject(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("error", out _))
            throw Unavailable();
    }

    private static string RequiredText(JsonElement element, string property, int maxLength)
    {
        var value = element.GetProperty(property);
        if (value.ValueKind != JsonValueKind.String) throw Unavailable();
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > maxLength) throw Unavailable();
        return text;
    }

    private static GeoPoint ReadPoint(JsonElement location, string latitude, string longitude)
    {
        var lat = location.GetProperty(latitude).GetDouble();
        var lon = location.GetProperty(longitude).GetDouble();
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || lat is < -90 or > 90 || lon is < -180 or > 180)
            throw Unavailable();
        return new GeoPoint(lat, lon);
    }
    private async Task<JsonDocument> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw Unavailable();
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        }
        catch (HttpRequestException) { throw Unavailable(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Unavailable(); }
        catch (JsonException) { throw Unavailable(); }
    }
    private static bool InYemen(JsonElement place, string components, string shortName)
    {
        if (place.ValueKind != JsonValueKind.Object) throw Unavailable();
        if (!place.TryGetProperty(components, out var values)) return false;
        if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() > 100)
            throw Unavailable();
        string? found = null;
        foreach (var component in values.EnumerateArray())
        {
            var types = component.GetProperty("types");
            if (types.ValueKind != JsonValueKind.Array) throw Unavailable();
            var isCountry = false;
            foreach (var type in types.EnumerateArray())
            {
                if (type.ValueKind != JsonValueKind.String) throw Unavailable();
                if (type.GetString() == "country") isCountry = true;
            }
            if (!isCountry) continue;
            var country = RequiredText(component, shortName, 2);
            if (country.Length != 2 || !country.All(c => c is >= 'A' and <= 'Z') ||
                (found is not null && country != found))
                throw Unavailable();
            found = country;
        }
        return found == "YE";
    }
    private static Guid StableId(string providerId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("google:" + providerId));
        bytes[6] = (byte)((bytes[6] & 0x0f) | 0x50); bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new Guid(bytes.AsSpan(0, 16), bigEndian: true);
    }
    private static AppFault Unavailable() => new(503, "maps_unavailable", "البحث عن المواقع غير متاح حاليًا؛ حاول مجددًا");
}
