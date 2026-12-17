using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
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
            var actor=new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
            return Results.Ok(await service.GetCashReceiptAsync(actor,id,ct));
        }).ForOperation("getReceipt");
        app.MapGet("/api/v1/trips/{id:guid}/financial-summary",async(Guid id,HttpContext c,TripReadService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var actor=new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
            return Results.Ok(await service.GetFinancialSummaryAsync(actor,id,ct));
        }).ForOperation("getTripFinancialSummary");
    }

    public static void MapTripCollection(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/trips",async(HttpContext c,TripReadService service,string? cursor,int? limit,
            string? status,DateTimeOffset? from,DateTimeOffset? to,Guid? cityId,Guid? categoryId,
            Guid? paymentMethodId,Guid? riderId,Guid? captainId,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var actor=new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
            return Results.Ok(await service.ListAsync(actor,cursor,limit??25,status,from,to,cityId,categoryId,
                paymentMethodId,riderId,captainId,ct));
        }).ForOperation("listTrips");
    }

    public static void MapTripRead(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/trips/{id:guid}",async(Guid id,HttpContext c,TripReadService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var trip=await service.GetAsync(new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray()),id,ct);
            c.Response.Headers.ETag=$"\"{trip.Version}\"";
            return Results.Ok(trip);
        }).ForOperation("getTrip");
    }
}
