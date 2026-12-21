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
/// proposal type. A settlement decision records the captain's payment of an
/// approved settlement; there is no payout route.</summary>
public static class CashSettlementApprovalRegistration
{
    public static IServiceCollection AddCashSettlementApprovals(this IServiceCollection services,
        CashSettlementPolicy policy,TimeSpan lifetime,CashCollectionChannels? channels=null)
    {
        policy.Validate();
        if(lifetime<TimeSpan.FromMinutes(1)||lifetime>TimeSpan.FromDays(7)||
            services.Any(s=>s.ServiceType==typeof(CashSettlementPolicy)||
                s.ServiceType==typeof(CashSettlementDraftService)||s.ServiceType==typeof(CashSettlementApprovalService)))
            throw new ArgumentException("Explicit nonconflicting cash approval policy required.");
        services.AddSingleton(policy);
        services.AddSingleton(channels??CashCollectionChannels.None);
        services.AddScoped<CashSettlementDraftService>();
        services.AddScoped(s=>new CashSettlementApprovalService(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<TimeProvider>(),policy,lifetime));
        return services;
    }

    public static void MapCashSettlementApprovals(this IEndpointRouteBuilder app)
    {
        if(!app.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(CashSettlementApprovalService)))
            throw new InvalidOperationException("Explicit cash approval composition required.");
        app.MapGet("/api/v1/settlements",async(HttpContext c,string? cursor,int? limit,string? status,Guid? captainId,
            CashSettlementDraftService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            return Results.Ok(await service.ListAsync(Actor(c),cursor,limit??25,status,captainId,ct));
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
        app.MapPost("/api/v1/settlements/{id:guid}/decision",async(Guid id,HttpContext c,JsonElement body,
            CashSettlementDraftService service,CancellationToken ct)=>
        {
            c.Response.Headers.CacheControl="no-store";
            var settlement=await service.CollectAsync(Actor(c),id,c.Version(),c.Request.Headers["Idempotency-Key"].ToString(),
                RequestContracts.Decode<SettlementDecision>(body),ct);
            c.Response.Headers.ETag=$"\"{settlement.Version}\"";
            return Results.Ok(settlement);
        }).ForOperation("decideSettlement");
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
    /// <summary>Closes each settlement week without anyone asking for it.</summary>
    public static IServiceCollection AddCashSettlementCycle(this IServiceCollection services,CashSettlementWeek week,bool worker)
    {
        services.AddSingleton(week);
        services.AddScoped<CashSettlementCycleService>();
        if(worker)services.AddHostedService<CashSettlementCycleWorker>();
        return services;
    }

    private static IResult Versioned(HttpContext c,Approval a)
    {c.Response.Headers.ETag=$"\"{a.Version}\"";return Results.Ok(a);}
    private static AuthenticatedActor Actor(HttpContext c)=>new(c.ActorId(),Guid.Parse(c.User.FindFirstValue("sid")!),
        c.User.FindFirstValue(ClaimTypes.Role)!,c.User.FindAll("permission").Select(p=>p.Value).ToArray());
}

internal sealed class CashSettlementCycleWorker(IServiceScopeFactory scopes,TimeProvider clock,ILogger<CashSettlementCycleWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(30),clock);
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var (created,refused)=await scope.ServiceProvider.GetRequiredService<CashSettlementCycleService>().PrepareDueAsync(stoppingToken);
                if(created>0)logger.LogInformation("Prepared {Count} cash settlements",created);
                if(refused>0)logger.LogError("Cash evidence of {Count} captains does not agree; their settlements were not prepared",refused);
            }
            catch(Exception e) when(e is Npgsql.NpgsqlException or TimeoutException or InvalidOperationException{InnerException:Npgsql.NpgsqlException} or Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                logger.LogWarning("Cash settlement cycle deferred by a database failure");
            }
            // Anything else is logged and tried again on the next tick: one bad record must not stop the server.
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Cash settlement cycle failed with {Error}; it runs again on the next tick", e.GetType().Name);
            }
        }
    }
}
