using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Application.Identity;
using Nuqla.Contracts.V1;
namespace Nuqla.Api.Identity;

public static class IdentityEndpoints
{
    public static void MapIdentity(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/v1/auth").RequireRateLimiting("authentication");
        auth.MapPost("/otp", async (JsonElement body, OtpService service, CancellationToken ct) =>
            Results.Ok(await service.RequestAsync(RequestContracts.Decode<OtpRequest>(body), ct))).ForOperation("requestOtp");
        auth.MapPost("/otp/verify", async (JsonElement body, OtpService service, CancellationToken ct) =>
            Results.Ok(await service.VerifyAsync(RequestContracts.Decode<OtpVerify>(body), ct))).ForOperation("verifyOtp");
        auth.MapPost("/admin", async (JsonElement body, AdminLoginService service, CancellationToken ct) =>
            Results.Ok(await service.LoginAsync(RequestContracts.Decode<AdminLogin>(body), ct))).ForOperation("adminLogin");
        auth.MapPost("/refresh", async (JsonElement body, SessionService service, CancellationToken ct) =>
            Results.Ok(await service.RefreshAsync(RequestContracts.Decode<RefreshRequest>(body).RefreshToken, ct))).ForOperation("refreshSession");
        auth.MapPost("/logout", async (HttpContext context, SessionService service, CancellationToken ct) =>
        { await service.LogoutAsync(context.Request.Headers.Authorization.ToString()[7..], ct); return Results.NoContent(); }).ForOperation("logout");
    }
}
