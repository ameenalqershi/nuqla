using Nuqla.Api.Composition;
using Nuqla.Api.Health;
using Nuqla.Api.Identity;
using Nuqla.Api.Profiles;

var migrate = args.Contains("--migrate", StringComparer.Ordinal);
var bootstrap = args.Contains("--bootstrap-admin", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(x => x is not ("--migrate" or "--bootstrap-admin")).ToArray());
builder.AddNuqla();
var app = builder.Build();
if (migrate || bootstrap) { await BootstrapCommands.ExecuteAsync(app, migrate, bootstrap); return; }
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    await next();
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapNuqlaHealth();
app.MapIdentity();
app.MapProfiles();
app.Run();

public partial class Program { }
