using System.Security.Claims;
using Nuqla.Api.Http;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Infrastructure.Finance;

namespace Nuqla.Api.Finance;

public static class CashEarningsRegistration
{
    public static IServiceCollection AddCashEarnings(this IServiceCollection services,CashEarningsPolicy policy)
    {
        policy.Validate();
        if(services.Any(d=>d.ServiceType==typeof(CashEarningsPolicy)||d.ServiceType==typeof(CashEarningsService)))
            throw new InvalidOperationException("Conflicting cash earnings policy.");
        services.AddSingleton(policy);
        services.AddScoped<CashEarningsService>();
        return services;
    }

    public static void MapCashEarnings(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(CashEarningsService)))
            throw new InvalidOperationException("Explicit reporting policy required.");
        app.MapGet("/api/v1/earnings",async(HttpContext c,DateTimeOffset? from,DateTimeOffset? to,
            CashEarningsService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ReadAsync(new AuthenticatedActor(c.ActorId(),
                Guid.Parse(c.User.FindFirstValue("sid")!),c.User.FindFirstValue(ClaimTypes.Role)!,[]),from,to,ct));
        }).ForOperation("getEarnings");
    }
}
