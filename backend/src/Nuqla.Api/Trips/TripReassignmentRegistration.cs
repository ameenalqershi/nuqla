using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

public static class TripReassignmentRegistration
{
    public static void MapVerifiedReassignment(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/trips/{id:guid}/reassign",async(Guid id,HttpContext c,JsonElement body,
            TripReassignmentService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var actor=new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
            var result=await service.ExecuteAsync(actor,id,c.Version(),c.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<TripReassignment>(body),ct);
            c.Response.Headers.ETag=$"\"{result.Version}\"";
            return Results.Ok(result);
        }).ForOperation("reassignTrip").RequireRateLimiting("maps");
    }
}
