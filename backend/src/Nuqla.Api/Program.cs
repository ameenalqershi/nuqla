using Nuqla.Contracts.V1;

var builder = WebApplication.CreateBuilder(args);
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
builder.Services.AddHealthChecks();
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapGet("/api/v1/health", () => TypedResults.Ok(new Health("ok"))).AllowAnonymous();
app.MapHealthChecks("/health/live");
app.Run();

public partial class Program { }
