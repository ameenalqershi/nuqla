using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Places;
using Nuqla.Contracts.V1;
namespace Nuqla.Api.Places;

public static class PlaceEndpoints
{
    public static void MapPlaces(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/me/places", async (HttpContext c, PlaceService s, string? cursor, int? limit, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(c.ActorId(), cursor, limit ?? 25, ct))).ForOperation("listPlaces");
        app.MapPost("/api/v1/me/places", async (JsonElement body, HttpContext c, PlaceService s, CancellationToken ct) =>
            Versioned(c, await s.SaveAsync(c.ActorId(), RequestContracts.Decode<SavePlace>(body), c.Request.Headers["Idempotency-Key"].ToString(), ct))).ForOperation("savePlace");
        app.MapPut("/api/v1/me/places/{id}", async (Guid id, JsonElement body, HttpContext c, PlaceService s, CancellationToken ct) =>
            Versioned(c, await s.UpdateAsync(c.ActorId(), id, RequestContracts.Decode<SavePlace>(body), c.Version(), ct))).ForOperation("updatePlace");
        app.MapDelete("/api/v1/me/places/{id}", async (Guid id, HttpContext c, PlaceService s, CancellationToken ct) =>
        { await s.DeleteAsync(c.ActorId(), id, c.Version(), ct); return Results.NoContent(); }).ForOperation("deletePlace");
    }
    private static IResult Versioned(HttpContext c, SavedPlace place)
    { c.Response.Headers.ETag = $"\"{place.Version}\""; return Results.Ok(place); }
}
