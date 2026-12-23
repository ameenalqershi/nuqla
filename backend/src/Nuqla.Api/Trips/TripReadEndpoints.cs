using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

public static class TripReadEndpoints
{
    // Explicit qualification route. Do not advertise before original
    // receipt screen and approved cash policy are qualified.
    public static void MapCashTripReceipt(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/trips/{id:guid}/receipt",async(Guid id,HttpContext c,TripReadService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.GetCashReceiptAsync(Actor(c),id,ct));
        }).ForOperation("getReceipt");
        app.MapGet("/api/v1/trips/{id:guid}/financial-summary",async(Guid id,HttpContext c,TripReadService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.GetFinancialSummaryAsync(Actor(c),id,ct));
        }).ForOperation("getTripFinancialSummary");
    }

    public static void MapTripCollection(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/trips",async(HttpContext c,TripReadService service,string? cursor,int? limit,
            string? status,DateTimeOffset? from,DateTimeOffset? to,Guid? cityId,Guid? categoryId,
            Guid? paymentMethodId,Guid? riderId,Guid? captainId,string? query,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ListAsync(Actor(c),cursor,limit??25,status,from,to,cityId,categoryId,
                paymentMethodId,riderId,captainId,query,ct));
        }).ForOperation("listTrips");
    }

    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());

    public static void MapTripRead(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/trips/{id:guid}",async(Guid id,HttpContext c,TripReadService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var trip=await service.GetAsync(Actor(c),id,ct);
            c.Response.Headers.ETag=$"\"{trip.Version}\"";
            return Results.Ok(trip);
        }).ForOperation("getTrip");
    }

    /// <summary>The history of a trip for staff, and the number to call while it runs.</summary>
    public static void MapTripFollowUp(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/trips/{id:guid}/events",async(Guid id,HttpContext c,string? cursor,int? limit,TripReadService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.EventsAsync(Actor(c),id,cursor,limit??25,ct));
        }).ForOperation("getTripEvents");
        app.MapPost("/api/v1/trips/{id:guid}/contact",async(Guid id,HttpContext c,System.Text.Json.JsonElement body,TripContactService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.OpenAsync(Actor(c),id,c.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<ContactTarget>(body),ct));
        }).ForOperation("createTripContact");
    }
}
