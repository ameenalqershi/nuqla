using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Infrastructure.Trips;

namespace Nuqla.Api.Trips;

public static class CashConfirmationEndpoints
{
    public static void MapCashConfirmation(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/trips/{id:guid}/cash-confirmation",async(Guid id,HttpContext c,CashConfirmationService service,CancellationToken ct)=>
            Results.Ok(await service.ConfirmAsync(new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,[]),id,c.Version(),c.Request.Headers["Idempotency-Key"].ToString(),ct)))
            .ForOperation("confirmCashReceipt");
    }
}
