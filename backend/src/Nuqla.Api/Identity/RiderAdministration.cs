using System.Text.Json;
using Nuqla.Api.CaptainOnboarding;
using Nuqla.Api.Http;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Profiles;

namespace Nuqla.Api.Identity;

public static class RiderAdministration
{
    public static void AddRiderAdministration(this IServiceCollection services)
    {
        services.AddScoped<RiderDirectoryService>();
        services.AddScoped<RiderAccountService>();
    }

    public static void MapRiderAdministration(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/riders", async (HttpContext c, RiderDirectoryService s, string? cursor, int? limit, Guid? cityId, string? status, string? query, CancellationToken ct) =>
            Private(c, await s.ListAsync(CaptainDocumentRegistration.Actor(c), cursor, limit ?? 25, new(cityId, status, query), ct))).ForOperation("listRiders");
        app.MapGet("/api/v1/riders/{id:guid}", async (Guid id, HttpContext c, RiderDirectoryService s, CancellationToken ct) =>
            Private(c, await s.GetAsync(CaptainDocumentRegistration.Actor(c), id, ct))).ForOperation("getRider");
        app.MapGet("/api/v1/riders/{id:guid}/wallet", async (Guid id, HttpContext c, RiderDirectoryService s, CancellationToken ct) =>
            Private(c, await s.WalletAsync(CaptainDocumentRegistration.Actor(c), id, ct))).ForOperation("getRiderWallet");
        app.MapPost("/api/v1/riders/{id:guid}/account-actions", async (Guid id, HttpContext c, JsonElement body, RiderAccountService s, CancellationToken ct) =>
        {
            var profile = await s.ChangeAsync(CaptainDocumentRegistration.Actor(c), id, RequestContracts.Decode<AccountAction>(body), c.Version(),
                c.Request.Headers["Idempotency-Key"].ToString(), ct);
            c.Response.Headers.ETag = $"\"{profile.Version}\"";
            return Private(c, profile);
        }).ForOperation("changeRiderAccount");
    }

    private static IResult Private<T>(HttpContext c, T value)
    {
        c.Response.Headers.CacheControl = "no-store";
        return Results.Ok(value);
    }
}
