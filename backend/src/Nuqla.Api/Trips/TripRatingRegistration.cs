using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

public static class TripRatingRegistration
{
    public static IServiceCollection AddCashTripRatings(this IServiceCollection services)
    {
        services.AddScoped<TripRatingService>();
        return services;
    }

    public static void MapCashTripRatings(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/trips/{id:guid}/rating",async(Guid id,HttpContext c,JsonElement body,
            TripRatingService ratings,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await ratings.RateAsync(Actor(c),id,c.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<TripRating>(body),ct));
        }).ForOperation("rateTrip");
        app.MapGet("/api/v1/captains/me/ratings",async(HttpContext c,TripRatingService ratings,
            string? cursor,int? limit,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await ratings.ListAsync(Actor(c),cursor,limit??25,ct));
        }).ForOperation("listReceivedRatings");
    }
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,[]);
}
