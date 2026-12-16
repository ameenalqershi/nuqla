using System.Security.Claims;
using System.Text.Json;
using Nuqla.Api.Http;
using Nuqla.Api.Support;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Support;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Messaging;
using Nuqla.Infrastructure.Persistence;

namespace Nuqla.Api.Messaging;

public static class MessagingComposition
{
    /// <summary>Sms:Provider selects the company. An unknown name stops startup; no
    /// provider means every code request is refused.</summary>
    public static void AddOtpSender(this WebApplicationBuilder builder)
    {
        var sms = builder.Configuration.GetSection("Sms");
        switch (sms["Provider"])
        {
            case null or "" or "Development":
                builder.Services.AddScoped<IOtpSender, DevelopmentOtpSender>();
                break;
            case "Twilio":
                var options = new TwilioOptions(sms["Twilio:AccountSid"] ?? "", sms["Twilio:AuthToken"] ?? "", sms["Twilio:Sender"] ?? "");
                options.Validate();
                builder.Services.AddSingleton(options);
                builder.Services.AddHttpClient<IOtpSender, TwilioOtpSender>(c => c.Timeout = TimeSpan.FromSeconds(10)).RemoveAllLoggers();
                break;
            default: throw new InvalidOperationException("Unknown Sms:Provider.");
        }
    }

    /// <summary>Trip events reach the inbox of both parties, and their phones when push is on.</summary>
    public static void AddTripNotices(this IServiceCollection services) =>
        services.ConfigureDbContext<NuqlaDbContext>(o => o.AddInterceptors(new TripNoticeInterceptor()));

    /// <summary>Off unless Push:Enabled. Then the Firebase service account must be valid.</summary>
    public static bool AddPush(this WebApplicationBuilder builder)
    {
        if (builder.Configuration.GetValue<bool?>("Push:Enabled") != true) return false;
        var path = builder.Configuration["Push:FirebaseServiceAccountFile"];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new InvalidOperationException("Push:FirebaseServiceAccountFile must name an existing file.");
        builder.Services.AddSingleton(new FirebaseAccount(File.ReadAllText(path)));
        builder.Services.AddHttpClient("firebase", c => c.Timeout = TimeSpan.FromSeconds(10)).RemoveAllLoggers();
        builder.Services.AddScoped<ISupportPushProvider>(s => new FirebasePushProvider(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<IHttpClientFactory>().CreateClient("firebase"), s.GetRequiredService<FirebaseAccount>(),
            s.GetRequiredService<TimeProvider>()));
        builder.Services.AddScoped(s => new PushDeviceService(s.GetRequiredService<NuqlaDbContext>(),
            s.GetRequiredService<IUnitOfWork>(), s.GetRequiredService<TimeProvider>()));
        builder.Services.AddSupportPushConsumption();
        builder.Services.AddSupportPushWorker(new(20, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(60)));
        return true;
    }

    public static void MapPush(this IEndpointRouteBuilder app) =>
        app.MapPut("/api/v1/notifications/devices/current", async (HttpContext c, JsonElement body, PushDeviceService s, CancellationToken ct) =>
        {
            await s.RegisterAsync(new(c.ActorId(), Guid.Parse(c.User.FindFirstValue("sid")!), c.User.FindFirstValue(ClaimTypes.Role)!,
                c.User.FindAll("permission").Select(p => p.Value).ToArray()), RequestContracts.Decode<PushDeviceInput>(body), ct);
            return Results.NoContent();
        }).ForOperation("registerPushDevice");
}
