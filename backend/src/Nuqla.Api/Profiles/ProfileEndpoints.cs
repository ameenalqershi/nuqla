using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Profiles;
using Nuqla.Contracts.V1;
namespace Nuqla.Api.Profiles;

public static class ProfileEndpoints
{
    public static void MapProfiles(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/me", async (HttpContext context, ProfileService service, CancellationToken ct) =>
            context.Versioned(await service.GetAsync(context.ActorId(), ct))).ForOperation("getProfile");
        app.MapPut("/api/v1/me", async (JsonElement body, HttpContext context, ProfileService service, CancellationToken ct) =>
            context.Versioned(await service.UpdateAsync(context.ActorId(), RequestContracts.Decode<UpdateProfile>(body), context.Version(), ct))).ForOperation("updateProfile");
        app.MapGet("/api/v1/me/preferences", async (HttpContext context, ProfileService service, CancellationToken ct) =>
            Results.Ok(await service.PreferencesAsync(context.ActorId(), ct))).ForOperation("getPreferences");
        app.MapPut("/api/v1/me/preferences", async (JsonElement body, HttpContext context, ProfileService service, CancellationToken ct) =>
            Results.Ok(await service.UpdatePreferencesAsync(context.ActorId(), RequestContracts.Decode<Preferences>(body), ct))).ForOperation("updatePreferences");
    }
}
