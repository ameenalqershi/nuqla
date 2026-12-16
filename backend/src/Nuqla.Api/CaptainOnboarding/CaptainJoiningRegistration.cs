using System.Text.Json;
using Nuqla.Api.Fleet;
using Nuqla.Api.Http;
using Nuqla.Application.CaptainOnboarding;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.CaptainOnboarding;

namespace Nuqla.Api.CaptainOnboarding;

public static class CaptainJoiningRegistration
{
    /// <summary>Requires captain documents to be enabled first.</summary>
    public static void AddCaptainJoining(this IServiceCollection services,IConfiguration configuration,DocumentRequirements documents)
    {
        var c=configuration.GetSection("CashCycle");
        var cities=c.GetSection("Cities").GetChildren().Select(x=>new City(
            x.GetValue<Guid?>("Id")??Guid.Empty,x["Name"]??"",x.GetValue<bool?>("Enabled")??true));
        services.AddSingleton(new CaptainRegistrationPolicy(cities,c["IdentityDocumentKind"]??"",
            c["DrivingLicenseDocumentKind"]??"",configuration["Identity:NationalNumberKey"],documents));
        services.AddScoped<CaptainRegistrationService>();
    }

    public static void MapCaptainJoining(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/cities",(CaptainRegistrationService s,string? cursor,int? limit)=>
            Results.Ok(s.ListCities(cursor,limit??25))).ForOperation("listCities");
        app.MapPost("/api/v1/captains/me/registration",async(HttpContext c,JsonElement body,CaptainRegistrationService s,CancellationToken ct)=>
            Private(c,await s.RegisterAsync(CaptainDocumentRegistration.Actor(c),RequestContracts.Decode<CaptainRegistration>(body),Key(c),ct)))
            .ForOperation("registerCaptain");
        app.MapPost("/api/v1/captains/me/identity",async(HttpContext c,JsonElement body,CaptainRegistrationService s,CancellationToken ct)=>
            Private(c,await s.SubmitIdentityAsync(CaptainDocumentRegistration.Actor(c),RequestContracts.Decode<CaptainIdentitySubmission>(body),Key(c),ct)))
            .ForOperation("submitCaptainIdentity");
        var own=app.MapGroup("");
        own.AddEndpointFilter(async(context,next)=>
        {
            var c=context.HttpContext;
            await c.RequestServices.GetRequiredService<CaptainRegistrationService>()
                .RequireAsync(CaptainDocumentRegistration.Actor(c),c.RequestAborted);
            return await next(context);
        });
        own.MapOwnFleetVehicle();
    }

    private static string Key(HttpContext c)=>c.Request.Headers["Idempotency-Key"].ToString();
    private static IResult Private<T>(HttpContext c,T value)
    {
        c.Response.Headers.CacheControl="no-store";
        return Results.Ok(value);
    }
}
