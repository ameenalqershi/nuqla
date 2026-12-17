using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Infrastructure.CaptainOnboarding;

namespace Nuqla.Api.CaptainOnboarding;

public static class CaptainDirectoryRegistration
{
    public static void MapCaptainDirectory(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/captains",async(HttpContext c,CaptainDirectoryService service,string? cursor,
            int? limit,Guid? cityId,string? availability,string? status,Guid? categoryId,
            string? documentStatus,string? query,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ListAsync(Actor(c),cursor,limit??25,
                new(cityId,availability,status,categoryId,documentStatus,query),ct));
        }).ForOperation("listCaptains");
        app.MapGet("/api/v1/captains/summary",async(HttpContext c,CaptainDirectoryService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.SummaryAsync(Actor(c),ct));
        }).ForOperation("getFleetManagementSummary");
        app.MapGet("/api/v1/vehicles/summary",async(HttpContext c,CaptainDirectoryService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.VehicleSummaryAsync(Actor(c),ct));
        }).ForOperation("getVehicleFleetSummary");
        app.MapGet("/api/v1/captains/{id:guid}",async(Guid id,HttpContext c,
            CaptainDirectoryService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var result=await service.GetAsync(Actor(c),id,ct);
            c.Response.Headers.ETag=$"\"{result.Captain.Version}\"";
            return Results.Ok(result);
        }).ForOperation("getCaptainById");
        app.MapGet("/api/v1/captains/{id:guid}/documents",async(Guid id,HttpContext c,
            CaptainDirectoryService service,string? cursor,int? limit,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var result=await service.ListDocumentsAsync(Actor(c),id,cursor,limit??25,ct);
            // Captain-wide evidence revision: changes with any submission or decision.
            c.Response.Headers.ETag=$"\"{result.ReviewVersion}\"";
            return Results.Ok(result.Page);
        }).ForOperation("listCaptainDocuments");
    }
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
}
