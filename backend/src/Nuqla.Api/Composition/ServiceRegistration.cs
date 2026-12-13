using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using Nuqla.Api.Health;
using Nuqla.Api.Http;
using Nuqla.Api.Identity;
using Nuqla.Application.Common;
using Nuqla.Application.Identity;
using Nuqla.Application.Profiles;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Persistence;
namespace Nuqla.Api.Composition;

public static class ServiceRegistration
{
    public static void AddNuqla(this WebApplicationBuilder builder)
    {
        builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 65536);
        builder.Services.AddDbContext<NuqlaDbContext>((services, options) =>
        {
            var connection = services.GetRequiredService<IConfiguration>().GetConnectionString("Nuqla");
            if (!string.IsNullOrWhiteSpace(connection)) NuqlaDbContext.Configure(options, connection);
        });
        var protection = builder.Services.AddDataProtection().SetApplicationName("Nuqla");
        if (builder.Configuration["Identity:KeyDirectory"] is { Length: > 0 } directory)
            protection.PersistKeysToFileSystem(new DirectoryInfo(directory));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        builder.Services.AddScoped<IIdentityRepository, IdentityRepository>();
        builder.Services.AddScoped<ISecretService, SecretService>();
        builder.Services.AddScoped<IOtpSender, DevelopmentOtpSender>();
        builder.Services.AddScoped<OtpService>(); builder.Services.AddScoped<SessionService>();
        builder.Services.AddScoped<AdminLoginService>(); builder.Services.AddScoped<ProfileService>();
        builder.Services.AddAuthentication("Session").AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>("Session", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddRateLimiter(options =>
        {
            options.OnRejected = (context, _) => new ValueTask(ApiProblems.WriteAsync(context.HttpContext, 429, "rate_limited", "طلبات كثيرة؛ حاول مجددًا لاحقًا"));
            options.AddPolicy("authentication", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            var strict = ContractJson.CreateOptions();
            options.SerializerOptions.RespectNullableAnnotations = strict.RespectNullableAnnotations;
            options.SerializerOptions.RespectRequiredConstructorParameters = strict.RespectRequiredConstructorParameters;
            options.SerializerOptions.UnmappedMemberHandling = strict.UnmappedMemberHandling;
            options.SerializerOptions.NumberHandling = strict.NumberHandling;
            options.SerializerOptions.DefaultIgnoreCondition = strict.DefaultIgnoreCondition;
            options.SerializerOptions.PropertyNameCaseInsensitive = false;
        });
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Extensions["code"] = "http_" + context.ProblemDetails.Status;
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        });
        builder.Services.AddHealthChecks().AddCheck<PostgresReadinessCheck>("postgres", tags: ["ready"], timeout: TimeSpan.FromSeconds(5));
    }
}
