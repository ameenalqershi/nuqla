using System.Text.Json;
using Nuqla.Api.CaptainOnboarding;
using Nuqla.Api.Http;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Identity;

namespace Nuqla.Api.Identity;

public static class StaffRegistration
{
    public static void AddStaff(this IServiceCollection services,IReadOnlyList<string> suspensionReasons)
    {
        services.AddSingleton(new AccountActionPolicy(suspensionReasons));
        services.AddScoped<CaptainAccountService>();
        services.AddSingleton(new ControlPermissionCatalog(OperationAuthorization.AllControlPermissions()));
        services.AddScoped<StaffService>();
        services.AddScoped<AuditReadService>();
    }

    public static void MapStaff(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/staff",async(HttpContext c,StaffService s,string? cursor,int? limit,CancellationToken ct)=>
            Private(c,await s.ListAsync(CaptainDocumentRegistration.Actor(c),cursor,limit??25,ct))).ForOperation("listStaff");
        app.MapPost("/api/v1/staff",async(HttpContext c,JsonElement body,StaffService s,CancellationToken ct)=>
            Private(c,await s.CreateAsync(CaptainDocumentRegistration.Actor(c),RequestContracts.Decode<StaffInput>(body),
                c.Request.Headers["Idempotency-Key"].ToString(),ct))).ForOperation("createStaff");
        app.MapPut("/api/v1/staff/{id:guid}",async(Guid id,HttpContext c,JsonElement body,StaffService s,CancellationToken ct)=>
            Private(c,await s.UpdateAsync(CaptainDocumentRegistration.Actor(c),id,RequestContracts.Decode<StaffInput>(body),c.Version(),ct)))
            .ForOperation("updateStaff");
        app.MapGet("/api/v1/staff/roles",async(HttpContext c,StaffService s,string? cursor,int? limit,CancellationToken ct)=>
            Private(c,await s.ListRolesAsync(CaptainDocumentRegistration.Actor(c),cursor,limit??25,ct))).ForOperation("listStaffRoles");
        app.MapPut("/api/v1/staff/roles/{id:guid}",async(Guid id,HttpContext c,JsonElement body,StaffService s,CancellationToken ct)=>
            Private(c,await s.UpdateRoleAsync(CaptainDocumentRegistration.Actor(c),id,RequestContracts.Decode<StaffRoleInput>(body),c.Version(),ct)))
            .ForOperation("updateStaffRole");
        app.MapGet("/api/v1/audit",async(HttpContext c,AuditReadService s,string? cursor,int? limit,string? query,string? queryActions,string? kinds,
                DateTimeOffset? from,DateTimeOffset? to,CancellationToken ct)=>
            Private(c,await s.ListAsync(CaptainDocumentRegistration.Actor(c),cursor,limit??25,new(query,queryActions,kinds,from,to),ct))).ForOperation("listAudit");
        app.MapGet("/api/v1/audit/{id:guid}",async(Guid id,HttpContext c,AuditReadService s,CancellationToken ct)=>
            Private(c,await s.GetAsync(CaptainDocumentRegistration.Actor(c),id,ct))).ForOperation("getAuditDetail");
        app.MapPost("/api/v1/captains/{id:guid}/account-actions",async(Guid id,HttpContext c,JsonElement body,CaptainAccountService s,CancellationToken ct)=>
        {
            var captain=await s.ChangeAsync(CaptainDocumentRegistration.Actor(c),id,RequestContracts.Decode<AccountAction>(body),c.Version(),
                c.Request.Headers["Idempotency-Key"].ToString(),ct);
            c.Response.Headers.ETag=$"\"{captain.Version}\"";
            return Private(c,captain);
        }).ForOperation("changeCaptainAccount");
        app.MapPost("/api/v1/auth/admin/activate",async(HttpContext c,JsonElement body,StaffService s,CancellationToken ct)=>
            Private(c,await s.ActivateAsync(RequestContracts.Decode<StaffActivationRequest>(body),ct)))
            .ForOperation("activateStaff").RequireRateLimiting("authentication");
    }

    // Activation codes and authenticator secrets must never be cached.
    private static IResult Private<T>(HttpContext c,T value)
    {
        c.Response.Headers.CacheControl="no-store";
        return Results.Ok(value);
    }
}
