using Nuqla.Api.Http;
using Nuqla.Contracts.V1;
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
var catalog = args.Contains("--apply-catalog", StringComparer.Ordinal);
var console = migrate || bootstrap || catalog;
var builder = WebApplication.CreateBuilder(args.Where(x => x is not ("--migrate" or "--bootstrap-admin" or "--apply-catalog")).ToArray());
builder.AddNuqla();
// Selective qualification: no ticket, broadcast, push or vehicle mutation.
builder.Services.AddFleetCatalog();
builder.Services.AddSupportRepository().AddSupportInbox();
builder.Services.AddScoped<WalletReadService>();
builder.Services.AddScoped<CashMethodCatalog>();
builder.Services.AddScoped<ITripBookingPaymentAuthority>(s => s.GetRequiredService<CashMethodCatalog>());
builder.Services.AddScoped<CashConfirmationService>();
builder.Services.AddScoped<TripReadService>();
var cashQualification=console?new CashCycleComposition(false,false):CashCycleComposition.Configure(builder);
var push=!console&&builder.AddPush();
var app = builder.Build();
if (console) { await BootstrapCommands.ExecuteAsync(app, migrate, bootstrap, catalog); return; }
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    // Text the database cannot store is invalid input wherever it comes from, not a server failure.
    if (!WireValidator.Storable(context.Request.Path.Value ?? "") ||
        context.Request.Query.Any(q => !WireValidator.Storable(q.Key) || q.Value.Any(v => v is not null && !WireValidator.Storable(v))))
    {
        await ApiProblems.WriteAsync(context, 400, "validation_failed", "بيانات الطلب غير صحيحة");
        return;
    }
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
