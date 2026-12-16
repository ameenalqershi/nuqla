using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.Api.Wallets;

public static class WalletEndpoints
{
    public static void MapWalletReads(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/wallet",async (HttpContext c,WalletReadService service,CancellationToken ct)=>
        {
            var wallet=await service.GetAsync(Actor(c),ct);
            c.Response.Headers.ETag=$"\"{wallet.Version}\"";
            return Results.Ok(wallet);
        }).ForOperation("getWallet");
        app.MapGet("/api/v1/wallet/entries",async (HttpContext c,WalletReadService service,string? cursor,int? limit,CancellationToken ct)=>
            Results.Ok(await service.ListAsync(Actor(c),cursor,limit??25,ct))).ForOperation("listLedgerEntries");
    }
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(x=>x.Value).ToArray());
}
