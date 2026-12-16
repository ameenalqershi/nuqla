using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Finance;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Finance;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Api.Finance;

/// <summary>Explicit bounded settlement reconciliation approval composition.
/// Generic approval routes in this qualification host support only this
/// proposal type. No direct settlement decision, collection or payout route.</summary>
public static class CashSettlementApprovalRegistration
{
    public static IServiceCollection AddCashSettlementApprovals(this IServiceCollection services,
        CashSettlementPolicy policy,TimeSpan lifetime)
    {
        policy.Validate();
        if(lifetime<TimeSpan.FromMinutes(1)||lifetime>TimeSpan.FromDays(7)||
            services.Any(s=>s.ServiceType==typeof(CashSettlementPolicy)||
                s.ServiceType==typeof(CashSettlementDraftService)||s.ServiceType==typeof(CashSettlementApprovalService)))
            throw new ArgumentException("Explicit nonconflicting cash approval policy required.");
        services.AddSingleton(policy);
        services.AddScoped<CashSettlementDraftService>();
        services.AddScoped(s=>new CashSettlementApprovalService(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<TimeProvider>(),policy,lifetime));
        return services;
    }

    public static void MapCashSettlementApprovals(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(CashSettlementApprovalService)))
            throw new InvalidOperationException("Explicit cash approval composition required.");
        app.MapGet("/api/v1/settlements",async(HttpContext c,string? cursor,int? limit,
            CashSettlementDraftService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ListAsync(Actor(c),cursor,limit??25,ct));
        }).ForOperation("listSettlements");
        app.MapGet("/api/v1/approvals",async(HttpContext c,string? cursor,int? limit,
            CashSettlementApprovalService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ListAsync(Actor(c),cursor,limit??25,ct));
        }).ForOperation("listApprovals");
        app.MapGet("/api/v1/settlements/{id:guid}",async(Guid id,HttpContext c,CashSettlementDraftService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.GetAsync(Actor(c),id,ct));
        }).ForOperation("getSettlement");
        app.MapPost("/api/v1/settlements/{id:guid}/approval-requests",async(Guid id,HttpContext c,JsonElement body,
            CashSettlementApprovalService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Versioned(c,await service.RequestAsync(Actor(c),id,c.Version(),
                c.Request.Headers["Idempotency-Key"].ToString(),RequestContracts.Decode<SettlementDecision>(body),ct));
        }).ForOperation("requestSettlementApproval");
        app.MapGet("/api/v1/approvals/{id:guid}",async(Guid id,HttpContext c,CashSettlementApprovalService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Versioned(c,await service.GetAsync(Actor(c),id,ct));
        }).ForOperation("getApproval");
        app.MapPost("/api/v1/approvals/{id:guid}/decision",async(Guid id,HttpContext c,JsonElement body,
            CashSettlementApprovalService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Versioned(c,await service.DecideAsync(Actor(c),id,c.Version(),
                c.Request.Headers["Idempotency-Key"].ToString(),RequestContracts.Decode<ApprovalConfirmation>(body),ct));
        }).ForOperation("decideApproval");
    }
    private static IResult Versioned(HttpContext c,Approval a)
    {c.Response.Headers.ETag=$"\"{a.Version}\"";return Results.Ok(a);}
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
}
