using Nuqla.Contracts.V1;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
var app = builder.Build();
app.UseExceptionHandler();
app.MapGet("/api/v1/health", () => TypedResults.Ok(new Health("ok"))).AllowAnonymous();
app.MapHealthChecks("/health/live");
app.Run();

public partial class Program { }
