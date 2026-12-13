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
    private string Key => configuration["Maps:GoogleApiKey"] is { Length: > 0 } key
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
        var root = document.RootElement;
        var items = new List<Address>();
        if (root.TryGetProperty("places", out var places))
            foreach (var place in places.EnumerateArray())
            {
                if (!InYemen(place, "addressComponents", "shortText")) continue;
                var location = place.GetProperty("location");
                items.Add(new Address(StableId(place.GetProperty("id").GetString()!),
                    place.GetProperty("displayName").GetProperty("text").GetString()!,
                    place.GetProperty("formattedAddress").GetString()!,
                    new GeoPoint(location.GetProperty("latitude").GetDouble(), location.GetProperty("longitude").GetDouble())));
            }
        return new AddressPage(items, root.TryGetProperty("nextPageToken", out var token) ? token.GetString() : null);
    }
    public async Task<Address?> ReverseAsync(GeoPoint point, CancellationToken ct)
    {
        var coordinates = string.Create(CultureInfo.InvariantCulture, $"{point.Latitude},{point.Longitude}");
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://maps.googleapis.com/maps/api/geocode/json?latlng={coordinates}&language=ar&key={Uri.EscapeDataString(Key)}");
        using var document = await SendAsync(request, ct);
        var root = document.RootElement;
        var status = root.GetProperty("status").GetString();
        if (status == "ZERO_RESULTS") return null;
        if (status != "OK") throw Unavailable();
        foreach (var place in root.GetProperty("results").EnumerateArray())
        {
            if (!InYemen(place, "address_components", "short_name")) continue;
            var address = place.GetProperty("formatted_address").GetString()!;
            var location = place.GetProperty("geometry").GetProperty("location");
            return new Address(StableId(place.GetProperty("place_id").GetString()!), address, address,
                new GeoPoint(location.GetProperty("lat").GetDouble(), location.GetProperty("lng").GetDouble()));
        }
        return null;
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
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw Unavailable(); }
        catch (JsonException) { throw Unavailable(); }
    }
    private static bool InYemen(JsonElement place, string components, string shortName) =>
        place.TryGetProperty(components, out var values) && values.EnumerateArray().Any(c =>
            c.GetProperty("types").EnumerateArray().Any(t => t.GetString() == "country") &&
            c.TryGetProperty(shortName, out var country) && country.GetString() == "YE");
    private static Guid StableId(string providerId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("google:" + providerId));
        bytes[6] = (byte)((bytes[6] & 0x0f) | 0x50); bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new Guid(bytes.AsSpan(0, 16), bigEndian: true);
    }
    private static AppFault Unavailable() => new(503, "maps_unavailable", "البحث عن المواقع غير متاح حاليًا؛ حاول مجددًا");
}
