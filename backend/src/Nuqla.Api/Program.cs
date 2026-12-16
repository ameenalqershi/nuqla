using Nuqla.Api.Composition;
using Nuqla.Api.Health;
using Nuqla.Api.Identity;
using Nuqla.Api.Messaging;
using Nuqla.Api.Profiles;
using Nuqla.Api.Places;
using Nuqla.Api.Geography;
using Nuqla.Api.Pricing;
using Nuqla.Api.Fleet;
using Nuqla.Api.Support;
using Nuqla.Api.Wallets;
using Nuqla.Api.Payments;
using Nuqla.Api.Trips;
using Nuqla.Application.Trips;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Trips;
using Nuqla.Infrastructure.Wallets;

var migrate = args.Contains("--migrate", StringComparer.Ordinal);
var bootstrap = args.Contains("--bootstrap-admin", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(x => x is not ("--migrate" or "--bootstrap-admin")).ToArray());
builder.AddNuqla();
// Selective qualification: no ticket, broadcast, push or vehicle mutation.
builder.Services.AddFleetCatalog();
builder.Services.AddSupportRepository().AddSupportInbox();
builder.Services.AddScoped<WalletReadService>();
builder.Services.AddScoped<CashMethodCatalog>();
builder.Services.AddScoped<ITripBookingPaymentAuthority>(s => s.GetRequiredService<CashMethodCatalog>());
builder.Services.AddScoped<CashConfirmationService>();
builder.Services.AddScoped<TripReadService>();
var cashQualification=migrate||bootstrap?new CashCycleComposition(false,false):CashCycleComposition.Configure(builder);
var push=!migrate&&!bootstrap&&builder.AddPush();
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
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapNuqlaHealth();
app.MapIdentity();
app.MapProfiles();
app.MapPlaces();
app.MapLocations();
app.MapPricing();
app.MapFleetCategoryCatalog();
app.MapSupportOperations("listNotifications", "readNotification");
app.MapWalletReads();
app.MapCashPaymentMethods();
app.MapCashConfirmation();
app.MapTripRead();
cashQualification.Map(app);
if(push)app.MapPush();
app.Run();

public partial class Program { }
