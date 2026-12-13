using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Api.Health;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var migrate = args.Contains("--migrate", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(x => x != "--migrate").ToArray());
var connection = builder.Configuration.GetConnectionString("Nuqla");
builder.Services.AddDbContext<NuqlaDbContext>((services, options) =>
{
    var configured = services.GetRequiredService<IConfiguration>().GetConnectionString("Nuqla");
    if (!string.IsNullOrWhiteSpace(configured)) NuqlaDbContext.Configure(options, configured);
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
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions["code"] = "http_" + context.ProblemDetails.Status;
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
});
builder.Services.AddHealthChecks().AddCheck<PostgresReadinessCheck>("postgres", tags: new[] { "ready" }, timeout: TimeSpan.FromSeconds(5));
var app = builder.Build();
if (migrate)
{
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Database connection is required for migration.");
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<NuqlaDbContext>().Database.MigrateAsync();
    app.Logger.LogInformation("NUQLA database migration completed.");
    return;
}
app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapGet("/api/v1/health", () => TypedResults.Ok(new Health("ok"))).AllowAnonymous();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
app.Run();

public partial class Program { }
