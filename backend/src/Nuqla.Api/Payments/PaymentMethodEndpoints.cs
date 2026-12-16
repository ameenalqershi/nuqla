using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Infrastructure.Payments;

namespace Nuqla.Api.Payments;

public static class PaymentMethodEndpoints
{
    public static void MapCashPaymentMethods(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/payment-methods",async (HttpContext c,CashMethodCatalog catalog,string? cursor,int? limit,CancellationToken ct)=>
            Results.Ok(await catalog.ListAsync(new AuthenticatedActor(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
                c.User.FindFirstValue(ClaimTypes.Role)!,[]),cursor,limit??25,ct))).ForOperation("listPaymentMethods");
    }
}
