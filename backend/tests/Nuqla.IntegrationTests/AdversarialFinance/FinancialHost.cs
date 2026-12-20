using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using Nuqla.Api.Composition;
using Nuqla.Api.Http;
using Nuqla.Api.Payments;
using Nuqla.Api.Trips;
using Nuqla.Application.Identity;
using Nuqla.Application.Payments;
using Nuqla.Contracts.V1;
using Nuqla.Domain.Authorization;
using Nuqla.Domain.CaptainOnboarding;
using Nuqla.Domain.Identity;
using Nuqla.Domain.Payments;
using Nuqla.Domain.Pricing;
using Nuqla.Domain.Trips;
using Nuqla.Domain.Wallets;
using Nuqla.Infrastructure.Geography;
using Nuqla.Infrastructure.Identity;
using Nuqla.Infrastructure.Payments;
using Nuqla.Infrastructure.Persistence;
using Nuqla.Infrastructure.Trips;
using Nuqla.Infrastructure.Wallets;

namespace Nuqla.IntegrationTests.AdversarialFinance;

/// <summary>Real production HTTP composition and migrations, isolated database per case.
/// Only time and the external payment gateway are controlled. No live funds or production databases.</summary>
internal sealed class FinancialHost : IAsyncDisposable
{
    private DbContextOptions<NuqlaDbContext> options = null!;
    private WebApplication? app;
    private HttpClient client = null!;
    private readonly Dictionary<Guid, string> tokens = [];
    public TestClock Clock { get; } = new() { Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero) };
    public UserAccount Rider { get; private set; } = null!;
    public UserAccount Friend { get; private set; } = null!;
    public UserAccount Captain { get; private set; } = null!;
    public UserAccount OtherCaptain { get; private set; } = null!;
    public UserAccount First { get; private set; } = null!;
    public UserAccount Second { get; private set; } = null!;
    public UserAccount Far { get; private set; } = null!;
    public UserAccount Reader { get; private set; } = null!;
    public Guid TripId { get; private set; }
    public Guid Provider { get; private set; }
    public NuqlaDbContext Db() => new(options);
    public static Money Money(long minor) => new(minor, "YER");

    public static async Task<FinancialHost> CreateAsync(IPaymentGateway? gateway = null)
    {
        var h = new FinancialHost();
        try { await h.StartAsync(gateway); return h; }
        catch { await h.DisposeAsync(); throw; }
    }

    private async Task StartAsync(IPaymentGateway? gateway)
    {
        var raw = Environment.GetEnvironmentVariable("NUQLA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(raw), "Real PostgreSQL is required; this suite must not silently use a mock.");
        var cs = new NpgsqlConnectionStringBuilder(raw);
        Assert.EndsWith("_test", cs.Database ?? "", StringComparison.Ordinal);
        cs.Database = "nuqla_adversarial_" + Guid.NewGuid().ToString("N") + "_test";
        var opt = new DbContextOptionsBuilder<NuqlaDbContext>(); NuqlaDbContext.Configure(opt, cs.ConnectionString); options = opt.Options;
        UserAccount Person(string role, string name, string[]? permissions = null)
        {
            var p = new UserAccount(Guid.NewGuid(), role == "control" ? "admin:" + name : IdentityTestHost.Phone(), role, Clock.Now);
            p.UpdateProfile(name, role == "control" ? name + "@example.test" : null, null);
            if (role == "control") p.SetPermissions(permissions ?? OperationAuthorization.AllControlPermissions());
            return p;
        }
        var owner = Person("control", "owner");
        First = Person("control", "first"); Second = Person("control", "second"); Far = Person("control", "far"); Reader = Person("control", "reader", ["trp-01.getTrip"]);
        Rider = Person("rider", "Test rider"); Friend = Person("rider", "Test recipient"); Captain = Person("captain", "Test captain"); OtherCaptain = Person("captain", "Other captain");
        var city = global::RouteRegistrationTests.TestCity;
        await using (var db = Db())
        {
            await db.Database.GetService<IRelationalDatabaseCreator>().CreateAsync();
            await DatabaseMigrator.MigrateAsync(db);
            db.AddRange(owner, First, Second, Far, Reader, Rider, Friend, Captain, OtherCaptain);
            await StaffProvisioning.EnsureAsync(db, owner, "owner@example.test", OperationAuthorization.AllControlPermissions(), Clock.Now, default);
            await db.SaveChangesAsync();
            var role = (await db.Set<StaffRoleRecord>().SingleAsync(r => r.Position == 2)).Id;
            foreach (var (member, home) in new[] { (First, city), (Second, city), (Reader, city), (Far, Guid.NewGuid()) })
                db.Add(new StaffAssignment(member.Id, role, home, member.FullName + "@example.test", owner.Id, Clock.Now));
            db.Add(new CaptainRegistrationRecord(Captain.Id, city, Clock.Now));
            db.Add(new CaptainRegistrationRecord(OtherCaptain.Id, city, Clock.Now));
            var zone = Guid.NewGuid();
            await using (var tx = await new EfUnitOfWork(db).BeginAsync("adversarial-seed", default))
            {
                new ZoneRepository(db).Add(new(zone, city, "Test zone", [new(15.2,44.1),new(15.2,44.4),new(15.5,44.4),new(15.5,44.1)], true, 10000, 1));
                await tx.CommitAsync(default);
            }
            var at = Clock.Now.AddMinutes(-10);
            var tariff = new FareTariff(Guid.NewGuid(), zone, Guid.NewGuid(), 1, 100000, 0, 0, 0, 0, 10000, 1000, at, true);
            var quote = FareCalculator.Issue(Rider.Id, Guid.NewGuid(), Guid.NewGuid(), zone, tariff.CategoryId, 4, 1500, 90, false, tariff, at, TimeSpan.FromMinutes(5));
            quote.BindRouteEvidence(new(zone,1,10000,zone,1,10000,1,15.35,44.2,15.4,44.3,at));
            TripId = Guid.NewGuid(); quote.MarkConsumed(TripId, at.AddSeconds(1));
            var trip = TripLifecycle.CreateSearching(TripId, Rider.Id, InitialCashPolicy.MethodId, quote);
            trip.Assign(1, Captain.Id, Guid.NewGuid(), at.AddSeconds(2));
            trip.MarkArrived(2,Captain.Id,at.AddSeconds(3)); trip.MarkStarted(3,Captain.Id,at.AddSeconds(4));
            trip.MarkCompleted(4,Captain.Id,new(TripId,4,Guid.NewGuid(),Guid.NewGuid(),2500,60,false,at.AddSeconds(94)),tariff,at.AddSeconds(94));
            db.AddRange(tariff,quote,trip);
            db.Add(new FareQuotePresentation(quote,new(new(quote.PickupId,"Pickup","Pickup",15.35,44.2),new(quote.DestinationId,"Destination","Destination",15.4,44.3),"اقتصادي",35,60)));
            await db.SaveChangesAsync();
        }
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders(); builder.WebHost.UseTestServer();
        var settings = global::RouteRegistrationTests.QualificationSettings();
        global::RouteRegistrationTests.EnableDocuments(settings); global::RouteRegistrationTests.EnableJoining(settings); global::RouteRegistrationTests.EnablePayments(settings);
        settings["ConnectionStrings:Nuqla"] = cs.ConnectionString;
        builder.Configuration.AddInMemoryCollection(settings); builder.AddNuqla();
        Nuqla.Api.Fleet.FleetEndpoints.AddFleetCatalog(builder.Services);
        Nuqla.Api.Support.SupportServiceRegistration.AddSupportRepository(builder.Services);
        builder.Services.RemoveAll<TimeProvider>(); builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddScoped<TripReadService>(); builder.Services.AddScoped<WalletReadService>(); builder.Services.AddScoped<CashMethodCatalog>(); builder.Services.AddScoped<CashConfirmationService>();
        var composition = CashCycleComposition.Configure(builder);
        if (gateway is not null) { builder.Services.RemoveAll<IPaymentGateway>(); builder.Services.AddSingleton(gateway); }
        app = builder.Build(); app.UseExceptionHandler(); app.UseRouting(); app.UseAuthentication(); app.UseRateLimiter(); app.UseAuthorization();
        composition.Map(app); Nuqla.Api.Wallets.WalletEndpoints.MapWalletReads(app); app.MapCashPaymentMethods(); app.MapTripRead(); app.MapCashConfirmation();
        await app.StartAsync(); client = app.GetTestClient();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NuqlaDbContext>(); var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
            foreach (var p in await db.Set<UserAccount>().ToListAsync()) tokens[p.Id] = sessions.Create(p).AccessToken;
            await db.SaveChangesAsync();
        }
        Provider = (await Get< RiderPaymentProviderPage>(Rider,"payment-providers/available")).Items[0].Id;
    }

    public async Task<HttpResponseMessage> Send(UserAccount who, HttpMethod method, string path, object? body = null, string? key = null, long? version = null)
    {
        using var request = new HttpRequestMessage(method,"/api/v1/"+path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",tokens[who.Id]);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key",key ?? Guid.NewGuid().ToString("N"));
        if (version is {} v) request.Headers.TryAddWithoutValidation("If-Match",$"\"{v}\"");
        if (body is not null) request.Content = JsonContent.Create(body,body.GetType());
        return await client.SendAsync(request);
    }
    public static async Task<T> Ok<T>(Task<HttpResponseMessage> pending)
    {
        using var response = await pending; var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode,$"HTTP {(int)response.StatusCode}: {body}");
        return WireValidator.FromEmbeddedContract().Decode<T>(body);
    }
    public static async Task Status(HttpStatusCode expected, Task<HttpResponseMessage> pending)
    { using var r = await pending; Assert.True(r.StatusCode == expected,$"Expected {(int)expected}, got {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}"); }
    public Task<T> Get<T>(UserAccount who,string path) => Ok<T>(Send(who,HttpMethod.Get,path));
    public Task<T> Post<T>(UserAccount who,string path,object body,string? key=null,long? version=null) => Ok<T>(Send(who,HttpMethod.Post,path,body,key,version));
    public async Task<(long Available,long Held)> Balance(UserAccount who)
    { var w=await Get<Wallet>(who,"wallet"); return (w.Available.MinorUnits,w.Held.MinorUnits); }
    public async Task<PaymentIntent> TopUp(long amount)
    {
        var q=await Post<TopUpQuote>(Rider,"wallet/top-up-quotes",new TopUpQuoteRequest(Money(amount),Provider));
        return await Post<PaymentIntent>(Rider,"wallet/top-ups",new TopUpRequest(q.Id));
    }
    public async Task Fund(long amount=500000)
    { var p=await TopUp(amount); Clock.Now=Clock.Now.AddSeconds(4); Assert.Equal("succeeded",(await Get<PaymentIntent>(Rider,$"payments/{p.Id}")).Status); Assert.Equal((amount,0L),await Balance(Rider)); }
    public Task<TransferQuote> Quote(long amount) => Post<TransferQuote>(Rider,"wallet/transfer-quotes",new TransferQuoteRequest(Friend.Phone,Money(amount)));
    public Task<PaymentIntent> Pay(string? key=null) => Post<PaymentIntent>(Rider,"payments",new PaymentRequest(TripId,PaymentSettlement.WalletProvider,Money(100000)),key);
    public async Task<PayoutMethod> PayoutAccount() => await Post<PayoutMethod>(Captain,"payout-methods",new PayoutMethodInput(Provider,"+967771234567"));
    public async Task CreditCaptain(long amount=200000)
    {
        // Fixture opening balance only; commands and all balances under test still use the real ledger.
        await using var db=Db(); await using var tx=await new EfUnitOfWork(db).BeginAsync("adversarial-funding",default);
        await new WalletBook(db,Clock).PostAsync(WalletPostingKind.Funding,Guid.NewGuid(),Captain.Id,amount,default); await tx.CommitAsync(default);
    }
    public async Task AssertPosting(WalletPostingKind kind,int count,long total)
    { await using var db=Db(); var rows=await db.Set<WalletPosting>().Where(p=>p.Kind==kind).ToListAsync(); Assert.Equal(count,rows.Count); Assert.Equal(total,rows.Sum(p=>p.AmountMinor)); }
    public async Task Work()
    { await using var scope=app!.Services.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<PaymentSettlement>().AdvanceAllAsync(default); }
    public async ValueTask DisposeAsync()
    {
        client?.Dispose(); if(app is not null) await app.DisposeAsync();
        if(options is not null) { await using var db=Db(); await db.Database.GetService<IRelationalDatabaseCreator>().DeleteAsync(); }
    }
}
